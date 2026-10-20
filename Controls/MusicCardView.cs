using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AgyPet.Modules.Music;
using AgyPet.Native;

namespace AgyPet.Controls;

// The Music card (plan §4).
// Normal L: the album art ring at (4, 4) and a 150-wide text column from x = 42 with the title, then the
// artist and album (the album trims first).
// Next – Normal L (the song-change split): the left segment narrows to 157 with a rounded right end, a 3 DIP
// shell-black gap, and a 40 DIP circle in the new song's colour holding its art; the text column narrows to 107.
// The swap back slides the new art from that circle into the left ring.
// Expanded L: play/pause, the previous / art / next pill and the app's volume ring; the seek bar; then the
// title, artist and album rows, and a source row when several apps are playing.
public sealed class MusicCardView : Grid
{
    public const double TextLeft = 42, TextWidth = 150, CreditGap = 8;
    public const double SplitWidth = 157, NextCircleLeft = 160, NextCircleSize = 40, NextArtSize = 32, SplitTextWidth = 107;
    // Longer than the host's 300 ms cross-fade, which only shows the incoming layer from 75 ms: an ease-in-out
    // over 450 ms does most of its travel while that layer is visible.
    public const double SlideDurationMs = 450;
    // From the next circle's centre to the art ring's centre, and the art's size there relative to the ring's.
    public const double SlideDistance = NextCircleLeft + NextCircleSize / 2 - (4 + ArtRing.DefaultSize / 2);
    public const double SlideScale = NextArtSize / ArtRing.ArtDiameter;
    // Shell black inside the card's rounded outline but outside the left segment and the circle. The host clips
    // content to the card's rectangle only, so the mask must stay within the rounded corners itself.
    private static readonly Geometry SplitMask = Frozen(new CombinedGeometry(GeometryCombineMode.Exclude,
        new CombinedGeometry(GeometryCombineMode.Exclude,
            new RectangleGeometry(new Rect(0, 0, PodVisualSpec.CardWidthLarge, 40), PodVisualSpec.CardCornerRadius, PodVisualSpec.CardCornerRadius),
            new RectangleGeometry(new Rect(0, 0, SplitWidth, 40), PodVisualSpec.CardCornerRadius, PodVisualSpec.CardCornerRadius)),
        new EllipseGeometry(new Rect(NextCircleLeft, 0, NextCircleSize, NextCircleSize))));
    public const double ControlSize = 36, PillWidth = 104, ControlGap = 4, RowHeight = 16, SourceRowHeight = 24;
    // How far the seek thumb travels: the body width (200 − 2 × 8) less the thumb.
    public const double SeekTravel = PodVisualSpec.CardWidthLarge - 16 - MusicSeekBar.ThumbWidth;
    private static readonly Brush Outline = Brushes.Black;

    private readonly Grid _normal = new();
    private readonly StackPanel _expanded = new();
    private readonly ArtRing _ring = new();
    private readonly TextBlock _title = Text("PodTitleStyle", 16), _artist = Text("PodSubtitleStyle", 13), _album = Text("PodBodyTextStyle", 13);
    private readonly ColumnDefinition _artistColumn = new(), _gapColumn = new();
    private readonly StackPanel _text = new() { Margin = new Thickness(TextLeft, 0, 0, 0), Width = TextWidth, HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _split = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly Ellipse _nextCircle = new() { Width = NextCircleSize, Height = NextCircleSize };
    private readonly Ellipse _nextArt = new() { Width = NextArtSize, Height = NextArtSize };
    private readonly Path _nextPlaceholder = Glyph(MaterialSymbols.MusicNote, Brushes.Black, 16);
    private readonly TranslateTransform _slide = new();
    private readonly ScaleTransform _slideScale = new();
    private int _slideToken;

    private readonly Grid _controls = new() { Height = ControlSize, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button _playPause, _previous, _next, _art, _switch;
    private readonly Path _playPauseGlyph = Glyph(MaterialSymbols.Pause, Brushes.White, 16);
    private readonly Image _artImage = new() { Stretch = Stretch.UniformToFill };
    private readonly Path _artPlaceholder = Glyph(MaterialSymbols.MusicNote, Brushes.Black, 16);
    private readonly VolumeRing _volume = new();
    private readonly MusicSeekBar _seek = new() { Margin = PodVisualSpec.SectionTopMargin };
    private readonly TextBlock _expandedTitle = Text("PodTitleStyle", double.NaN);
    private readonly Grid _artistRow, _albumRow, _sourceRow;
    private readonly TextBlock _artistText = Row(), _albumText = Row(), _sourceName = Row(), _sourceCount = Text("PodBodyTextStyle", 13);

    public ArtRing Ring => _ring;
    public MusicSeekBar Seek => _seek;
    public VolumeRing Volume => _volume;
    public string Title => _title.Text;
    public string Artist => _artist.Text;
    public string Album => _album.Visibility == Visibility.Visible ? _album.Text : "";
    public double ArtistWidth => _artistColumn.Width.Value;
    public string Time { get; private set; } = "";
    public bool ShowsSplit => _split.Visibility == Visibility.Visible;
    public double TextColumnWidth => _text.Width;
    public BitmapSource? NextArt { get; private set; }
    public Color NextSurface => (_nextCircle.Fill as SolidColorBrush)?.Color ?? Colors.Transparent;
    public int SlidesStarted { get; private set; }
    public double SlideOffset => _slide.X;
    public bool ShowsSourceRow => _sourceRow.Visibility == Visibility.Visible;
    public bool ShowsVolume => _volume.Visibility == Visibility.Visible;

    public event Action? PlayPausePressed, PreviousPressed, NextPressed, ArtPressed, SwitchSourcePressed;
    public event Action<double>? SeekCommitted;

    public MusicCardView()
    {
        // Normal
        _ring.HorizontalAlignment = HorizontalAlignment.Left;
        _ring.VerticalAlignment = VerticalAlignment.Top;
        _ring.Margin = new Thickness(4, 4, 0, 0);
        _ring.RenderTransformOrigin = new Point(0.5, 0.5);
        _ring.RenderTransform = new TransformGroup { Children = { _slideScale, _slide } };
        var credits = new Grid { Height = 13 };
        credits.ColumnDefinitions.Add(_artistColumn);
        credits.ColumnDefinitions.Add(_gapColumn);
        credits.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(_album, 2);
        credits.Children.Add(_artist); credits.Children.Add(_album);
        _title.Margin = new Thickness(0, 0, 0, 1);
        _text.Children.Add(_title); _text.Children.Add(credits);
        _normal.Children.Add(_text);
        _split.Children.Add(new Path { Data = SplitMask, Fill = Brushes.Black });
        var next = new Grid { Width = NextCircleSize, Height = NextCircleSize, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(NextCircleLeft, 0, 0, 0) };
        next.Children.Add(_nextCircle); next.Children.Add(_nextPlaceholder); next.Children.Add(_nextArt);
        _split.Children.Add(next);
        _normal.Children.Add(_split);
        // Last, so the sliding art passes over the text and the circle.
        _normal.Children.Add(_ring);

        // Expanded: controls row
        _expanded.Margin = new Thickness(8);
        _playPause = PlainButton(new Grid { Children = { new Ellipse { Fill = Brushes.Black }, _playPauseGlyph } }, "Pause");
        _playPause.Width = _playPause.Height = ControlSize;
        _playPause.Click += (_, _) => PlayPausePressed?.Invoke();

        _previous = PlainButton(Glyph(MaterialSymbols.FastRewind, Brushes.Black, 14), "Previous");
        _previous.Click += (_, _) => PreviousPressed?.Invoke();
        _next = PlainButton(Glyph(MaterialSymbols.FastForward, Brushes.Black, 14), "Next");
        _next.Click += (_, _) => NextPressed?.Invoke();
        var artFrame = new Border { BorderBrush = Outline, BorderThickness = new Thickness(1.5, 0, 1.5, 0), ClipToBounds = true,
            Child = new Grid { Children = { _artPlaceholder, _artImage } } };
        _art = PlainButton(artFrame, "Open the app");
        _art.Click += (_, _) => ArtPressed?.Invoke();
        var pillGrid = new Grid();
        pillGrid.ColumnDefinitions.Add(new ColumnDefinition());
        pillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ControlSize + 1) });
        pillGrid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(_art, 1); Grid.SetColumn(_next, 2);
        pillGrid.Children.Add(_previous); pillGrid.Children.Add(_art); pillGrid.Children.Add(_next);
        var pill = new Border { Width = PillWidth, Height = ControlSize, CornerRadius = new CornerRadius(ControlSize / 2),
            BorderBrush = Outline, BorderThickness = new Thickness(1.5), Child = pillGrid };
        pill.Clip = new RectangleGeometry(new Rect(0, 0, PillWidth, ControlSize), ControlSize / 2, ControlSize / 2);

        foreach (var width in new[] { ControlSize, ControlGap, PillWidth, ControlGap, ControlSize })
            _controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
        Grid.SetColumn(pill, 2); Grid.SetColumn(_volume, 4);
        _controls.Children.Add(_playPause); _controls.Children.Add(pill); _controls.Children.Add(_volume);
        _expanded.Children.Add(_controls);

        // Seek bar and rows
        _seek.SeekCommitted += fraction => SeekCommitted?.Invoke(fraction);
        _expanded.Children.Add(_seek);
        _expandedTitle.TextWrapping = TextWrapping.Wrap;
        _expandedTitle.MaxHeight = 2 * RowHeight;
        _expandedTitle.Margin = PodVisualSpec.SectionTopMargin;
        _expanded.Children.Add(_expandedTitle);
        _artistRow = IconRow(MaterialSymbols.Artist, _artistText);
        _albumRow = IconRow(MaterialSymbols.Album, _albumText);
        _expanded.Children.Add(_artistRow); _expanded.Children.Add(_albumRow);

        _switch = PlainButton(new Grid { Children = { new Ellipse { Fill = new SolidColorBrush(Color.FromArgb(38, 0, 0, 0)) },
            Glyph(MaterialSymbols.SwapHoriz, Brushes.Black, 14) } }, "Switch app");
        _switch.Width = _switch.Height = SourceRowHeight;
        _switch.Click += (_, _) => SwitchSourcePressed?.Invoke();
        _sourceRow = IconRow(MaterialSymbols.MusicNote, _sourceName);
        _sourceRow.Height = SourceRowHeight;
        _sourceRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _sourceRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _sourceName.HorizontalAlignment = HorizontalAlignment.Left;
        _sourceCount.Margin = new Thickness(6, 0, 6, 0);
        _sourceCount.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_sourceCount, 3); Grid.SetColumn(_switch, 4);
        _sourceRow.Children.Add(_sourceCount); _sourceRow.Children.Add(_switch);
        _expanded.Children.Add(_sourceRow);

        Children.Add(_normal); Children.Add(_expanded);
    }

    private static T Frozen<T>(T value) where T : Freezable { value.Freeze(); return value; }

    private static TextBlock Text(string style, double height)
    {
        var value = new TextBlock { Height = height, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = null };
        value.SetResourceReference(StyleProperty, style);
        return value;
    }

    // Expanded info rows use the body weight at title size, as in the Expanded L frame.
    private static TextBlock Row()
    {
        var value = Text("PodBodyTextStyle", RowHeight);
        value.FontSize = PodVisualSpec.TitleFontSize;
        value.LineHeight = RowHeight;
        value.VerticalAlignment = VerticalAlignment.Center;
        return value;
    }

    private static Grid IconRow(Geometry icon, TextBlock text)
    {
        var row = new Grid { Height = RowHeight, Margin = PodVisualSpec.SectionTopMargin };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(Glyph(icon, Brushes.Black, 14));
        Grid.SetColumn(text, 2);
        row.Children.Add(text);
        return row;
    }

    private static Path Glyph(Geometry data, Brush fill, double size) => new()
    {
        Data = data, Fill = fill, Width = size, Height = size, Stretch = Stretch.Uniform,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
    };

    // Chromeless button: the content is the visual; hover dims slightly and disabled controls fade.
    private static Button PlainButton(UIElement content, string name)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(OpacityProperty, 0.75));
        var disabled = new Trigger { Property = IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(OpacityProperty, 0.35));
        template.Triggers.Add(hover); template.Triggers.Add(disabled);
        var button = new Button { Content = content, Template = template, Padding = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        AutomationProperties.SetName(button, name);
        return button;
    }

    // slideToken: non-zero just after a song-change swap; each new value slides the art in once.
    public void Apply(NowPlayingState state, string appName, bool expanded, BitmapSource? art, AppVolume? volume = null,
        BitmapSource? nextArt = null, Color? nextSurface = null, int slideToken = 0)
    {
        _normal.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        _expanded.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        bool paused = state.Form == NowPlayingForm.Paused;
        _ring.Apply(art, state.Progress, paused, state.SessionCount);

        string title = state.Track.Title.Length > 0 ? state.Track.Title : appName;
        string artist = state.Track.Artist, album = state.Track.Album;
        if (artist.Length == 0 && album.Length == 0) artist = appName;
        bool split = state.Form == NowPlayingForm.Next && state.NextTrack != null;
        _split.Visibility = split ? Visibility.Visible : Visibility.Collapsed;
        _text.Width = split ? SplitTextWidth : TextWidth;
        if (split)
        {
            _nextCircle.Fill = new SolidColorBrush(nextSurface ?? Colors.White);
            if (!ReferenceEquals(NextArt, nextArt))
                _nextArt.Fill = nextArt == null ? null : Frozen(new ImageBrush(nextArt) { Stretch = Stretch.UniformToFill });
            NextArt = nextArt;
            _nextPlaceholder.Visibility = nextArt == null ? Visibility.Visible : Visibility.Collapsed;
        }
        _title.Text = title;
        LayoutCredits(artist, album, _text.Width);
        if (slideToken != 0 && slideToken != _slideToken && !split)
        {
            _slideToken = slideToken;
            SlideIn();
        }
        Time = state.Progress == null ? "" : $"{Format(state.Position)} / {Format(state.Duration)}";

        // Expanded
        _playPauseGlyph.Data = paused ? MaterialSymbols.PlayArrow : MaterialSymbols.Pause;
        AutomationProperties.SetName(_playPause, paused ? "Play" : "Pause");
        _playPause.IsEnabled = state.Controls.PlayPause;
        _previous.IsEnabled = state.Controls.Previous;
        _next.IsEnabled = state.Controls.Next;
        if (!ReferenceEquals(_artImage.Source, art)) _artImage.Source = art;
        _artPlaceholder.Visibility = art == null ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(_art, "Open " + appName);

        // Without a matched audio session the ring is hidden and the remaining controls centre.
        _volume.Visibility = volume == null ? Visibility.Collapsed : Visibility.Visible;
        _controls.ColumnDefinitions[3].Width = new GridLength(volume == null ? 0 : ControlGap);
        _controls.ColumnDefinitions[4].Width = new GridLength(volume == null ? 0 : ControlSize);
        if (volume != null) _volume.Apply(volume.Percent, volume.Muted);

        _seek.Apply(state.Progress, state.CanSeek);
        AutomationProperties.SetName(_seek, state.Progress == null ? "Seek unavailable" : $"Seek, {Spoken(state.Position)} of {Spoken(state.Duration)}");
        _expandedTitle.Text = title;
        _artistText.Text = state.Track.Artist.Length > 0 ? state.Track.Artist : appName;
        _albumText.Text = state.Track.Album;
        _albumRow.Visibility = state.Track.Album.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _sourceRow.Visibility = state.SessionCount > 1 ? Visibility.Visible : Visibility.Collapsed;
        _sourceName.Text = appName;
        _sourceCount.Text = $"{state.SessionIndex + 1} of {state.SessionCount}";

        AutomationProperties.SetName(this, (paused ? "Paused " : split ? "Next up " + (state.NextTrack!.Title.Length > 0 ? state.NextTrack.Title : appName) + ", after " : "Playing ") + title +
            (state.Track.Artist.Length > 0 ? " by " + state.Track.Artist : "") +
            (state.Progress != null ? $", {Spoken(state.Position)} of {Spoken(state.Duration)}" : ""));
    }

    // Artist then album on one line: the artist keeps its full width unless it alone overflows, and the album takes what is left.
    private void LayoutCredits(string artist, string album, double available)
    {
        _artist.Text = artist; _album.Text = album;
        if (artist.Length == 0) { _artistColumn.Width = new GridLength(0); _gapColumn.Width = new GridLength(0); _album.Visibility = Visibility.Visible; return; }
        double width = Math.Min(Math.Ceiling(Measure(artist, _artist)), available);
        double left = available - width - CreditGap;
        // Fewer than ~3 characters of album would only show an ellipsis.
        bool showAlbum = album.Length > 0 && left >= Measure("Ab…", _album);
        _artistColumn.Width = new GridLength(width);
        _gapColumn.Width = new GridLength(showAlbum ? CreditGap : 0);
        _album.Visibility = showAlbum ? Visibility.Visible : Visibility.Collapsed;
    }

    // The new song's art travels from the next circle into the ring, shrinking from 32 to 26 DIP, alongside the
    // host's cross-fade. A WPF animation, so the window repaints per frame only for these 450 ms.
    private void SlideIn()
    {
        SlidesStarted++;
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var duration = TimeSpan.FromMilliseconds(SlideDurationMs);
        _slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(SlideDistance, 0, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        foreach (var property in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            _slideScale.BeginAnimation(property, new DoubleAnimation(SlideScale, 1, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
    }

    private double Measure(string text, TextBlock like) => new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(like.FontFamily, like.FontStyle, like.FontWeight, like.FontStretch), like.FontSize, Brushes.Black,
        null, TextFormattingMode.Display, VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;

    public static string Format(TimeSpan time) => time.TotalHours >= 1
        ? time.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
        : time.ToString(@"m\:ss", CultureInfo.InvariantCulture);

    private static string Spoken(TimeSpan time) => time.TotalMinutes >= 1
        ? $"{(int)time.TotalMinutes} minutes {time.Seconds}" : $"{time.Seconds} seconds";
}
