using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using AgyPet.Modules.Downloads;
using AgyPet.Modules.Files;

namespace AgyPet.Controls;

// Everything the Downloads side of the Files card displays. Landed: the last file that finished.
public sealed record DownloadsCardState(DownloadSnapshot Snapshot, bool Expanded, bool Privacy, FileMoment? Landed = null, bool Copied = false);

// Downloads (docs/files-redesign-plan.md): the type in huge letters that get heavier with the speed, and lime sweeping in when a file lands.
public sealed class DownloadsCardView : Grid
{
    public const double TextLeft = 43, TypeRight = 9, OpenTextWidth = 148, HiddenTextWidth = 145, SweepMs = 460;
    private const int MostRows = 3;
    private const double KnockAt = 380;

    private readonly CardSweep _sweep = new(SweepMs);
    private readonly MovingText _name = new(12, 16) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(TextLeft, 5, 0, 0) };
    private readonly FileDetail _detail = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(TextLeft, 22, 0, 0) };
    private readonly StackPanel _open = new() { Margin = new Thickness(8, 41, 8, 8), Visibility = Visibility.Collapsed };
    private readonly StackPanel _rows = new();
    private readonly System.Windows.Shapes.Path _hidden = PodHome.Icon(MaterialSymbols.VisibilityOffRounded, 28, Brushes.Black);
    private string _rowsKey = "", _boxId = "";
    private FileMoment? _landed;

    public FileTile Tile { get; } = new();
    public FileType Type { get; } = new(34, 52, .04, 37, right: true)
        { Width = 60, Height = 40, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, TypeRight, 0) };
    public FileType BoxType { get; } = new(56, 164, .045, 72, right: false) { Width = 184, Height = 72 };
    public DragButton Box { get; }
    public CardSweep Sweep => _sweep;
    public IReadOnlyList<FileRow> Rows => _rows.Children.OfType<FileRow>().ToList();
    public CardButton ShowInFolder { get; }
    public CardButton CopyFile { get; }
    public CardButton OpenFolder { get; }
    public string Title => _name.Text;
    public string Detail => _detail.Text;
    public FrameworkElement TitleText => _name;
    public FrameworkElement DetailText => _detail;

    public Func<string, IDataObject?>? DragData { get; set; }
    public event Action<string>? RowPressed, CopyPressed;
    public event Action? OpenFolderPressed, DragStarted;
    public event Action<bool>? DragEnded;

    public DownloadsCardView()
    {
        Box = new DragButton { Height = 72, Content = new Border { Background = PodPill.Track, CornerRadius = new CornerRadius(12), ClipToBounds = true, Child = new Grid { Children = { BoxType, _hidden } } } };
        Box.Click += (_, _) => RowPressed?.Invoke(_boxId);
        Box.DragRequested += () => StartDrag(Box, _boxId);
        ShowInFolder = new CardButton("Show in folder", DownloadsModule.FinishedSurface, () => RowPressed?.Invoke(_boxId));
        CopyFile = new CardButton("Copy file", null, () => CopyPressed?.Invoke(_boxId));
        OpenFolder = new CardButton("Open folder", DownloadsModule.DownloadingSurface, () => OpenFolderPressed?.Invoke());
        _open.Children.Add(Box);
        _open.Children.Add(_rows);
        _open.Children.Add(new EvenRow(4, ShowInFolder, CopyFile, OpenFolder) { Margin = new Thickness(0, 6, 0, 0) });
        foreach (UIElement part in new UIElement[] { _sweep, Tile, _name, _detail, Type, _open }) Children.Add(part);
    }

    // seen: it's in front of you, so what changes may move.
    public void Apply(DownloadsCardState state, bool seen)
    {
        var s = state.Snapshot;
        if (s.Rows.Count == 0) return;
        bool done = s.Form == DownloadForm.Finished, one = s.Rows.Count == 1;
        var newest = s.Rows[0];
        var (stem, type) = FilesLook.Split(newest.DisplayName);
        var colour = FilesLook.Surface(s.Form);
        double weight = FilesLook.Weight(s);
        var landed = done ? state.Landed : null;
        bool lands = landed != null && landed != _landed && landed.Age < 100 && seen;
        _landed = landed;

        _sweep.Set(landed, colour);
        if (state.Privacy) Tile.Set(MaterialSymbols.VisibilityOffRounded, colour);
        else Tile.Set(FilesLook.Icon(s.Form), FilesLook.IconWeight(s), colour, landed, seen);

        Type.Set(state.Privacy ? "" : one ? type : s.Rows.Count.ToString(), weight, landed, seen);
        Type.Visibility = state.Expanded ? Visibility.Collapsed : Visibility.Visible;
        double room = state.Expanded ? OpenTextWidth : state.Privacy ? HiddenTextWidth
            : PodVisualSpec.CardWidthLarge - TextLeft - TypeRight - 5 - Type.WidestWidth;
        _name.MaxWidth = _detail.MaxWidth = room;
        string name = state.Privacy ? done ? "Download finished" : "Downloading" : one ? stem : $"{s.Rows.Count} {(done ? "files" : "downloads")}";
        bool again = lands && name == _name.Text;
        _name.Set(name, 600, seen);
        if (again) _name.Replay();
        _detail.Set(TempFileRules.FormatBytes(s.Bytes), Pace(s, one ? newest.Duration : null));
        if (lands) PodCardHost.Squash(this, KnockAt);

        ShowOpen(state, one, done, type, weight, colour, landed, seen);
        CopyFile.Say(state.Copied ? "Copied" : null, seen);
    }

    private static string Pace(DownloadSnapshot s, TimeSpan? took) => s.Form switch
    {
        DownloadForm.Finished => took is { } time ? TempFileRules.FormatDuration(time) : "",
        DownloadForm.Paused => "Paused",
        _ => s.Speed > 0 ? TempFileRules.FormatBytes(s.Speed, speed: true) : "Starting"
    };

    private void ShowOpen(DownloadsCardState state, bool one, bool done, string type, double weight, Color colour, FileMoment? landed, bool seen)
    {
        _open.Visibility = state.Expanded ? Visibility.Visible : Visibility.Collapsed;
        _boxId = state.Snapshot.Rows[0].Id;
        Box.Visibility = one ? Visibility.Visible : Visibility.Collapsed;
        _rows.Visibility = one ? Visibility.Collapsed : Visibility.Visible;
        BoxType.Set(state.Privacy ? "" : type, weight, landed, seen);
        _hidden.Visibility = state.Privacy ? Visibility.Visible : Visibility.Collapsed;
        Box.Tilts = done;
        AutomationProperties.SetName(Box, done ? $"{_name.Text}; show in folder, drag to share" : $"{_name.Text}; open folder");
        ShowInFolder.Visibility = done ? Visibility.Visible : Visibility.Collapsed;
        CopyFile.Visibility = done && one ? Visibility.Visible : Visibility.Collapsed;
        OpenFolder.Visibility = done ? Visibility.Collapsed : Visibility.Visible;
        if (one || !state.Expanded) return;

        var shown = state.Snapshot.Rows.Take(MostRows).ToArray();
        string key = $"{state.Privacy}|{colour}|" + string.Join('|', shown.Select(r => r.Id + r.DisplayName));
        if (key != _rowsKey)
        {
            _rowsKey = key;
            _rows.Children.Clear();
            foreach (var file in shown)
            {
                var row = new FileRow(state.Privacy ? null : FilesLook.Split(file.DisplayName).Type, colour) { Margin = new Thickness(0, _rows.Children.Count == 0 ? 0 : 6, 0, 0) };
                row.Click += (_, _) => RowPressed?.Invoke(file.Id);
                row.DragRequested += () => StartDrag(row, file.Id);
                _rows.Children.Add(row);
            }
        }
        foreach (var (row, file) in Rows.Zip(shown))
        {
            row.Tilts = file.State == DownloadState.Completed;
            row.Set(state.Privacy ? "File" : FilesLook.Split(file.DisplayName).Name, file.State switch
            {
                DownloadState.Completed => TempFileRules.FormatBytes(file.Bytes),
                DownloadState.Paused => "Paused",
                _ => file.Speed > 0 ? TempFileRules.FormatBytes(file.Speed, speed: true) : "Starting"
            }, FilesLook.RowWeight(file), move: false);
        }
    }

    private void StartDrag(DragButton from, string id)
    {
        if (DragData?.Invoke(id) is not { } data) return;
        DragStarted?.Invoke();
        try { from.Drag(data); }
        finally { DragEnded?.Invoke(FilesCardView.IsPointerOver(this)); }
    }
}
