using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Downloads;
using AgyPet.Modules.Screenshots;
using AgyPet.Utils;

namespace AgyPet.Modules.Files;

// One line of the drawer. Path is null while it's still downloading, Type while it's hidden.
public sealed record RecentFile(string Name, string? Type, string Value, double Weight, string? Path);
// Title and Detail sum it up while the drawer card is closed. Key changes when other files are listed.
public sealed record RecentFiles(string Title, string Detail, string Key, bool Hidden, IReadOnlyList<RecentFile> Files);

// Downloads and Screenshots in one card and one drawer circle (docs/files-redesign-plan.md). The two still do their own work: each has its folder,
// switch, privacy setting and always-on pills. This decides which of them is in front.
public sealed class FilesModule : IPodCardModule, IPodModuleAccess
{
    public const string ModuleId = "files";
    private static readonly TimeSpan RecentFor = TimeSpan.FromSeconds(2);

    private FilesSide _front = FilesSide.Downloads, _drawerSide = FilesSide.Downloads;
    private bool _shotWaits, _drawerOpen, _hadBehind;
    private FileMoment? _seenShot;
    private string? _seenDownload;
    private (FilesSide Side, string Key, TimeSpan At, RecentFiles Files)? _recent;

    public DownloadsModule Downloads { get; }
    public ScreenshotsModule Screenshots { get; }

    public FilesModule(DownloadsModule downloads, ScreenshotsModule screenshots)
    {
        (Downloads, Screenshots) = (downloads, screenshots);
        downloads.PresentationChanged += (_, _) => DownloadsChanged();
        screenshots.PresentationChanged += (_, _) => ScreenshotsChanged();
        downloads.PropertyChanged += (_, _) => PropertyChanged?.Invoke(this, new(nameof(IsEnabled)));
        screenshots.PropertyChanged += (_, _) => PropertyChanged?.Invoke(this, new(nameof(IsEnabled)));
    }

    public string Id => ModuleId;
    public string Name => "Files";
    public string Description => "Downloads and screenshots, ready to drag anywhere";
    public bool HasSettings => true;
    public bool IsEnabled { get => SettingsService.Instance.FilesEnabled; set => SettingsService.Instance.FilesEnabled = value; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? PresentationChanged;

    // For the tile in Settings: what's on, or what's wrong with a folder.
    public string Status
    {
        get
        {
            var on = new (bool On, string Status)[] { (Downloads.IsEnabled, Downloads.Status), (Screenshots.IsEnabled, Screenshots.Status) }.Where(s => s.On).ToList();
            if (on.Count == 0) return "Off";
            if (on.Find(s => !s.Status.StartsWith("Watching")).Status is { } trouble) return trouble;
            return on.Count == 2 ? "Downloads, screenshots" : Downloads.IsEnabled ? "Downloads only" : "Screenshots only";
        }
    }

    // ---- which one is in front

    private CardPresentation Card(FilesSide side) => side == FilesSide.Downloads ? Downloads.Presentation : Screenshots.Presentation;
    private bool Has(FilesSide side) => Card(side).Visibility != CardVisibility.Hidden;
    private static FilesSide Other(FilesSide side) => side == FilesSide.Downloads ? FilesSide.Screenshots : FilesSide.Downloads;

    public FilesSide Front => Has(_front) || !Has(Other(_front)) ? _front : Other(_front);
    // The one that waits as a circle beside the card.
    public FilesSide? Behind => Has(FilesSide.Downloads) && Has(FilesSide.Screenshots) ? Other(Front) : null;
    public FileMoment? BehindSince { get; private set; }

    public void Swap()
    {
        if (Behind is not { } side) return;
        _front = side;
        _shotWaits = false;
        Changed();
    }

    private void DownloadsChanged()
    {
        string? newest = Downloads.Snapshot.Rows.FirstOrDefault() is { } row ? row.Id + (row.State == DownloadState.Completed) : null;
        if (newest != _seenDownload && newest != null) Newest(FilesSide.Downloads);
        _seenDownload = newest;
        Changed();
    }

    // A new screenshot takes the card for its few seconds, unless you're using what's on it.
    private void ScreenshotsChanged()
    {
        if (Screenshots.Arrived != _seenShot && Screenshots.Arrived != null)
        {
            Newest(FilesSide.Screenshots);
            if (Has(FilesSide.Downloads) && Downloads.Presentation.Visibility == CardVisibility.Expanded) _shotWaits = true;
            else _front = FilesSide.Screenshots;
        }
        _seenShot = Screenshots.Arrived;
        Changed();
    }

    // The drawer starts on the side where something happened last, but never switches while you look.
    private void Newest(FilesSide side) { if (!_drawerOpen) _drawerSide = side; }

    private void Changed()
    {
        if (!Has(FilesSide.Screenshots)) (_front, _shotWaits) = (FilesSide.Downloads, false);
        else if (_shotWaits && Downloads.Presentation.Visibility != CardVisibility.Expanded) (_front, _shotWaits) = (FilesSide.Screenshots, false);
        if (_hadBehind != (Behind != null))
        {
            _hadBehind = Behind != null;
            BehindSince = _hadBehind ? FileMoment.Now() : null;
        }
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---- the card

    public CardPresentation Presentation => Card(Front) is { Visibility: not CardVisibility.Hidden } card ? card with { ContentKey = $"{Front}|{card.ContentKey}" } : CardPresentation.Hidden;

    public FrameworkElement CreateContentView() => new FilesCardView(Downloads.CreateView(), Screenshots.CreateView());

    public void ApplyContent(FrameworkElement view)
    {
        if (view is not FilesCardView card || Presentation.Visibility is var visibility && visibility == CardVisibility.Hidden) return;
        card.Show(Front);
        if (Front == FilesSide.Downloads) Downloads.Apply(card.Downloads, visibility == CardVisibility.Expanded, card.Seen);
        else Screenshots.Apply(card.Screenshots, visibility == CardVisibility.Expanded, card.Seen);
    }

    public void SetHovered(bool hovered)
    {
        if (hovered)
        {
            if (Front == FilesSide.Downloads) Downloads.SetHovered(true); else Screenshots.SetHovered(true);
            return;
        }
        // Either may have been in front when the pointer came.
        Downloads.SetHovered(false);
        Screenshots.SetHovered(false);
    }

    public void OnCardClicked() { if (Front == FilesSide.Downloads) Downloads.OnCardClicked(); else Screenshots.OnCardClicked(); }

    public FrameworkElement CreateCircleView() => new FilesCircleView();
    public void ApplyCircle(FrameworkElement view)
    {
        if (view is FilesCircleView circle && Behind is { } side)
            circle.Apply(side, Downloads.Snapshot, side == FilesSide.Downloads ? Downloads.Hides : Screenshots.Hides, BehindSince);
    }

    // ---- the drawer

    private static readonly Brush HalfAndHalf = Halves(DownloadsModule.FinishedSurface, ScreenshotsModule.Surface);

    public bool HasBoth => Downloads.IsEnabled && Screenshots.IsEnabled;
    public FilesSide DrawerSide => HasBoth ? _drawerSide : Screenshots.IsEnabled ? FilesSide.Screenshots : FilesSide.Downloads;
    public FileMoment? DrawerSweep { get; private set; }
    public static Color DrawerColour(FilesSide side) => side == FilesSide.Downloads ? DownloadsModule.FinishedSurface : ScreenshotsModule.Surface;

    public Geometry LauncherIcon => MaterialSymbols.Framed(MaterialSymbols.Folder);
    public Color LauncherColor => DrawerColour(DrawerSide);
    public Brush? LauncherBrush => HasBoth ? HalfAndHalf : null;
    public bool KeepsIcon => true;
    // Always the same card: what's going on is at the top of its list.
    public CardPresentation? DrawerCard => new(CardVisibility.Expanded, LauncherColor, $"{DrawerSide}", PodVisualSpec.CardHeightCollapsed);
    public FrameworkElement CreateDrawerCard() => new FilesDrawerView(this);
    public void ApplyDrawerCard(FrameworkElement view, bool expanded) { if (view is FilesDrawerView drawer) drawer.Apply(expanded); }
    public void SetDrawerOpen(bool open) { (_drawerOpen, _recent) = (open, null); if (open) DrawerSweep = null; }

    public void ShowInDrawer(FilesSide side)
    {
        if (side == DrawerSide) return;
        DrawerSweep = FileMoment.Now(DrawerColour(DrawerSide), fromRight: side == FilesSide.Screenshots);
        _drawerSide = side;
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    // The three newest of the side that's shown. The folder is read again only when something changed or some time has passed: a download reports every second.
    public RecentFiles Recent()
    {
        var side = DrawerSide;
        var rows = Downloads.Snapshot.Rows;
        string key = side == FilesSide.Downloads ? $"{Downloads.Hides}|" + string.Join('|', rows.Select(r => $"{r.Id}{r.State}{r.Bytes}{r.Speed:0}")) : $"{Screenshots.Hides}|{Screenshots.Arrived?.At}";
        var now = Downloads.Services.Clock();
        if (_recent is { } kept && kept.Side == side && kept.Key == key && now - kept.At < RecentFor) return kept.Files;
        var files = side == FilesSide.Downloads ? RecentDownloads(rows) : RecentScreenshots();
        _recent = (side, key, now, files);
        return files;
    }

    private RecentFiles RecentDownloads(IReadOnlyList<DownloadRow> rows)
    {
        bool hidden = Downloads.Hides;
        var now = Downloads.Services.UtcNow();
        RecentFile File(string name, string value, double weight, string? path)
        {
            var (stem, type) = FilesLook.Split(name);
            return new(hidden ? "File" : stem, hidden ? null : type, value, weight, path);
        }
        var files = rows.Where(r => r.State != DownloadState.Completed).Select(r => File(r.DisplayName,
                r.State == DownloadState.Paused ? "Paused" : r.Speed > 0 ? TempFileRules.FormatBytes(r.Speed, speed: true) : "Starting", FilesLook.RowWeight(r), null))
            .Concat(Downloads.GetRecentDownloads().Select(f => File(f.DisplayName, PodHome.ShortAge(now - f.CreatedUtc), 800, f.Path))).Take(3).ToList();
        return files.Count == 0 ? new("Nothing yet", "", "none", hidden, files)
            : new(hidden ? "Last file" : files[0].Name, files[0].Value, $"{FilesSide.Downloads}|{hidden}|" + string.Join('|', files.Select(f => f.Name + f.Type + f.Path)), hidden, files);
    }

    private RecentFiles RecentScreenshots()
    {
        bool hidden = Screenshots.Hides;
        var files = Screenshots.GetRecentScreenshotPaths().Select(path => new RecentFile("Screenshot", null, "", 0, path)).ToList();
        if (files.Count == 0) return new("Take your first", "", "no pictures", hidden, files);
        string age = Screenshots.Services.CreatedUtc(files[0].Path!) is { } taken ? PodHome.ShortAge(Screenshots.Services.UtcNow() - taken) : "";
        return new("Last one", age, $"{FilesSide.Screenshots}|{hidden}|" + string.Join('|', files.Select(f => f.Path)), hidden, files);
    }

    private static Brush Halves(Color first, Color second)
    {
        var brush = new LinearGradientBrush(new GradientStopCollection { new(first, 0), new(first, .5), new(second, .5), new(second, 1) }, new Point(0, 0), new Point(1, 1));
        brush.Freeze();
        return brush;
    }
}

// The circle beside the Files card while both have something to show. It isn't a mod of its own: no settings and no place in the drawer.
public sealed class FilesCircleModule : IPodCardModule
{
    public const string ModuleId = "files-circle";
    private readonly FilesModule _files;

    public FilesCircleModule(FilesModule files)
    {
        _files = files;
        files.PresentationChanged += (_, _) => PresentationChanged?.Invoke(this, EventArgs.Empty);
        files.PropertyChanged += (_, e) => PropertyChanged?.Invoke(this, e);
    }

    public string Id => ModuleId;
    public string Name => _files.Name;
    public string Description => _files.Description;
    public bool HasSettings => false;
    public bool IsEnabled { get => _files.IsEnabled; set => _files.IsEnabled = value; }
    public NormalPodSize NormalSize => NormalPodSize.Small;
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? PresentationChanged;

    public CardPresentation Presentation => _files.Behind is { } side
        ? new(CardVisibility.Normal, FilesCircleView.Colour(side, _files.Downloads.Snapshot), side.ToString(), Width: PodVisualSpec.CardWidthCollapsedIdle)
        : CardPresentation.Hidden;
    public FrameworkElement CreateContentView() => _files.CreateCircleView();
    public void ApplyContent(FrameworkElement view) => _files.ApplyCircle(view);
    public void SetHovered(bool hovered) { }
    public void OnCardClicked() => _files.Swap();
}
