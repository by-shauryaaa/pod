using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AgyPet.Modules.Screenshots;

namespace AgyPet.Controls;

// What the last action did, shown for 1.5 s: a check on the pressed control, or a notice in the file row.
public enum ScreenshotCopied { None, Image, Folder, Text, NoText, TextUnavailable }

public sealed record ScreenshotCardState(ScreenshotSnapshot Snapshot, IReadOnlyDictionary<string, BitmapSource> Thumbnails,
    bool Expanded, bool Privacy, ScreenshotCopied Copied, Color Surface);

// One screenshot tile: a rounded image (top-aligned fill), optional fade, privacy placeholder and +N badge.
// It's a button so a press never drags the pod; dragging past the system threshold raises DragRequested.
public sealed class ScreenshotTile : Button
{
    private readonly Border _image = new(), _fade = new(), _badge = new() { Background = new SolidColorBrush(Color.FromArgb(128, 0, 0, 0)) };
    private readonly System.Windows.Shapes.Path _privacy = new() { Data = MaterialSymbols.VisibilityOff, Width = 16, Height = 16,
        Stretch = Stretch.Uniform, Fill = new SolidColorBrush(Color.FromArgb(140, 0, 0, 0)), HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _badgeText = new() { Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center };
    private Point? _pressedAt;
    public string Id { get; set; } = "";
    public event Action<ScreenshotTile>? DragRequested;

    public ScreenshotTile()
    {
        Padding = new Thickness(0); Cursor = Cursors.Hand; Focusable = false;
        var border = new FrameworkElementFactory(typeof(Border)); border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        Template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        _badgeText.SetResourceReference(StyleProperty, "PodTitleStyle"); _badgeText.ToolTip = null;
        _badgeText.Foreground = Brushes.White;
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
            // The design's fade: clear at the top to the card colour at 50 % by 22.78 % of the image height.
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, surface.R, surface.G, surface.B), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(128, surface.R, surface.G, surface.B), .2278));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(128, surface.R, surface.G, surface.B), 1));
            brush.Freeze(); _fade.Background = brush;
        }
        _badge.Visibility = more > 0 ? Visibility.Visible : Visibility.Collapsed;
        _badgeText.Text = "+" + more;
    }

    public static Color Shade(Color color, double factor) =>
        Color.FromRgb((byte)(color.R * factor), (byte)(color.G * factor), (byte)(color.B * factor));

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    { _pressedAt = e.GetPosition(this); base.OnPreviewMouseLeftButtonDown(e); }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    { _pressedAt = null; base.OnPreviewMouseLeftButtonUp(e); }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (_pressedAt is not { } start || e.LeftButton != MouseButtonState.Pressed) { _pressedAt = null; return; }
        var delta = e.GetPosition(this) - start;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _pressedAt = null;
        // Without the capture the button won't also treat the eventual release as a click.
        ReleaseMouseCapture();
        DragRequested?.Invoke(this);
    }
}

// Screenshots card (L = 200). Centred header and no icon slot by design; values from the Figma export (§4 of the plan).
public sealed class ScreenshotsCardView : Grid
{
    // Name widths: 184 − 12 padding − 4 gap − 12 icon, minus another icon and gap when Copy text shows.
    public const double Width184 = 184, PreviewHeight = 120, TileGap = 3, NameWidth = 156, NameWidthWithText = 140, ButtonHeight = 21;
    private readonly Grid _normal = new() { Height = PodVisualSpec.CardHeightCollapsed, ClipToBounds = true };
    private readonly StackPanel _expanded = new() { Margin = new Thickness(8, 4, 8, 8) };
    private readonly TextBlock _normalNow = HeaderText(true), _normalInfo = HeaderText(false), _now = HeaderText(true), _info = HeaderText(false);
    private readonly ScreenshotTile _normalPreview = new() { IsHitTestVisible = false, Width = Width184, VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, 19, 0, 0) };
    private readonly Grid _mosaic = new() { Height = PreviewHeight, Margin = new Thickness(0, 2, 0, 0) };
    private readonly ScreenshotTile[] _tiles = { new(), new(), new() };
    private readonly Border _files = new() { Background = new SolidColorBrush(Color.FromArgb(51, 0, 0, 0)), CornerRadius = new CornerRadius(8),
        Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 4, 0, 0) };
    private readonly StackPanel _fileRows = new();
    private readonly TextBlock[] _names = { NameText(), NameText(), NameText() };
    private readonly Button _copyFolder = new() { Width = 12, Height = 12, Padding = new Thickness(0), Cursor = Cursors.Hand,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
    private readonly System.Windows.Shapes.Path _copyFolderGlyph = new() { Stretch = Stretch.Uniform, Fill = Brushes.Black },
        _copyTextGlyph = new() { Stretch = Stretch.Uniform, Fill = Brushes.Black };
    private readonly Button _copyText = new() { Width = 12, Height = 12, Padding = new Thickness(0), Cursor = Cursors.Hand,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
    private readonly Button _goToFolder = new() { Height = ButtonHeight }, _copy = new() { Height = ButtonHeight };
    // Explicit labels, as the other pod buttons do: the app's global TextBlock style would otherwise paint them black.
    private readonly TextBlock _goToFolderLabel = ButtonLabel("Go to folder", Brushes.Black), _copyLabel = ButtonLabel("Copy", Brushes.White);
    private readonly Dictionary<(string Text, double Width, double Dpi), string> _trimCache = new();
    public Func<string, IDataObject?>? DragData { get; set; }
    public event Action? CopyPressed, CopyFolderPressed, CopyTextPressed, GoToFolderPressed, DragStarted;
    public event Action<string>? TilePressed;
    // True when the drag ended with the pointer back over the card.
    public event Action<bool>? DragEnded;
    public string NowText => _now.Text;
    public string InfoText => _info.Text;
    public string CopyLabel => _copyLabel.Text;
    public IReadOnlyList<string> Names => _names.Where(n => n.Visibility == Visibility.Visible).Select(n => n.Text).ToArray();
    public ScreenshotTile NormalPreview => _normalPreview;
    public IReadOnlyList<ScreenshotTile> Tiles => _tiles;
    public Geometry CopyFolderGlyph => _copyFolderGlyph.Data;
    public Geometry CopyTextGlyph => _copyTextGlyph.Data;
    public bool CopyTextVisible => _copyText.Visibility == Visibility.Visible;

    public ScreenshotsCardView()
    {
        var normalHeader = Header(_normalNow, _normalInfo); normalHeader.Margin = new Thickness(8, 4, 8, 0);
        _normal.Children.Add(normalHeader); _normal.Children.Add(_normalPreview);
        _expanded.Children.Add(Header(_now, _info));
        _mosaic.ColumnDefinitions.Add(new ColumnDefinition());
        _mosaic.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TileGap) });
        _mosaic.ColumnDefinitions.Add(new ColumnDefinition());
        _mosaic.RowDefinitions.Add(new RowDefinition());
        _mosaic.RowDefinitions.Add(new RowDefinition { Height = new GridLength(TileGap) });
        _mosaic.RowDefinitions.Add(new RowDefinition());
        foreach (var tile in _tiles)
        {
            tile.Click += (_, _) => TilePressed?.Invoke(tile.Id);
            tile.DragRequested += StartDrag;
            _mosaic.Children.Add(tile);
        }
        _expanded.Children.Add(_mosaic);
        for (int i = 0; i < _names.Length; i++)
        {
            var row = new DockPanel { Height = 12, Margin = new Thickness(0, i == 0 ? 0 : 2, 0, 0), LastChildFill = true };
            if (i == 0)
            {
                _copyFolder.Template = TransparentTemplate();
                _copyFolder.Content = _copyFolderGlyph;
                _copyFolder.ToolTip = "Copy folder path";
                AutomationProperties.SetName(_copyFolder, "Copy folder path");
                _copyFolder.Click += (_, _) => CopyFolderPressed?.Invoke();
                DockPanel.SetDock(_copyFolder, Dock.Right); row.Children.Add(_copyFolder);
                _copyText.Template = TransparentTemplate();
                _copyText.Content = _copyTextGlyph;
                _copyText.ToolTip = "Copy text";
                AutomationProperties.SetName(_copyText, "Copy text from screenshot");
                _copyText.Click += (_, _) => CopyTextPressed?.Invoke();
                DockPanel.SetDock(_copyText, Dock.Right); row.Children.Add(_copyText);
            }
            row.Children.Add(_names[i]); _fileRows.Children.Add(row);
        }
        _files.Child = _fileRows; _expanded.Children.Add(_files);
        var buttons = new Grid { Height = ButtonHeight, Margin = new Thickness(0, 4, 0, 0) };
        buttons.ColumnDefinitions.Add(new ColumnDefinition());
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PodVisualSpec.ButtonGap) });
        buttons.ColumnDefinitions.Add(new ColumnDefinition());
        _goToFolder.Content = _goToFolderLabel; _copy.Content = _copyLabel;
        _goToFolder.SetResourceReference(StyleProperty, "PodSecondaryButtonStyle");
        _copy.SetResourceReference(StyleProperty, "PodPrimaryButtonStyle");
        _goToFolder.Click += (_, _) => GoToFolderPressed?.Invoke();
        _copy.Click += (_, _) => CopyPressed?.Invoke();
        Grid.SetColumn(_copy, 2); buttons.Children.Add(_goToFolder); buttons.Children.Add(_copy);
        _expanded.Children.Add(buttons);
        Children.Add(_normal); Children.Add(_expanded);
    }

    private static ControlTemplate TransparentTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border)); border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }
    private static TextBlock ButtonLabel(string text, Brush foreground)
    {
        var label = new TextBlock { Text = text, Foreground = foreground, TextTrimming = TextTrimming.None, ToolTip = null };
        label.SetResourceReference(StyleProperty, "PodSubtitleStyle");
        label.Foreground = foreground;
        return label;
    }
    private static TextBlock HeaderText(bool first)
    {
        var text = new TextBlock { Height = 13, TextTrimming = TextTrimming.None };
        text.SetResourceReference(StyleProperty, first ? "PodSubtitleStyle" : "PodBodyTextStyle");
        return text;
    }
    private static TextBlock NameText()
    {
        var text = new TextBlock { FontSize = 8, FontWeight = FontWeights.Medium, LineHeight = 10, Height = 10,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight, Foreground = Brushes.Black, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        return text;
    }
    private static StackPanel Header(TextBlock first, TextBlock second)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal, Height = 13, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top };
        second.Margin = new Thickness(4, 0, 0, 0);
        header.Children.Add(first); header.Children.Add(second);
        return header;
    }

    // The card host clips to its bounds only; the rounded corners are clipped here so the preview can't poke out.
    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        Clip = new RectangleGeometry(new Rect(info.NewSize), PodVisualSpec.CardCornerRadius, PodVisualSpec.CardCornerRadius);
    }

    public void Apply(ScreenshotCardState state)
    {
        _normal.Visibility = state.Expanded ? Visibility.Collapsed : Visibility.Visible;
        _expanded.Visibility = state.Expanded ? Visibility.Visible : Visibility.Collapsed;
        var s = state.Snapshot;
        var items = s.Items;
        var newest = items.FirstOrDefault();
        string info = s.Form == ScreenshotForm.Several ? $"{s.Count} images"
            : newest == null || state.Privacy ? "" : ScreenshotRules.Dimensions(newest.Width, newest.Height);
        _normalNow.Text = _now.Text = "Just now";
        _normalInfo.Text = _info.Text = info;
        _normalInfo.Visibility = _info.Visibility = info.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

        // Normal: the top of the newest screenshot at its own aspect; the card edge cuts it off.
        BitmapSource? newestImage = newest != null && state.Thumbnails.TryGetValue(newest.Id, out var image) ? image : null;
        _normalPreview.Height = newest is { Width: > 0 } && !state.Privacy ? Math.Max(21, Width184 * newest.Height / newest.Width) : PreviewHeight;
        _normalPreview.Apply(newestImage, 12, state.Privacy, state.Surface, 0, fade: true);

        LayoutTiles(items, s.Count, state);
        // Text recognition reads one picture, so it's offered only for a single screenshot.
        bool copyText = s.Form == ScreenshotForm.One;
        _copyText.Visibility = copyText ? Visibility.Visible : Visibility.Collapsed;
        string? notice = state.Copied switch
        {
            ScreenshotCopied.NoText => "No text found",
            ScreenshotCopied.TextUnavailable => "Text recognition isn't available",
            _ => null
        };
        for (int i = 0; i < _names.Length; i++)
        {
            var row = (FrameworkElement)_names[i].Parent;
            row.Visibility = i < items.Count ? Visibility.Visible : Visibility.Collapsed;
            _names[i].Visibility = row.Visibility;
            if (i >= items.Count) continue;
            string name = i == 0 && notice != null ? notice : state.Privacy ? $"Screenshot {i + 1}" : items[i].DisplayName;
            _names[i].Text = Trim(name, i == 0 && copyText ? NameWidthWithText : NameWidth, _names[i]);
            _names[i].ToolTip = state.Privacy || _names[i].Text == name ? null : name;
        }
        _copyFolderGlyph.Data = state.Copied == ScreenshotCopied.Folder ? MaterialSymbols.Check : MaterialSymbols.FolderCopy;
        _copyTextGlyph.Data = state.Copied == ScreenshotCopied.Text ? MaterialSymbols.Check : MaterialSymbols.DocumentScanner;
        string copy = s.Form == ScreenshotForm.Several ? "Copy all" : "Copy";
        _copyLabel.Text = state.Copied == ScreenshotCopied.Image ? "Copied" : copy;
        AutomationProperties.SetName(_copy, s.Form == ScreenshotForm.Several ? $"Copy all {s.Count} screenshots" : "Copy screenshot");
        AutomationProperties.SetName(_goToFolder, "Show in folder");
    }

    private void LayoutTiles(IReadOnlyList<ScreenshotItem> items, int count, ScreenshotCardState state)
    {
        for (int i = 0; i < _tiles.Length; i++)
        {
            var tile = _tiles[i];
            if (i >= items.Count) { tile.Visibility = Visibility.Collapsed; continue; }
            var item = items[i];
            tile.Visibility = Visibility.Visible; tile.Id = item.Id;
            // One fills the area; two sit side by side; three put the newest on the left and two stacked on the right.
            int column = i == 0 ? 0 : 2, row = items.Count >= 3 && i == 2 ? 2 : 0;
            int columnSpan = items.Count == 1 ? 3 : 1, rowSpan = items.Count >= 3 && i > 0 ? 1 : 3;
            Grid.SetColumn(tile, column); Grid.SetColumnSpan(tile, columnSpan);
            Grid.SetRow(tile, row); Grid.SetRowSpan(tile, rowSpan);
            int more = i == ScreenshotTracker.ShownItems - 1 ? count - ScreenshotTracker.ShownItems : 0;
            tile.Apply(state.Thumbnails.TryGetValue(item.Id, out var image) ? image : null, items.Count == 1 ? 12 : 8,
                state.Privacy, state.Surface, more, fade: false);
            string name = state.Privacy ? $"Screenshot {i + 1}" : item.DisplayName;
            AutomationProperties.SetName(tile, name + ", show in folder; drag to share");
            tile.ToolTip = null;
        }
    }

    private void StartDrag(ScreenshotTile tile)
    {
        if (DragData?.Invoke(tile.Id) is not { } data) return;
        DragStarted?.Invoke();
        try { DragDrop.DoDragDrop(tile, data, DragDropEffects.Copy); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException) { }
        finally { DragEnded?.Invoke(IsMouseOverCard()); }
    }

    private bool IsMouseOverCard()
    {
        var point = Mouse.GetPosition(this);
        return point.X >= 0 && point.Y >= 0 && point.X < ActualWidth && point.Y < ActualHeight;
    }

    // End ellipsis that keeps the extension visible: "Screenshot 2026-10-21 14….png".
    public string Trim(string text, double width, TextBlock style)
    {
        var key = (text, width, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (_trimCache.TryGetValue(key, out string? cached)) return cached;
        string result = text;
        if (Measure(text, style) > width)
        {
            string extension = System.IO.Path.GetExtension(text), stem = text[..(text.Length - extension.Length)];
            int n = stem.Length;
            do { n--; result = stem[..Math.Max(0, n)] + "…" + extension; } while (n > 0 && Measure(result, style) > width);
        }
        if (_trimCache.Count >= 256) _trimCache.Clear();
        _trimCache[key] = result; return result;
    }
    private double Measure(string text, TextBlock like) => new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(like.FontFamily, like.FontStyle, like.FontWeight, like.FontStretch), like.FontSize, Brushes.Black,
        null, TextFormattingMode.Display, VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;
}
