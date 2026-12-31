using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using AgyPet.Modules.Downloads;
using AgyPet.Modules.Files;
using AgyPet.Modules.Screenshots;

namespace AgyPet.Controls;

// The Files card: Downloads or Screenshots, whichever is in front.
public sealed class FilesCardView : Grid
{
    public DownloadsCardView Downloads { get; }
    public ScreenshotsCardView Screenshots { get; }
    public FilesSide Side { get; private set; }

    public FilesCardView(DownloadsCardView downloads, ScreenshotsCardView screenshots)
    {
        (Downloads, Screenshots) = (downloads, screenshots);
        Children.Add(downloads);
        Children.Add(screenshots);
    }

    // The host fades between two copies of this, so only the one that can be seen moves its words.
    public bool Seen => IsVisible && Opacity > 0;

    public void Show(FilesSide side)
    {
        Side = side;
        Downloads.Visibility = side == FilesSide.Downloads ? Visibility.Visible : Visibility.Collapsed;
        Screenshots.Visibility = side == FilesSide.Screenshots ? Visibility.Visible : Visibility.Collapsed;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info) { base.OnRenderSizeChanged(info); Clip = Rounded(info.NewSize); }

    internal static Geometry Rounded(Size size) => new RectangleGeometry(new Rect(size), PodVisualSpec.CardCornerRadius, PodVisualSpec.CardCornerRadius);

    internal static bool IsPointerOver(FrameworkElement card)
    {
        var point = Mouse.GetPosition(card);
        return point.X >= 0 && point.Y >= 0 && point.X < card.ActualWidth && point.Y < card.ActualHeight;
    }
}

// The side that isn't in front, as a circle beside the card. Clicking it swaps the two.
public sealed class FilesCircleView : Grid
{
    private const double PopMs = 280;
    private FileMoment? _appeared;

    public FileTile Tile { get; } = new();

    public FilesCircleView()
    {
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        Children.Add(Tile);
    }

    public void Apply(FilesSide side, DownloadSnapshot downloads, bool privacy, FileMoment? appeared)
    {
        if (privacy) Tile.Set(MaterialSymbols.VisibilityOffRounded, Colour(side, downloads));
        else if (side == FilesSide.Screenshots) Tile.Set(MaterialSymbols.ScreenshotFrame2, Colour(side, downloads));
        else Tile.Set(FilesLook.Icon(downloads.Form), FilesLook.IconWeight(downloads), Colour(side, downloads), null, move: true);
        AutomationProperties.SetName(this, $"Show {side}");
        ToolTip = $"Show {side}";
        if (appeared == _appeared) return;
        _appeared = appeared;
        if (appeared == null || appeared.Age > 100 || !PodMotion.Decorative) return;
        var pop = new ScaleTransform();
        (Tile.RenderTransformOrigin, Tile.RenderTransform) = (new Point(.5, .5), pop);
        var grow = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(PopMs)) { EasingFunction = new BezierEase(Bezier.Spring) };
        pop.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        pop.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }

    public static Color Colour(FilesSide side, DownloadSnapshot downloads) => side == FilesSide.Screenshots ? ScreenshotsModule.Surface : FilesLook.Surface(downloads.Form);
}

// Files in the All modules drawer: a line about the newest one, and once open a switch between Downloads and Screenshots with the three newest of each.
public sealed class FilesDrawerView : Grid
{
    public const double SweepMs = 380;
    private const double PictureHeight = 56, PictureGap = 3;
    private readonly FilesModule _files;
    private readonly CardSweep _sweep = new(SweepMs);
    private readonly StackPanel _line = new() { Orientation = Orientation.Horizontal, Height = PodVisualSpec.CardHeightCollapsed };
    private readonly MovingText _title = new(15.5, 20, spare: 8) { MaxWidth = PodHome.Width - 46, Margin = new Thickness(38, 0, 0, 1) };
    private readonly TextBlock _age = PodHome.Text("", 15.5, FontWeights.Medium, "Allo");
    private readonly StackPanel _open = new() { Margin = new Thickness(8) };
    private readonly TextBlock _only = PodHome.Text("", 12, FontWeights.SemiBold, "Allo");
    private readonly StackPanel _list = new() { Margin = new Thickness(0, 6, 0, 6) };
    private readonly EvenRow _downloadButtons, _screenshotButtons;
    private readonly Dictionary<string, BitmapSource> _pictures = new(StringComparer.OrdinalIgnoreCase);
    private string _key = "";

    public PillRow Switch { get; } = new("Files");
    public CardSweep Sweep => _sweep;
    public string Title => _title.Text;
    public string Age => _age.Text;
    public IReadOnlyList<FileRow> Rows => _list.Children.OfType<FileRow>().ToList();
    public IReadOnlyList<ScreenshotTile> Pictures => _list.Children.OfType<Panel>().SelectMany(p => p.Children.OfType<ScreenshotTile>()).ToList();
    public string Note => _list.Children.OfType<TextBlock>().FirstOrDefault()?.Text ?? "";
    public IEnumerable<CardButton> Buttons => new[] { _downloadButtons, _screenshotButtons }.Where(r => r.Visibility == Visibility.Visible).SelectMany(r => r.Children.OfType<CardButton>());

    public FilesDrawerView(FilesModule files)
    {
        _files = files;
        Background = Brushes.Transparent;
        _age.Margin = new Thickness(6, 0, 8, 1);
        _line.Children.Add(_title);
        _line.Children.Add(_age);
        _only.LineHeight = PodPill.Height;
        _only.HorizontalAlignment = HorizontalAlignment.Center;
        _downloadButtons = new EvenRow(4, new CardButton("Open folder", DownloadsModule.FinishedSurface, files.Downloads.OpenFolder));
        _screenshotButtons = new EvenRow(4, new CardButton("Capture", ScreenshotsModule.Surface, files.Screenshots.TakeScreenshot, MaterialSymbols.ScreenshotFrame2),
            new CardButton("Open folder", null, files.Screenshots.OpenFolder));
        Switch.Picked += key => files.ShowInDrawer(Enum.Parse<FilesSide>(key));
        foreach (UIElement part in new UIElement[] { Switch, _only, _list, _downloadButtons, _screenshotButtons }) _open.Children.Add(part);
        foreach (UIElement part in new UIElement[] { _sweep, _line, _open }) Children.Add(part);
        // Nothing here belongs to the card on the pod, which a click on the background would press.
        MouseLeftButtonDown += (_, e) => e.Handled = true;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info) { base.OnRenderSizeChanged(info); Clip = FilesCardView.Rounded(info.NewSize); }

    public void Apply(bool expanded)
    {
        _line.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        _open.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        var side = _files.DrawerSide;
        var recent = _files.Recent();
        if (!expanded)
        {
            _title.Set(recent.Title, move: _title.Text.Length > 0);
            _age.Text = recent.Detail;
            return;
        }

        var colour = FilesModule.DrawerColour(side);
        _sweep.Set(_files.DrawerSweep, colour);
        bool both = _files.HasBoth;
        if (both) Switch.Apply(Enum.GetValues<FilesSide>().Select(s => new PillChoice(s.ToString(), s.ToString())).ToList(), (int)side, colour, move: IsVisible);
        else { Switch.Visibility = Visibility.Collapsed; _only.Text = side.ToString(); }
        _only.Visibility = both ? Visibility.Collapsed : Visibility.Visible;
        _downloadButtons.Visibility = side == FilesSide.Downloads ? Visibility.Visible : Visibility.Collapsed;
        _screenshotButtons.Visibility = side == FilesSide.Screenshots ? Visibility.Visible : Visibility.Collapsed;

        // A press or a drag survives updates that don't change what's listed.
        if (recent.Key != _key)
        {
            _key = recent.Key;
            _list.Children.Clear();
            if (recent.Files.Count == 0) _list.Children.Add(PodHome.Note(side == FilesSide.Downloads
                ? "Your next download lands here, ready to drag anywhere." : "Your next screenshot shows up here, ready to drag into a chat.", "Allo"));
            else if (side == FilesSide.Downloads) foreach (var file in recent.Files) AddRow(file, colour);
            else AddPictures(recent);
        }
        if (side == FilesSide.Downloads)
            foreach (var (row, file) in Rows.Zip(recent.Files)) { row.Tilts = file.Path != null; row.Set(file.Name, file.Value, file.Weight, move: false); }
    }

    private void AddRow(RecentFile file, Color colour)
    {
        var row = new FileRow(file.Type, colour) { Margin = new Thickness(0, _list.Children.Count == 0 ? 0 : 4, 0, 0) };
        row.Click += (_, _) => { if (file.Path is { } path) _files.Downloads.Services.Reveal(path); else _files.Downloads.OpenFolder(); };
        row.DragRequested += () => { if (file.Path is { } path) row.Drag(ScreenshotClipboard.Files([path])); };
        _list.Children.Add(row);
    }

    private void AddPictures(RecentFiles recent)
    {
        var grid = new Grid { Height = PictureHeight };
        for (int i = 0; i < 5; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = i % 2 == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(PictureGap) });
        foreach (string path in recent.Files.Select(f => f.Path!))
        {
            var tile = new ScreenshotTile { Tilts = true };
            Show(tile, _pictures.GetValueOrDefault(path), recent.Hidden);
            AutomationProperties.SetName(tile, $"Screenshot {grid.Children.Count + 1}, open image; drag to share");
            if (!recent.Hidden && !_pictures.ContainsKey(path)) _ = Load(tile, path, grid.Children.Count);
            tile.Click += (_, _) => _files.Screenshots.Services.OpenImage(path);
            tile.DragRequested += () => tile.Drag(ScreenshotClipboard.Files([path]));
            Grid.SetColumn(tile, grid.Children.Count * 2);
            grid.Children.Add(tile);
        }
        _list.Children.Add(grid);
    }

    // Off the UI thread, so opening never waits for large pictures.
    private async Task Load(ScreenshotTile tile, string path, int place)
    {
        var shots = _files.Screenshots;
        var picture = shots.IsDemo ? ScreenshotsModule.DemoImage(place) : (await shots.Services.Background(() => shots.Services.Decode(path)))?.Thumbnail;
        if (picture == null) return;
        _pictures[path] = picture;
        Show(tile, picture, hidden: false);
    }

    private static void Show(ScreenshotTile tile, BitmapSource? picture, bool hidden) => tile.Apply(picture, 8, hidden, ScreenshotsModule.Surface, 0, fade: false);
}
