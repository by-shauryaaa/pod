using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Native;
using AgyPet.Utils;
using Microsoft.Win32;

namespace AgyPet.Modules.Screenshots;

public sealed class ScreenshotsServices
{
    private static readonly Stopwatch Monotonic = Stopwatch.StartNew();
    public Func<TimeSpan> Clock { get; init; } = () => Monotonic.Elapsed;
    public Func<DateTime> UtcNow { get; init; } = () => DateTime.UtcNow;
    public Func<string> ResolveFolder { get; init; } = () => KnownFolders.Screenshots;
    public Func<string, bool> FolderExists { get; init; } = Directory.Exists;
    public Action CreateFolder { get; init; } = KnownFolders.CreateScreenshots;
    public Func<string, bool> FileExists { get; init; } = File.Exists;
    public Func<string, DateTime?> CreatedUtc { get; init; } = path =>
    { try { return File.GetCreationTimeUtc(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; } };
    public Func<string, long?> Length { get; init; } = ScreenshotImages.Length;
    public Func<string, ScreenshotImage?> Decode { get; init; } = path => ScreenshotImages.Decode(path);

    // Decoding runs off the UI thread; tests run it inline.
    public Func<Func<ScreenshotImage?>, Task<ScreenshotImage?>> Background { get; init; } = work => Task.Run(work);
    public Func<IDataObject, bool> SetClipboard { get; init; } = ScreenshotClipboard.Set;
    // Null when recognition isn't available, "" when there's no text.
    public Func<string, Task<string?>> RecognizeText { get; init; } = ScreenshotText.RecognizeAsync;
    public Func<string, IEnumerable<string>> Enumerate { get; init; } = folder => Directory.Exists(folder) ? Directory.EnumerateFiles(folder) : Array.Empty<string>();
    public Action<string> OpenImage { get; init; } = ShellReveal.OpenFile;
    public Action LaunchScreenClip { get; init; } = () =>
    {
        try { Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true }); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception) { }
    };
    public Action HideAod { get; init; } = () => MainWindow.Instance?.Aod.EndPeek();
    public Action<string> Reveal { get; init; } = ShellReveal.File;
    public Action<string, IReadOnlyList<string>> RevealMany { get; init; } = ShellReveal.Files;
    public Action<string> OpenFolder { get; init; } = ShellReveal.Folder;
    public bool UseWatcher { get; init; } = true;
    public bool UseSystemEvents { get; init; } = true;
}

public enum ScreenshotsDemoKind { One, OneExpanded, Normal, Expanded, Several, SeveralExpanded, Many, Privacy, TextCopied, NoText, CaptureMini, RecentMini, RecentMiniCollapsed, RecentMiniExpanded }

public sealed class ScreenshotsModule : IPodCardModule, IPodModuleAccess, IModuleLifecycle, AgyPet.Modules.Minis.IMiniSource
{
    public const string ModuleId = "screenshots";
    public static readonly Color Surface = PodVisualSpec.Turquoise;
    public static readonly TimeSpan CopiedFor = TimeSpan.FromSeconds(1.5);
    public ScreenshotsServices Services { get; private set; }
    private readonly ScreenshotTracker _tracker = new();
    private readonly Dictionary<string, BitmapSource> _thumbnails = new();
    private readonly HashSet<string> _decoding = new(StringComparer.OrdinalIgnoreCase);
    private ScreenshotSnapshot _snapshot = ScreenshotSnapshot.Empty;
    private ScreenshotSnapshot? _demo;
    private Dictionary<string, BitmapSource>? _demoThumbnails;
    private bool _demoExpanded, _demoPrivacy;
    private FolderWatcher? _watcher;
    private DispatcherTimer? _timer;
    private Dispatcher? _dispatcher;
    private bool _started, _active, _hovered, _drawerOpen, _dragging, _recognizing;
    private ScreenshotCopied _copied;
    private TimeSpan? _copiedUntil;
    private (string Name, TimeSpan At)? _latest;
    private string? _lastSignature;
    private int _generation;

    private readonly ScreenshotCaptureMini _captureMini;
    private readonly ScreenshotRecentMini _recentMini;
    public IReadOnlyList<AgyPet.Modules.Minis.IMiniProvider> Minis { get; }
    public ScreenshotCaptureMini CaptureMini => _captureMini;
    public ScreenshotRecentMini RecentMini => _recentMini;

    public ScreenshotsModule(ScreenshotsServices? services = null)
    {
        Services = services ?? new ScreenshotsServices();
        _captureMini = new ScreenshotCaptureMini(this);
        _recentMini = new ScreenshotRecentMini(this);
        Minis = new AgyPet.Modules.Minis.IMiniProvider[] { _captureMini, _recentMini };
    }
    public void UseServices(ScreenshotsServices services)
    { if (_started) throw new InvalidOperationException("Set services before Start."); Services = services; }
    public string Id => ModuleId;
    public string Name => "Screenshots";
    public string Description => "New screenshots, ready to copy or drag";
    public bool HasSettings => true;
    public NormalPodSize NormalSize => NormalPodSize.Large;
    public bool IsEnabled { get => SettingsService.Instance.ScreenshotsEnabled; set => SettingsService.Instance.ScreenshotsEnabled = value; }
    public bool IsDemo => _demo != null;
    public bool IsTimerRunning => _timer?.IsEnabled == true;
    public bool IsDragging => _dragging;
    public string Folder { get; private set; } = "";
    public string Status { get; private set; } = "Disabled";
    public ScreenshotSnapshot Snapshot => _demo ?? _snapshot;
    public int ThumbnailCount => _thumbnails.Count;
    public ScreenshotCopied Copied => _copied;
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? PresentationChanged;
    public event EventHandler? StatusChanged;
    private bool Privacy => PodPrivacy.Hides(PodPrivacy.Screenshots) || _demoPrivacy;

    public void Start()
    {
        if (_started) return;
        _started = true;
        _dispatcher = Dispatcher.CurrentDispatcher;
        SettingsService.Instance.PropertyChanged += SettingsChanged;
        if (Services.UseSystemEvents) SystemEvents.PowerModeChanged += PowerChanged;
        if (IsEnabled) Activate();
    }
    public void Stop()
    {
        if (!_started) return;
        Deactivate(); _started = false;
        SettingsService.Instance.PropertyChanged -= SettingsChanged;
        if (Services.UseSystemEvents) SystemEvents.PowerModeChanged -= PowerChanged;
        StopDemo();
    }
    private void SettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsService.ScreenshotsEnabled) or nameof(SettingsService.Screenshots))
        {
            if (_started && IsEnabled && !_active) Activate();
            else if (!IsEnabled) { Deactivate(); StopDemo(); }
            PropertyChanged?.Invoke(this, new(nameof(IsEnabled)));
        }
        else if (e.PropertyName is nameof(SettingsService.PrivacyMode) or nameof(SettingsService.PrivacyHides)) Publish(true);
    }
    private void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) _dispatcher?.BeginInvoke(() => { if (_started) RetryFolder(); });
    }
    private void Activate() { _active = true; RetryFolder(); }
    private void Deactivate()
    {
        _active = _hovered = _dragging = false; _generation++;
        _watcher?.Dispose(); _watcher = null; _timer?.Stop();
        _tracker.Clear(); _thumbnails.Clear(); _decoding.Clear(); _latest = null;
        _copied = ScreenshotCopied.None; _copiedUntil = null; Status = "Disabled";
        Publish(true);
    }

    public void RetryFolder()
    {
        string folder = Services.ResolveFolder();
        if (_active && !Services.FolderExists(folder))
        {
            // Nothing can be watched until it exists, and the first screenshot would go unseen.
            Services.CreateFolder();
            folder = Services.ResolveFolder();
        }
        if (!string.Equals(Folder, folder, StringComparison.OrdinalIgnoreCase)) { _watcher?.Dispose(); _watcher = null; }
        Folder = folder;
        if (!_active) { StatusChanged?.Invoke(this, EventArgs.Empty); return; }
        try
        {
            if (!Services.FolderExists(Folder)) throw new DirectoryNotFoundException();
            // No startup scan: only screenshots saved from now on matter.
            if (Services.UseWatcher && _watcher == null)
                _watcher = new FolderWatcher(Folder, Dispatcher.CurrentDispatcher, ScreenshotRules.IsImage, ProcessChange);
            Status = "Watching " + Folder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _watcher?.Dispose(); _watcher = null;
            Status = Services.FolderExists(Folder) ? "Screenshots folder unavailable"
                : "Screenshots folder not found.";
        }
        StatusChanged?.Invoke(this, EventArgs.Empty);
        Update();
    }

    // Public input boundary so tests can drive watcher events against fake services.
    public void ProcessChange(FolderChange change)
    {
        if (!_active) return;
        var now = Services.Clock();
        switch (change.Kind)
        {
            case FolderChangeKind.Error:
                // A missed screenshot is acceptable; re-arm the watcher rather than rescanning.
                _watcher?.Dispose(); _watcher = null;
                _dispatcher?.BeginInvoke(() => { if (_active) RetryFolder(); });
                return;
            case FolderChangeKind.Appeared:
                if (Relevant(change.Path)) _tracker.Appeared(change.Path, now); break;
            case FolderChangeKind.Renamed:
                if (change.OldPath != null && ScreenshotRules.IsDirectChild(Folder, change.OldPath))
                    _tracker.Renamed(change.OldPath, change.Path, Relevant(change.Path), now);
                else if (Relevant(change.Path)) _tracker.Appeared(change.Path, now);
                break;
            case FolderChangeKind.Removed:
                _tracker.Removed(change.Path); break;
        }
        Update();
    }
    private bool Relevant(string path) => ScreenshotRules.IsDirectChild(Folder, path) && ScreenshotRules.IsImage(path);

    private void Update()
    {
        if (!_active || _demo != null) { Schedule(); Publish(); return; }
        var now = Services.Clock();
        foreach (string path in _tracker.SettlePaths(now))
        {
            if (!Services.FileExists(path)) { _tracker.Removed(path); continue; }
            if (Services.CreatedUtc(path) is not { } created || !ScreenshotRules.IsFresh(created, Services.UtcNow()))
            { _tracker.Reject(path); continue; }
            long? length = Services.Length(path);
            if (length > ScreenshotRules.MaxBytes) { _tracker.Reject(path); continue; }
            if (_tracker.LengthSample(path, length, now)) BeginDecode(path);
        }
        if (_copiedUntil is { } until && now >= until) { _copied = ScreenshotCopied.None; _copiedUntil = null; }
        _tracker.Expire(now);
        Publish(); Schedule();
    }

    private async void BeginDecode(string path)
    {
        if (!_decoding.Add(path)) return;
        int generation = _generation;
        ScreenshotImage? image;
        try { image = await Services.Background(() => Services.Decode(path)); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException) { image = null; }
        _decoding.Remove(path);
        if (generation != _generation || !_active) return;
        var now = Services.Clock();
        if (image == null) _tracker.SettleFailed(path, now);
        else if (_tracker.Settled(path, image.Width, image.Height, now) is { } item)
        {
            _thumbnails[item.Id] = image.Thumbnail;
            _latest = (item.DisplayName, now);
        }
        Update();
    }

    private void Publish(bool force = false)
    {
        _snapshot = _tracker.Snapshot(Services.Clock());
        // Thumbnails live only while their screenshot is in the visible batch.
        foreach (string id in _thumbnails.Keys.Where(id => _tracker.Batch.All(i => i.Id != id)).ToArray()) _thumbnails.Remove(id);
        var s = Snapshot;
        string signature = $"{Presentation.ContentKey}|{_copied}|{Status}|"
            + string.Join(';', s.Items.Select(i => $"{i.Id}:{i.DisplayName}:{_thumbnails.ContainsKey(i.Id)}"));
        if (force || signature != _lastSignature)
        { _lastSignature = signature; PresentationChanged?.Invoke(this, EventArgs.Empty); StatusChanged?.Invoke(this, EventArgs.Empty); }
    }

    private void Schedule()
    {
        if (!_active || _demo != null) { _timer?.Stop(); return; }
        var now = Services.Clock();
        var dates = new[] { _tracker.NextTick(now), _copiedUntil }.Where(d => d != null).Select(d => d!.Value).ToArray();
        if (dates.Length == 0) { _timer?.Stop(); return; }
        var target = dates.Min();
        if (target - now < TimeSpan.FromMilliseconds(20)) target = now + TimeSpan.FromMilliseconds(20);
        _timer ??= new DispatcherTimer();
        if (_timer.Tag == null) { _timer.Tick += (_, _) => { _timer.Stop(); Update(); }; _timer.Tag = this; }
        _timer.Stop(); _timer.Interval = target - now; _timer.Start();
    }

    public CardPresentation Presentation
    {
        get
        {
            var s = Snapshot;
            if (_demo == null && (!IsEnabled || s.Form == ScreenshotForm.Hidden)) return CardPresentation.Hidden;
            bool expanded = _hovered || (_dragging && !_drawerOpen) || _demoExpanded;
            var visibility = expanded ? CardVisibility.Expanded : CardVisibility.Normal;
            // Expanded holds the pointer's target (Copy, Go to folder) still while other cards come and go.
            return new(visibility, Surface, $"{visibility}|{s.Form}|{s.Count}|{Privacy}|{s.Items.FirstOrDefault()?.Id}",
                PodVisualSpec.CardHeightCollapsed, HoldsPointerCriticalUi: expanded);
        }
    }

    private ScreenshotsCardView CreateView()
    {
        var view = new ScreenshotsCardView { DragData = DragData };
        view.CopyFolderPressed += CopyFolderPath; view.GoToFolderPressed += GoToFolder;
        view.CopyTextPressed += () => _ = CopyText();
        view.TilePressed += OpenImageItem; view.OpenImagePressed += OpenImageItem; view.DragStarted += DragStarted; view.DragEnded += DragEnded;
        return view;
    }
    public FrameworkElement CreateContentView() => CreateView();
    public void ApplyContent(FrameworkElement view) => ApplyDrawerCard(view, Presentation.Visibility == CardVisibility.Expanded);
    public void ApplyDrawerCard(FrameworkElement view, bool expanded)
    {
        if (view is ScreenshotsCardView card)
            card.Apply(new ScreenshotCardState(Snapshot, _demoThumbnails ?? _thumbnails,
                expanded, Privacy, _copied, Surface));
    }
    public void SetHovered(bool hovered)
    {
        // A drag-out leaves the card at once; keep it open until the drag ends.
        if (_dragging && !hovered) return;
        _hovered = hovered;
        _tracker.SetHeld(hovered || _drawerOpen, Services.Clock());
        Publish(true); Schedule();
    }
    public void SetDrawerOpen(bool open)
    {
        _drawerOpen = open;
        _tracker.SetHeld(open || _hovered || _dragging, Services.Clock());
        Publish(true); Schedule();
    }
    private void DragStarted()
    { _dragging = true; _tracker.SetHeld(true, Services.Clock()); Publish(true); Schedule(); }
    private void DragEnded(bool overCard)
    {
        // Dragged out of the drawer: the automatic card was never hovered.
        _dragging = false; _hovered = overCard && !_drawerOpen;
        _tracker.SetHeld(_hovered || _drawerOpen, Services.Clock());
        Publish(true); Schedule();
    }
    public void OnCardClicked()
    {
        if (IsDemo || Snapshot.Items.FirstOrDefault() is not { } newest) return;
        OpenItem(newest.Id);
    }

    public void OpenItem(string id)
    {
        if (IsDemo || Find(id) is not { } item || !Valid(item)) return;
        Try(() => Services.OpenImage(item.Path));
        _tracker.Dismiss(); Publish(true); Schedule();
    }

    public void OpenImageItem(string id) => OpenItem(id);

    public IReadOnlyList<string> GetRecentScreenshotPaths()
    {
        if (IsDemo) return new[] { "demo-0", "demo-1", "demo-2" };
        string folder = Folder;
        if (string.IsNullOrEmpty(folder)) folder = Services.ResolveFolder();
        if (!Services.FolderExists(folder)) return Array.Empty<string>();
        try
        {
            return Services.Enumerate(folder)
                .Where(p => ScreenshotRules.IsImage(p) && !p.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                .Select(p => (Path: p, Created: Services.CreatedUtc(p) ?? DateTime.MinValue))
                .OrderByDescending(p => p.Created)
                .Take(3)
                .Select(p => p.Path)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    private ScreenshotItem? Find(string id) => _tracker.Batch.FirstOrDefault(i => i.Id == id);
    // Actions only ever use tracked paths that are still direct children of the folder; a missing file leaves the batch.
    private bool Valid(ScreenshotItem item)
    {
        if (ScreenshotRules.IsDirectChild(Folder, item.Path) && Services.FileExists(item.Path)) return true;
        _tracker.Removed(item.Path); Publish(true); Schedule();
        return false;
    }
    public void RevealItem(string id)
    {
        if (IsDemo || Find(id) is not { } item || !Valid(item)) return;
        Try(() => Services.Reveal(item.Path));
        _tracker.Dismiss(); Publish(true); Schedule();
    }
    public void GoToFolder()
    {
        if (IsDemo) return;
        var paths = _tracker.Batch.Where(i => ScreenshotRules.IsDirectChild(Folder, i.Path) && Services.FileExists(i.Path)).Select(i => i.Path).ToArray();
        if (paths.Length == 0) { OpenFolder(); return; }
        Try(() => Services.RevealMany(Folder, paths));
    }
    public void OpenFolder()
    {
        if (IsDemo) return;
        if (string.IsNullOrEmpty(Folder)) Folder = Services.ResolveFolder();
        if (Services.FolderExists(Folder)) Try(() => Services.OpenFolder(Folder));
    }

    public void CopyFolderPath()
    {
        if (IsDemo) { ShowCopied(ScreenshotCopied.Folder); return; }
        if (!string.IsNullOrEmpty(Folder) && Services.SetClipboard(ScreenshotClipboard.Text(Folder))) ShowCopied(ScreenshotCopied.Folder);
    }
    // Reads the text in the screenshot on this device and copies it. One recognition at a time.
    public async Task CopyText()
    {
        if (IsDemo) { ShowCopied(ScreenshotCopied.Text); return; }
        if (_recognizing || Snapshot.Form != ScreenshotForm.One || Find(Snapshot.Items[0].Id) is not { } item || !Valid(item)) return;
        _recognizing = true;
        string? text;
        try { text = await Services.RecognizeText(item.Path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException
            or ArgumentException or InvalidOperationException) { text = null; }
        finally { _recognizing = false; }
        if (!_active) return;
        if (text == null) ShowCopied(ScreenshotCopied.TextUnavailable);
        else if (text.Length == 0) ShowCopied(ScreenshotCopied.NoText);
        else if (Services.SetClipboard(ScreenshotClipboard.Text(text))) ShowCopied(ScreenshotCopied.Text);
    }

    private void ShowCopied(ScreenshotCopied kind)
    {
        _copied = kind;
        _copiedUntil = Services.Clock() + CopiedFor;
        Publish(true);
        if (_demo == null) Schedule();
        else _dispatcher?.BeginInvoke(async () => { await Task.Delay(CopiedFor); _copied = ScreenshotCopied.None; Publish(true); });
    }
    private IDataObject? DragData(string id) =>
        IsDemo || Find(id) is not { } item || !Valid(item) ? null : ScreenshotClipboard.Files(new[] { item.Path });
    private static void Try(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception) { }
    }

    public Geometry LauncherIcon => MaterialSymbols.ScreenshotFrame2;
    public Color LauncherColor => Surface;
    // The newest shots, ready to drag, and a way to take another.
    public DrawerHome? Home
    {
        get
        {
            System.Windows.Controls.Button Capture() => PodHome.Button("Capture", TakeScreenshot, filled: true, Surface);
            var paths = GetRecentScreenshotPaths();
            if (paths.Count == 0)
                return new DrawerHome("Take your first", null, "Take your first", "none", () => new FrameworkElement[]
                    { PodHome.Note("It shows up here, ready to drag into a chat."), PodHome.Row(Capture()) });
            string? age = Services.CreatedUtc(paths[0]) is { } taken ? PodHome.ShortAge(DateTime.UtcNow - taken) : null;
            return new DrawerHome("Last one", age, "Recent Screenshots", $"{Privacy}|" + string.Join('|', paths), () => new FrameworkElement[]
            {
                new RecentScreenshotsExpandedView(this, large: true),
                PodHome.Row(PodHome.Round(MaterialSymbols.FolderCopy, "Open Screenshots folder", OpenFolder), Capture())
            });
        }
    }
    public void HomeClicked() => TakeScreenshot();

    // The drawer closes first so it isn't in the picture.
    private void TakeScreenshot()
    {
        if (IsDemo) return;
        MainWindow.Instance?.CloseModuleDrawer();
        Services.HideAod();
        Services.LaunchScreenClip();
    }

    public void ShowDemo(ScreenshotsDemoKind kind)
    {
        if (kind is ScreenshotsDemoKind.RecentMini or ScreenshotsDemoKind.RecentMiniExpanded)
        {
            MainWindow.Instance?.AodView.Expand(_recentMini);
            return;
        }
        if (kind == ScreenshotsDemoKind.RecentMiniCollapsed)
        {
            MainWindow.Instance?.AodView.CollapseExpanded();
            return;
        }
        int count = kind switch { ScreenshotsDemoKind.Several or ScreenshotsDemoKind.SeveralExpanded => 3, ScreenshotsDemoKind.Many => 7, _ => 1 };
        var items = Enumerable.Range(0, Math.Min(count, ScreenshotTracker.ShownItems))
            .Select(i => new ScreenshotItem("demo-" + i, "", $"Screenshot 2026-10-21 1432{5 - i:00}.png", 1920, 1080, TimeSpan.Zero)).ToArray();
        _demo = new(count == 1 ? ScreenshotForm.One : ScreenshotForm.Several, items, count);
        _demoThumbnails = items.Select((item, i) => (item.Id, DemoImage(i))).ToDictionary(p => p.Id, p => p.Item2);
        _demoExpanded = kind is ScreenshotsDemoKind.OneExpanded or ScreenshotsDemoKind.Expanded or ScreenshotsDemoKind.SeveralExpanded or ScreenshotsDemoKind.Privacy;
        _demoPrivacy = kind == ScreenshotsDemoKind.Privacy;
        _copied = kind switch
        {
            ScreenshotsDemoKind.TextCopied => ScreenshotCopied.Text,
            ScreenshotsDemoKind.NoText => ScreenshotCopied.NoText,
            _ => ScreenshotCopied.None
        };
        _timer?.Stop(); Publish(true);
    }
    public void StopDemo()
    {
        if (_demo == null) return;
        _demo = null; _demoThumbnails = null; _demoExpanded = _demoPrivacy = false; _copied = ScreenshotCopied.None;
        Publish(true); Update();
    }

    // A small drawn window, so demos and previews never need a real screenshot.
    public static BitmapSource DemoImage(int variant)
    {
        const int width = 480, height = 270;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var accents = new[] { Color.FromRgb(0x18, 0x5F, 0xA5), Color.FromRgb(0x53, 0x4A, 0xB7), Color.FromRgb(0x99, 0x3C, 0x1D) };
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E)), null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new SolidColorBrush(accents[variant % 3]), null, new Rect(0, 0, width, 22));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B)), null, new Rect(0, 22, 110, height - 22));
            var line = new SolidColorBrush(Color.FromRgb(0x5A, 0x5A, 0x5A));
            for (int i = 0; i < 9; i++) dc.DrawRoundedRectangle(line, null, new Rect(126, 40 + i * 24, 300 - (i * 37 % 120), 9), 3, 3);
            for (int i = 0; i < 6; i++) dc.DrawRoundedRectangle(line, null, new Rect(12, 40 + i * 22, 80, 8), 3, 3);
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual); bitmap.Freeze();
        return bitmap;
    }
}
