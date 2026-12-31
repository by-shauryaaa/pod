using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AgyPet.Modules.Files;
using AgyPet.Modules.Screenshots;

namespace AgyPet.Controls;

// What the last action did, shown for a moment on the button that was pressed.
public enum ScreenshotCopied { None, Folder, Text, NoText, TextUnavailable }

// Everything the Screenshots side of the Files card displays. Arrived: the last screenshot.
public sealed record ScreenshotCardState(ScreenshotSnapshot Snapshot, IReadOnlyDictionary<string, BitmapSource> Thumbnails,
    bool Expanded, bool Privacy, ScreenshotCopied Copied, Color Surface, FileMoment? Arrived = null);

// One screenshot tile: a rounded image (top-aligned fill), optional fade, privacy placeholder and +N badge.
public sealed class ScreenshotTile : DragButton
{
    private readonly Border _image = new(), _fade = new(), _badge = new() { Background = new SolidColorBrush(Color.FromArgb(128, 0, 0, 0)) };
    private readonly System.Windows.Shapes.Path _privacy = new()
    {
        Data = MaterialSymbols.VisibilityOff, Width = 16, Height = 16,
        Stretch = Stretch.Uniform, Fill = new SolidColorBrush(Color.FromArgb(140, 0, 0, 0)), HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _badgeText = new()
    {
        Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };
    // How far down the closed card's picture has faded into the card.
    private const double FadeHeight = 22;
    public string Id { get; set; } = "";

    public ScreenshotTile()
    {
        (_badgeText.FontSize, _badgeText.FontWeight) = (12, FontWeights.SemiBold);
        _badgeText.SetResourceReference(TextBlock.FontFamilyProperty, "Allo");
        _badge.Child = _badgeText;
        var grid = new Grid();
        grid.Children.Add(_image); grid.Children.Add(_fade); grid.Children.Add(_privacy); grid.Children.Add(_badge);
        Content = grid;
    }

    public void Apply(BitmapSource? image, double radius, bool privacy, Color surface, int more, bool fade)
    {
        var corners = new CornerRadius(radius);
        _image.CornerRadius = _fade.CornerRadius = _badge.CornerRadius = corners;
        _image.Background = privacy || image == null
            ? new SolidColorBrush(Shade(surface, privacy ? .82 : .9))
            : new ImageBrush(image) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
        _privacy.Visibility = privacy ? Visibility.Visible : Visibility.Collapsed;
        _fade.Visibility = fade ? Visibility.Visible : Visibility.Collapsed;
        if (fade)
        {
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, surface.R, surface.G, surface.B), 0));
            brush.GradientStops.Add(new GradientStop(surface, FadeHeight / Math.Max(FadeHeight, Height)));
            brush.Freeze(); _fade.Background = brush;
        }
        _badge.Visibility = more > 0 ? Visibility.Visible : Visibility.Collapsed;
        _badgeText.Text = "+" + more;
    }

    public static Color Shade(Color color, double factor) =>
        Color.FromRgb((byte)(color.R * factor), (byte)(color.G * factor), (byte)(color.B * factor));
}

// Screenshots (docs/files-redesign-plan.md): closed, the picture peeks out along the whole card; open, what it is, the picture, then its buttons.
public sealed class ScreenshotsCardView : Grid
{
    public const double PictureWidth = 184, PictureHeight = 103, PeekTop = 19, TileGap = 3;
    private const double TossAt = 130, TossEach = 80;

    private readonly Grid _closed = new() { Height = PodVisualSpec.CardHeightCollapsed, ClipToBounds = true };
    private readonly Grid _open = new();
    private readonly TextBlock _now = PodHome.Text("Just now", 10, FontWeights.SemiBold, "Allo"), _info = PodHome.Text("", 10, FontWeights.Medium, "Allo");
    private readonly ScreenshotTile _peek = new() { Width = PictureWidth, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, PeekTop, 0, 0) };
    private readonly FileTile _tile = new();
    private readonly MovingText _title = new(12, 16) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, MaxWidth = DownloadsCardView.OpenTextWidth, Margin = new Thickness(DownloadsCardView.TextLeft, 5, 0, 0) };
    private readonly FileDetail _detail = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(DownloadsCardView.TextLeft, 22, 0, 0) };
    private readonly Grid _pictures = new() { Height = PictureHeight };
    private readonly ScreenshotTile[] _tiles = { new() { Tilts = true }, new() { Tilts = true }, new() { Tilts = true } };
    private readonly CardButton _showBeside, _showFirst;
    private FileMoment? _arrived;

    public CardButton CopyText { get; }
    public CardButton CopyPath { get; }
    // Black when it's the main one, and an outline under Copy text.
    public CardButton ShowInFolder => _showFirst.Visibility == Visibility.Visible ? _showFirst : _showBeside;
    public ScreenshotTile Peek => _peek;
    public IReadOnlyList<ScreenshotTile> Tiles => _tiles;
    public string InfoText => _info.Text;
    public string Title => _title.Text;
    public string Detail => _detail.Text;
    public bool CopyTextVisible => CopyText.Visibility == Visibility.Visible;

    public Func<string, IDataObject?>? DragData { get; set; }
    public event Action? CopyFolderPressed, CopyTextPressed, GoToFolderPressed, DragStarted;
    public event Action<string>? OpenImagePressed;
    public event Action<bool>? DragEnded;

    public ScreenshotsCardView()
    {
        foreach (var text in new[] { _now, _info })
        {
            (text.LineHeight, text.VerticalAlignment, text.Margin) = (13, VerticalAlignment.Top, new Thickness(8, 4, 8, 0));
            _closed.Children.Add(text);
        }
        _info.HorizontalAlignment = HorizontalAlignment.Right;
        _closed.Children.Add(_peek);

        foreach (double height in new[] { 1.0, TileGap, 1.0 }) _pictures.RowDefinitions.Add(new RowDefinition { Height = new GridLength(height, height == 1 ? GridUnitType.Star : GridUnitType.Pixel) });
        foreach (double width in new[] { 1.0, TileGap, 1.0 }) _pictures.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, width == 1 ? GridUnitType.Star : GridUnitType.Pixel) });
        foreach (var tile in _tiles) _pictures.Children.Add(tile);
        foreach (var tile in _tiles.Append(_peek))
        {
            tile.Click += (_, _) => OpenImagePressed?.Invoke(tile.Id);
            tile.DragRequested += () => StartDrag(tile);
        }

        var colour = ScreenshotsModule.Surface;
        CopyText = new CardButton("Copy text", colour, () => CopyTextPressed?.Invoke(), MaterialSymbols.DocumentScanner) { Margin = new Thickness(0, 0, 0, 4) };
        _showBeside = new CardButton("Show in folder", null, () => GoToFolderPressed?.Invoke());
        _showFirst = new CardButton("Show in folder", colour, () => GoToFolderPressed?.Invoke());
        CopyPath = new CardButton("Copy path", null, () => CopyFolderPressed?.Invoke()) { ToolTip = "Copy the folder's path" };
        _open.Children.Add(_tile);
        _open.Children.Add(_title);
        _open.Children.Add(_detail);
        _open.Children.Add(new StackPanel { Margin = new Thickness(8, 41, 8, 8), Children = { _pictures,
            new StackPanel { Margin = new Thickness(0, 6, 0, 0), Children = { CopyText, new EvenRow(4, _showBeside, _showFirst, CopyPath) } } } });
        Children.Add(_closed);
        Children.Add(_open);
    }

    // seen: it's in front of you, so what changes may move.
    public void Apply(ScreenshotCardState state, bool seen)
    {
        var s = state.Snapshot;
        if (s.Items.Count == 0) return;
        var newest = s.Items[0];
        bool one = s.Form == ScreenshotForm.One;
        string size = $"{newest.Width} × {newest.Height}";
        _closed.Visibility = state.Expanded ? Visibility.Collapsed : Visibility.Visible;
        _open.Visibility = state.Expanded ? Visibility.Visible : Visibility.Collapsed;

        _info.Text = !one ? $"{s.Count} images" : state.Privacy ? "" : size;
        _peek.Height = !state.Privacy && newest.Width > 0 ? Math.Max(21, PictureWidth * newest.Height / newest.Width) : PictureHeight;
        _peek.Id = newest.Id;
        _peek.Apply(state.Thumbnails.GetValueOrDefault(newest.Id), 12, state.Privacy, state.Surface, 0, fade: true);

        if (state.Privacy) _tile.Set(MaterialSymbols.VisibilityOffRounded, state.Surface);
        else _tile.Set(MaterialSymbols.ScreenshotFrame2, state.Surface);
        _title.Set(one || state.Privacy ? "Screenshot" : $"{s.Count} screenshots", 600, seen);
        _detail.Set("", state.Privacy ? one ? "Hidden" : $"{s.Count} pictures" : one ? size : "Just now");
        LayoutTiles(s.Items, s.Count, state);

        CopyText.Visibility = _showBeside.Visibility = one ? Visibility.Visible : Visibility.Collapsed;
        _showFirst.Visibility = one ? Visibility.Collapsed : Visibility.Visible;
        CopyText.Say(state.Copied switch
        {
            ScreenshotCopied.Text => "Copied",
            ScreenshotCopied.NoText => "No text found",
            ScreenshotCopied.TextUnavailable => "Text recognition isn't available",
            _ => null
        }, seen);
        CopyPath.Say(state.Copied == ScreenshotCopied.Folder ? "Copied" : null, seen);
        Arrive(state.Arrived, state.Expanded);
    }

    private void Arrive(FileMoment? arrived, bool open)
    {
        if (arrived == _arrived) return;
        _arrived = arrived;
        if (arrived == null) return;
        if (arrived.Age < 100) PodCardHost.Flash(this);
        if (!open) { _peek.Toss(arrived, 24, 0, TossAt); return; }
        for (int i = 0; i < _tiles.Length; i++) _tiles[i].Toss(arrived, -26, 4, TossAt + i * TossEach);
    }

    private void LayoutTiles(IReadOnlyList<ScreenshotItem> items, int count, ScreenshotCardState state)
    {
        for (int i = 0; i < _tiles.Length; i++)
        {
            var tile = _tiles[i];
            if (i >= items.Count) { tile.Visibility = Visibility.Collapsed; continue; }
            var item = items[i];
            tile.Visibility = Visibility.Visible; tile.Id = item.Id;
            int column = i == 0 ? 0 : 2, row = items.Count >= 3 && i == 2 ? 2 : 0;
            int columnSpan = items.Count == 1 ? 3 : 1, rowSpan = items.Count >= 3 && i > 0 ? 1 : 3;
            Grid.SetColumn(tile, column); Grid.SetColumnSpan(tile, columnSpan);
            Grid.SetRow(tile, row); Grid.SetRowSpan(tile, rowSpan);
            int more = i == ScreenshotTracker.ShownItems - 1 ? count - ScreenshotTracker.ShownItems : 0;
            tile.Apply(state.Thumbnails.GetValueOrDefault(item.Id), items.Count == 1 ? 12 : 8, state.Privacy, state.Surface, more, fade: false);
            string name = state.Privacy ? $"Screenshot {i + 1}" : item.DisplayName;
            AutomationProperties.SetName(tile, name + ", open image; drag to share");
        }
    }

    private void StartDrag(ScreenshotTile tile)
    {
        if (DragData?.Invoke(tile.Id) is not { } data) return;
        DragStarted?.Invoke();
        try { tile.Drag(data); }
        finally { DragEnded?.Invoke(FilesCardView.IsPointerOver(this)); }
    }
}
