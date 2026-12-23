using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Native;
using AgyPet.Notifications;
using AgyPet.Utils;
using Microsoft.Win32;

namespace AgyPet.Modules.Downloads;

public sealed class DownloadsServices
{
    private static readonly Stopwatch Monotonic = Stopwatch.StartNew();
    public Func<TimeSpan> Clock { get; init; } = () => Monotonic.Elapsed;
    public Func<DateTime> UtcNow { get; init; } = () => DateTime.UtcNow;
    public Func<string, DateTime?> CreatedUtc { get; init; } = path => { try { return File.GetCreationTimeUtc(path); } catch { return null; } };
    public Func<string, long?> Length { get; init; } = path => { try { return new FileInfo(path).Length; } catch { return null; } };
    public Func<string> ResolveFolder { get; init; } = () => KnownFolders.Downloads;
    public Func<string, long?> ProbeSize { get; init; } = FileSizeProbe.Read;
    public Func<string, bool> FileExists { get; init; } = File.Exists;
    public Func<string, bool> FolderExists { get; init; } = Directory.Exists;
    public Func<string, IEnumerable<string>> Enumerate { get; init; } = folder => Directory.EnumerateFiles(folder);
    public Action<string> Reveal { get; init; } = ShellReveal.File;
    public Action<string> OpenFolder { get; init; } = ShellReveal.Folder;
    public Action<string, string, string, IReadOnlyList<ToastNotificationService.ToastAction>, DateTimeOffset> ShowToast { get; init; } =
        (key, title, body, actions, expires) => ToastNotificationService.ShowModuleToast(DownloadsModule.ModuleId,
            key, title, body, actions, expires, c => c.Downloads.Enabled && c.Downloads.NotificationsEnabled);
    public Action<string> RemoveToast { get; init; } = key => ToastNotificationService.RemoveModuleToast(DownloadsModule.ModuleId, key);
    public bool UseWatcher { get; init; } = true;
    public bool UseSystemEvents { get; init; } = true;
    public bool UseToastRouting { get; init; } = true;
}

public enum DownloadsDemoKind { Single, Several, Paused, Finished, FinishedSeveral, Expanded, ExpandedMany, Privacy, RecentMiniCollapsed, RecentMiniExpanded }

public sealed class DownloadsModule : IPodCardModule, IPodModuleAccess, IModuleLifecycle, AgyPet.Modules.Minis.IMiniSource
{
    public const string ModuleId = "downloads";
    public static readonly Color DownloadingSurface = PodVisualSpec.White, FinishedSurface = PodVisualSpec.Chartreuse;
    public static readonly Color Surface = DownloadingSurface;
    public DownloadsServices Services { get; private set; }
    private readonly DownloadTracker _tracker = new();
    private DownloadSnapshot? _demo;
    private bool _demoExpanded, _demoPrivacy;
    private DownloadSnapshot _snapshot = new(Array.Empty<DownloadRow>(), DownloadForm.Hidden, 0, 0, 0);
    private DownloadFolderWatcher? _watcher;
    private DispatcherTimer? _timer;
    private Dispatcher? _dispatcher;
    private bool _started, _active, _hovered, _drawerOpen;
    private TimeSpan? _rescanAt, _toastAt;
    private TimeSpan? _scheduledAt;
    private HashSet<string> _dormant = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<DownloadRow> _toastBatch = new();
    private readonly Dictionary<string, string> _toastPaths = new();
    private readonly Queue<string> _toastKeys = new();
    private DownloadRow? _lastFinished;
    private string? _lastSignature;
    private static DownloadsSettings Settings => SettingsService.Instance.Downloads;

    private readonly RecentDownloadsMini _recentMini;
    public IReadOnlyList<AgyPet.Modules.Minis.IMiniProvider> Minis { get; }
    public RecentDownloadsMini RecentMini => _recentMini;

    public DownloadsModule(DownloadsServices? services = null)
    {
        Services = services ?? new DownloadsServices();
        _recentMini = new RecentDownloadsMini(this);
        Minis = new AgyPet.Modules.Minis.IMiniProvider[] { _recentMini };
    }
    public void UseServices(DownloadsServices services)
    { if (_started) throw new InvalidOperationException("Set services before Start."); Services = services; }
    public string Id => ModuleId;
    public string Name => "Downloads";
    public string Description => "Downloads folder activity and completion";
    public bool HasSettings => true;
    public NormalPodSize NormalSize => NormalPodSize.Medium;
    public bool IsEnabled { get => SettingsService.Instance.DownloadsEnabled; set => SettingsService.Instance.DownloadsEnabled = value; }
    public bool IsDemo => _demo != null;
    public bool IsTimerRunning => _timer?.IsEnabled == true;
    public string Folder { get; private set; } = "";
    public string Status { get; private set; } = "Disabled";
    public DownloadSnapshot Snapshot => _demo ?? _snapshot;
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? PresentationChanged;
    public event EventHandler? StatusChanged;
    private bool Privacy => PodPrivacy.Hides(PodPrivacy.Downloads) || _demoPrivacy;

    public void Start()
    {
        if (_started) return;
        _started = true;
        _dispatcher = Dispatcher.CurrentDispatcher;
        SettingsService.Instance.PropertyChanged += SettingsChanged;
        if (Services.UseToastRouting) ToastNotificationService.SubscribeModule(ModuleId, HandleToastAction);
        if (Services.UseSystemEvents) SystemEvents.PowerModeChanged += PowerChanged;
        if (IsEnabled) Activate();
    }
    public void Stop()
    {
        if (!_started) return;
        Deactivate(); _started = false;
        SettingsService.Instance.PropertyChanged -= SettingsChanged;
        if (Services.UseToastRouting) ToastNotificationService.UnsubscribeModule(ModuleId, HandleToastAction);
        if (Services.UseSystemEvents) SystemEvents.PowerModeChanged -= PowerChanged;
        StopDemo();
    }
    private void SettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsService.DownloadsEnabled) or nameof(SettingsService.Downloads))
        {
            if (_started && IsEnabled && !_active) Activate();
            else if (!IsEnabled) { Deactivate(); StopDemo(); }
            PropertyChanged?.Invoke(this, new(nameof(IsEnabled)));
            Evaluate();
        }
        else if (e.PropertyName is nameof(SettingsService.PrivacyMode) or nameof(SettingsService.PrivacyHides))
        {
            if (Privacy) foreach (string key in _toastKeys) Services.RemoveToast(key);
            Publish(true);
        }
    }
    private void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
            _dispatcher?.BeginInvoke(() => { if (_started) RetryFolder(); });
    }
    private void Activate() { _active = true; RetryFolder(); }
    private void Deactivate()
    {
        _active = _hovered = false;
        _watcher?.Dispose(); _watcher = null; _timer?.Stop();
        _tracker.Clear(); _dormant = new(StringComparer.OrdinalIgnoreCase);
        _rescanAt = _toastAt = _scheduledAt = null; _toastBatch.Clear(); _lastFinished = null;
        foreach (string key in _toastKeys) Services.RemoveToast(key);
        _toastKeys.Clear(); _toastPaths.Clear(); Status = "Disabled";
        Publish(true);
    }

    public void RetryFolder()
    {
        if (!_active) { Folder = Services.ResolveFolder(); StatusChanged?.Invoke(this, EventArgs.Empty); return; }
        string folder = Services.ResolveFolder();
        if (!string.Equals(Folder, folder, StringComparison.OrdinalIgnoreCase))
        { _watcher?.Dispose(); _watcher = null; _tracker.Clear(); _toastPaths.Clear(); _lastFinished = null; }
        Folder = folder;
        try
        {
            if (!Services.FolderExists(Folder)) throw new DirectoryNotFoundException();
            if (Services.UseWatcher && _watcher == null)
                _watcher = new(Folder, Dispatcher.CurrentDispatcher, ProcessChange, path => Volatile.Read(ref _dormant).Contains(path));
            var files = Services.Enumerate(Folder).Where(p => TempFileRules.IsDirectChild(Folder, p) && TempFileRules.TryParse(p, out _));
            _tracker.Reconcile(files.Select(p => (p, Services.ProbeSize(p))), Services.Clock(), FinalExists);
            Status = "Watching " + Folder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _watcher?.Dispose(); _watcher = null; _tracker.Clear();
            Status = Services.FolderExists(Folder) ? "Downloads folder unavailable" : "Downloads folder not found";
        }
        Evaluate();
    }

    // Public input boundary also lets tests drive genuine watcher events against fake services.
    public void ProcessChange(FolderChange change)
    {
        if (!_active) return;
        if (change.Kind == FolderChangeKind.Error)
        { _rescanAt ??= Services.Clock() + TimeSpan.FromMilliseconds(500); Schedule(); return; }
        if (!TempFileRules.IsDirectChild(Folder, change.Path)) return;
        var now = Services.Clock();
        switch (change.Kind)
        {
            case FolderChangeKind.Appeared:
                if (Services.FileExists(change.Path)) _tracker.Appeared(change.Path, Services.ProbeSize(change.Path), now); break;
            case FolderChangeKind.Renamed:
                if (change.OldPath == null || !TempFileRules.IsDirectChild(Folder, change.OldPath)) break;
                if (!TempFileRules.TryParse(change.Path, out _) && Services.ProbeSize(change.Path) is { } finalSize)
                    _tracker.Sample(change.OldPath, finalSize, now);
                _tracker.Renamed(change.OldPath, change.Path, now); break;
            case FolderChangeKind.Removed:
                TempFileRules.TryParse(change.Path, out var temp);
                _tracker.Removed(change.Path, now, temp != null && FinalExists(temp.FinalPath)); break;
            case FolderChangeKind.Wake: _tracker.Wake(change.Path, now); break;
        }
        Update(probe: false);
    }
    private bool FinalExists(string path) => TempFileRules.IsDirectChild(Folder, path) && Services.FileExists(path)
        // Firefox creates an empty final-name placeholder before transferring; do not mistake it for success.
        && Services.ProbeSize(path) is > 0;

    public void Evaluate()
    {
        _scheduledAt = null;
        Update(probe: true);
    }
    private void Update(bool probe)
    {
        if (!_active || _demo != null) { Schedule(); Publish(); return; }
        var now = Services.Clock();
        if (_rescanAt is { } rescan && now >= rescan)
        { _rescanAt = null; _watcher?.Dispose(); _watcher = null; RetryFolder(); return; }
        foreach (string path in probe ? _tracker.ProbePaths(now) : Array.Empty<string>())
        {
            if (!Services.FileExists(path))
            { TempFileRules.TryParse(path, out var info); _tracker.Removed(path, now, info != null && FinalExists(info.FinalPath)); }
            else _tracker.Sample(path, Services.ProbeSize(path), now);
        }
        foreach (var done in _tracker.DrainCompletions())
        {
            _lastFinished = done;
            string key = "done-" + done.Id;
            _toastPaths[key] = done.FinalPath!; _toastKeys.Enqueue(key);
            while (_toastKeys.Count > 128) _toastPaths.Remove(_toastKeys.Dequeue());
            if (Settings.NotificationsEnabled) { _toastBatch.Add(done); _toastAt ??= now + TimeSpan.FromSeconds(2); }
        }
        if (_toastAt is { } toastDue && now >= toastDue)
        {
            if (_toastBatch.Count > 0 && Settings.NotificationsEnabled)
            {
                var last = _toastBatch[^1];
                string title = _toastBatch.Count == 1 ? "Download complete · Pod" : $"{_toastBatch.Count} downloads complete · Pod";
                string body = Privacy ? "A download finished" : _toastBatch.Count == 1
                    ? last.DisplayName + " · " + TempFileRules.FormatBytes(last.Bytes) : $"{_toastBatch.Count} files finished";
                Services.ShowToast("done-" + last.Id, title, body,
                    new[] { new ToastNotificationService.ToastAction("Show in folder", "show") }, DateTimeOffset.UtcNow.AddHours(1));
            }
            _toastBatch.Clear(); _toastAt = null;
        }
        Publish(); Schedule();
    }

    private void Publish(bool force = false)
    {
        _snapshot = _tracker.Snapshot(Services.Clock(), Settings.ShowFinished);
        Volatile.Write(ref _dormant, _tracker.DormantPaths.ToHashSet(StringComparer.OrdinalIgnoreCase));
        var s = Snapshot;
        string signature = $"{Presentation.ContentKey}|{s.Bytes}|{s.Speed:0}|{s.ActivityStep}|{Status}|{_lastFinished?.Id}|"
            + string.Join(';', s.Rows.Select(r => $"{r.Id}:{r.DisplayName}:{r.Bytes}:{r.Speed:0}:{r.State}"));
        if (force || signature != _lastSignature)
        { _lastSignature = signature; PresentationChanged?.Invoke(this, EventArgs.Empty); StatusChanged?.Invoke(this, EventArgs.Empty); }
    }
    private void Schedule()
    {
        if (!_active || _demo != null) { _timer?.Stop(); _scheduledAt = null; return; }
        var now = Services.Clock();
        var dates = new[] { _tracker.NextTick(now), _rescanAt, _toastAt }.Where(d => d != null).Select(d => d!.Value).ToArray();
        if (dates.Length == 0) { _timer?.Stop(); _scheduledAt = null; return; }
        var target = dates.Min();
        if (target - now < TimeSpan.FromMilliseconds(50)) target = now + TimeSpan.FromMilliseconds(50);
        // Name events must not postpone the existing sample deadline or re-probe other files.
        if (_timer?.IsEnabled == true && _scheduledAt is { } scheduled && scheduled <= target) return;
        _timer?.Stop();
        _timer ??= new DispatcherTimer();
        if (_timer.Tag == null) { _timer.Tick += (_, _) => Evaluate(); _timer.Tag = this; }
        _scheduledAt = target;
        _timer.Interval = target - now; _timer.Start();
    }
    public CardPresentation Presentation
    {
        get
        {
            var s = Snapshot;
            if (_demo == null && (!IsEnabled || s.Form == DownloadForm.Hidden)) return CardPresentation.Hidden;
            var visibility = _hovered || _demoExpanded ? CardVisibility.Expanded : CardVisibility.Normal;
            return new(visibility, s.Form == DownloadForm.Finished ? FinishedSurface : Surface,
                $"{visibility}|{s.Form}|{s.Rows.Count}|{Privacy}");
        }
    }
    private DownloadsCardView CreateView()
    {
        var view = new DownloadsCardView();
        view.RowPressed += RowPressed; view.OpenFolderPressed += OpenFolder;
        return view;
    }
    public FrameworkElement CreateContentView() => CreateView();
    public void ApplyContent(FrameworkElement view) => ApplyDrawerCard(view, Presentation.Visibility == CardVisibility.Expanded);
    public void ApplyDrawerCard(FrameworkElement view, bool expanded)
    { if (view is DownloadsCardView card) card.Apply(Snapshot, expanded, Privacy); }
    public void SetHovered(bool hovered)
    { _hovered = hovered; _tracker.SetHeld(hovered || _drawerOpen, Services.Clock()); Publish(true); Schedule(); }
    public void SetDrawerOpen(bool open)
    { _drawerOpen = open; _tracker.SetHeld(open || _hovered, Services.Clock()); Publish(true); Schedule(); }
    public void OnCardClicked()
    {
        var done = Snapshot.Form == DownloadForm.Finished ? Snapshot.Rows.FirstOrDefault() : null;
        if (done == null) OpenFolder(); else RowPressed(done.Id);
    }
    public void RowPressed(string id)
    {
        if (IsDemo) return;
        var item = _snapshot.Rows.FirstOrDefault(r => r.Id == id);
        if (item?.FinalPath is { } path) { Reveal(path); _tracker.Dismiss(id); Publish(true); Schedule(); }
        else OpenFolder();
    }
    public void OpenFolder()
    {
        if (IsDemo) return;
        if (string.IsNullOrEmpty(Folder)) Folder = Services.ResolveFolder();
        try { if (Services.FolderExists(Folder)) Services.OpenFolder(Folder); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
    }
    private void Reveal(string path)
    {
        if (TempFileRules.IsDirectChild(Folder, path) && Services.FileExists(path))
        {
            try { Services.Reveal(path); } catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException) { }
        }
        else OpenFolder();
    }
    public void HandleToastAction(string action, string key)
    {
        if (IsDemo || !IsEnabled || action is not ("show" or "open")) return;
        if (_toastPaths.TryGetValue(key, out string? path)) Reveal(path); else OpenFolder();
    }
    public sealed record RecentDownloadItem(string Path, string DisplayName, long Bytes, DateTime CreatedUtc);

    public IReadOnlyList<RecentDownloadItem> GetRecentDownloads()
    {
        if (IsDemo)
        {
            var now = Services.UtcNow();
            return new RecentDownloadItem[]
            {
                new("installer.exe", "installer.exe", 78600000, now.AddMinutes(-12)),
                new("image.jpeg", "image.jpeg", 3400000, now.AddHours(-1)),
                new("document.pdf", "document.pdf", 12600000, now.AddDays(-1))
            };
        }
        string folder = Folder;
        if (string.IsNullOrEmpty(folder)) folder = Services.ResolveFolder();
        if (!Services.FolderExists(folder)) return Array.Empty<RecentDownloadItem>();
        try
        {
            return Services.Enumerate(folder)
                .Where(p => !TempFileRules.IsTempFile(p) && !Directory.Exists(p) && Services.FileExists(p) && (Services.Length(p) ?? 0) > 0)
                .Select(p =>
                {
                    long bytes = Services.Length(p) ?? 0;
                    var created = Services.CreatedUtc(p) ?? DateTime.MinValue;
                    return new RecentDownloadItem(p, Path.GetFileName(p), bytes, created);
                })
                .OrderByDescending(p => p.CreatedUtc)
                .Take(3)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<RecentDownloadItem>();
        }
    }

    public Geometry LauncherIcon => MaterialSymbols.ArrowDownward;
    public Color LauncherColor => FinishedSurface;
    // The newest files, ready to drag anywhere.
    public DrawerHome? Home
    {
        get
        {
            var files = GetRecentDownloads();
            if (files.Count == 0)
                return new DrawerHome("Nothing yet", null, "Nothing yet", "none", () => new FrameworkElement[]
                {
                    PodHome.Note("Your next download lands here, ready to drag anywhere."),
                    PodHome.Row(PodHome.Button("Open folder", OpenFolder, filled: false, FinishedSurface))
                });
            var now = Services.UtcNow();
            return new DrawerHome(Privacy ? "Last file" : files[0].DisplayName, PodHome.ShortAge(now - files[0].CreatedUtc), "Recent Downloads",
                $"{Privacy}|" + string.Join('|', files.Select(f => f.Path + TempFileRules.FormatAge(now - f.CreatedUtc))),
                () => new FrameworkElement[] { new RecentDownloadsExpandedView(this, large: true),
                    PodHome.Row(PodHome.Button("Open folder", OpenFolder, filled: false, FinishedSurface)) });
        }
    }
    public void HomeClicked() => OpenFolder();

    public void ShowDemo(DownloadsDemoKind kind)
    {
        if (kind == DownloadsDemoKind.RecentMiniCollapsed)
        {
            MainWindow.Instance?.AodView.CollapseExpanded();
            return;
        }
        if (kind == DownloadsDemoKind.RecentMiniExpanded)
        {
            MainWindow.Instance?.AodView.Expand(_recentMini);
            return;
        }
        int count = kind is DownloadsDemoKind.Several or DownloadsDemoKind.FinishedSeveral ? 3 : kind == DownloadsDemoKind.ExpandedMany ? 6 : 1;
        var state = kind == DownloadsDemoKind.Paused ? DownloadState.Paused : kind is DownloadsDemoKind.Finished or DownloadsDemoKind.FinishedSeveral
            ? DownloadState.Completed : DownloadState.Active;
        var rows = Enumerable.Range(0, count).Select(i => new DownloadRow("demo-" + i, "", "installer.exe",
            142 * 1024 * 1024, state == DownloadState.Active ? 8.3 * 1024 * 1024 : 0, state, null, state == DownloadState.Completed ? TimeSpan.FromSeconds(12) : null, TimeSpan.Zero, state == DownloadState.Completed ? TimeSpan.FromSeconds(12) : null)).ToArray();
        _demo = new(rows, state == DownloadState.Completed ? DownloadForm.Finished : state == DownloadState.Paused ? DownloadForm.Paused : DownloadForm.Active,
            rows.Sum(r => r.Bytes), rows.Sum(r => r.Speed), 1);
        _demoExpanded = kind is DownloadsDemoKind.Expanded or DownloadsDemoKind.ExpandedMany or DownloadsDemoKind.Privacy;
        _demoPrivacy = kind == DownloadsDemoKind.Privacy; _timer?.Stop(); Publish(true);
    }
    public void StopDemo()
    { if (_demo == null) return; _demo = null; _demoExpanded = _demoPrivacy = false; Evaluate(); }
}
