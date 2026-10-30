using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AgyPet.Modules.Music;
using AgyPet.Native;

namespace AgyPet.Controls;

// The Music card (plan §4, standard-mods-plan §8).
// Normal L: the album art ring at (4, 4) and a 150-wide text column from x = 42 with the title, then the
// artist and album (the album trims first).
// Next – Normal L (the song-change split): the left segment narrows to 157 with a rounded right end, a 3 DIP
// shell-black gap, and a 40 DIP circle in the new song's colour holding its art; the text column narrows to 107.
// The swap back slides the new art from that circle into the left ring.
// Expanded L (§8.3): Top row 184 × 106 (left column 72: play/pause 72×36, volume bar 72×22, skip pill 72×36;
// art 106×106); seek bar 184 × 12; title 184 × 16; artist, album, device rows 184 × 13; app switcher 184 × 19.
public sealed class MusicCardView : Grid
{
    public const double TextLeft = 42, TextWidth = 150, CreditGap = 8;
    public const double SplitWidth = 157, NextCircleLeft = 160, NextCircleSize = 40, NextArtSize = 32, SplitTextWidth = 107;
    public const double SlideDurationMs = 450;
    public const double SlideDistance = NextCircleLeft + NextCircleSize / 2 - (4 + ArtRing.DefaultSize / 2);
    public const double SlideScale = NextArtSize / ArtRing.ArtDiameter;

    private static readonly Geometry SplitMask = Frozen(new CombinedGeometry(GeometryCombineMode.Exclude,
        new CombinedGeometry(GeometryCombineMode.Exclude,
            new RectangleGeometry(new Rect(0, 0, PodVisualSpec.CardWidthLarge, 40), PodVisualSpec.CardCornerRadius, PodVisualSpec.CardCornerRadius),
            new RectangleGeometry(new Rect(0, 0, SplitWidth, 40), PodVisualSpec.CardCornerRadius, PodVisualSpec.CardCornerRadius)),
        new EllipseGeometry(new Rect(NextCircleLeft, 0, NextCircleSize, NextCircleSize))));

    public const double SeekTravel = PodVisualSpec.CardWidthLarge - 16 - MusicSeekBar.ThumbWidth;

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

    // Expanded elements (§8.3)
    private readonly Grid _topRow = new() { Width = 184, Height = 106 };
    private readonly StackPanel _leftColumn = new() { Width = 72, Height = 106 };
    private readonly Button _playPause, _previous, _next, _art, _previousSource, _nextSource;
    private readonly Path _playPauseGlyph = Glyph(MaterialSymbols.Pause, Brushes.White, 24);
    private readonly MusicVolumeBar _volumeBar = new();
    private readonly Border _skipPill;
    private readonly Border _artContainer;
    private readonly Image _artImage = new() { Stretch = Stretch.UniformToFill };
    private readonly Path _artPlaceholder = Glyph(MaterialSymbols.MusicNote, Brushes.Black, 24);
    private readonly MusicSeekBar _seek = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _expandedTitle = new();
    private readonly Grid _artistRow, _albumRow, _deviceRow;
    private readonly Border _sourcePill;
    private readonly TextBlock _artistText = RowText(), _albumText = RowText(), _deviceText = RowText(), _sourceName = RowText();

    public ArtRing Ring => _ring;
    public MusicSeekBar Seek => _seek;
    public MusicVolumeBar VolumeBar => _volumeBar;
    public bool ShowsVolume => _volumeBar.Visibility == Visibility.Visible;
    public Button PlayPauseButton => _playPause;
    public Button PreviousButton => _previous;
    public Button NextButton => _next;
    public Button ArtButton => _art;
    public FrameworkElement TopRow => _topRow;
    public FrameworkElement LeftColumn => _leftColumn;
    public FrameworkElement ArtistRow => _artistRow;
    public FrameworkElement AlbumRow => _albumRow;
    public FrameworkElement DeviceRow => _deviceRow;
    public FrameworkElement SourcePill => _sourcePill;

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
    public bool ShowsSourcePill => _sourcePill.Visibility == Visibility.Visible;
    public string SourceName => _sourceName.Text;
    public bool ShowsDevice => _deviceRow.Visibility == Visibility.Visible;
    public string DeviceName => _deviceText.Text;

    public event Action? PlayPausePressed, PreviousPressed, NextPressed, ArtPressed, PreviousSourcePressed, NextSourcePressed;
    public event Action<double>? SeekCommitted;
    public event Action<int>? VolumeChangeRequested;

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
        _normal.Children.Add(_ring);

        // Expanded (§8.3): padding 8, column, gap 6
        _expanded.Margin = new Thickness(8);
        _expanded.Width = 184;

        // Top row: 184 × 106, gap 6 between left column (72) and art (106)
        _topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
        _topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        _topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(106) });

        // Left column: 72 × 106. Play/pause 72×36, volume bar 72×22, skip pill 72×36 (gaps 6)
        var playBorder = new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(12), Child = _playPauseGlyph };
        _playPause = PlainButton(playBorder, "Pause");
        _playPause.Width = 72; _playPause.Height = 36;
        _playPause.Click += (_, _) => PlayPausePressed?.Invoke();

        _volumeBar.Margin = new Thickness(0, 6, 0, 6);
        _volumeBar.VolumeChangeRequested += delta => VolumeChangeRequested?.Invoke(delta);

        // Previous / Next pill: 72 × 36, 2px black border, radius 12, transparent inside
        _previous = PlainButton(Glyph(MaterialSymbols.SkipPrevious, Brushes.Black, 20), "Previous");
        _previous.Width = 36; _previous.Height = 36;
        _previous.Click += (_, _) => PreviousPressed?.Invoke();

        _next = PlainButton(Glyph(MaterialSymbols.SkipNext, Brushes.Black, 20), "Next");
        _next.Width = 36; _next.Height = 36;
        _next.Click += (_, _) => NextPressed?.Invoke();

        var skipGrid = new Grid();
        skipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        skipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        Grid.SetColumn(_next, 1);
        skipGrid.Children.Add(_previous); skipGrid.Children.Add(_next);

        _skipPill = new Border
        {
            Width = 72,
            Height = 36,
            CornerRadius = new CornerRadius(12),
            BorderBrush = Brushes.Black,
            BorderThickness = new Thickness(2),
            Background = Brushes.Transparent,
            Child = skipGrid
        };

        _leftColumn.Children.Add(_playPause);
        _leftColumn.Children.Add(_volumeBar);
        _leftColumn.Children.Add(_skipPill);
        _topRow.Children.Add(_leftColumn);

        // Art: 106 × 106, radius 12, clipped to rounded rect
        var artGrid = new Grid();
        artGrid.Children.Add(_artPlaceholder);
        artGrid.Children.Add(_artImage);
        _artContainer = new Border
        {
            Width = 106,
            Height = 106,
            CornerRadius = new CornerRadius(12),
            Clip = new RectangleGeometry(new Rect(0, 0, 106, 106), 12, 12),
            Child = artGrid
        };
        _art = PlainButton(_artContainer, "Open app");
        _art.Width = 106; _art.Height = 106;
        _art.Click += (_, _) => ArtPressed?.Invoke();
        Grid.SetColumn(_art, 2);
        _topRow.Children.Add(_art);

        _expanded.Children.Add(_topRow);

        // Seek bar (184 × 12)
        _seek.SeekCommitted += fraction => SeekCommitted?.Invoke(fraction);
        _expanded.Children.Add(_seek);

        // Title: Geist 600 12/16, black, 184 wide, CharacterEllipsis
        _expandedTitle.FontFamily = TryFindResource("Geist") as FontFamily ?? new FontFamily("Segoe UI");
        _expandedTitle.FontWeight = FontWeights.SemiBold;
        _expandedTitle.FontSize = 12;
        _expandedTitle.LineHeight = 16;
        _expandedTitle.Height = 16;
        _expandedTitle.Foreground = Brushes.Black;
        _expandedTitle.TextTrimming = TextTrimming.CharacterEllipsis;
        _expandedTitle.Margin = new Thickness(0, 6, 0, 0);
        _expanded.Children.Add(_expandedTitle);

        // Rows: gap 4, 184 × 13, Margin top 6
        _artistRow = IconRow(MaterialSymbols.Artist, _artistText);
        _albumRow = IconRow(MaterialSymbols.Album, _albumText);
        _deviceRow = IconRow(MaterialSymbols.MusicCast, _deviceText);
        _expanded.Children.Add(_artistRow);
        _expanded.Children.Add(_albumRow);
        _expanded.Children.Add(_deviceRow);

        // App switcher: 184 × 19, 1px black border, radius 12, Margin top 6
        _previousSource = PlainButton(Glyph(MaterialSymbols.ChevronLeft, Brushes.Black, 12), "Previous app");
        _previousSource.Width = 19; _previousSource.Height = 19;
        _previousSource.Click += (_, _) => PreviousSourcePressed?.Invoke();

        _nextSource = PlainButton(Glyph(MaterialSymbols.ChevronRight, Brushes.Black, 12), "Next app");
        _nextSource.Width = 19; _nextSource.Height = 19;
        _nextSource.Click += (_, _) => NextSourcePressed?.Invoke();

        var sourceGrid = new Grid();
        sourceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(19) });
        sourceGrid.ColumnDefinitions.Add(new ColumnDefinition());
        sourceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(19) });
        _sourceName.HorizontalAlignment = HorizontalAlignment.Center;
        _sourceName.TextAlignment = TextAlignment.Center;
        Grid.SetColumn(_sourceName, 1); Grid.SetColumn(_nextSource, 2);
        sourceGrid.Children.Add(_previousSource); sourceGrid.Children.Add(_sourceName); sourceGrid.Children.Add(_nextSource);

        _sourcePill = new Border
        {
            Width = 184,
            Height = 19,
            CornerRadius = new CornerRadius(12),
            BorderBrush = Brushes.Black,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 6, 0, 0),
            Child = sourceGrid
        };
        _expanded.Children.Add(_sourcePill);

        Children.Add(_normal); Children.Add(_expanded);
    }

    private static T Frozen<T>(T value) where T : Freezable { value.Freeze(); return value; }

    private static TextBlock Text(string style, double height)
    {
        var value = new TextBlock { Height = height, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = null };
        value.SetResourceReference(StyleProperty, style);
        return value;
    }

    private static TextBlock RowText() => new()
    {
        FontFamily = new FontFamily("Segoe UI"),
        FontWeight = FontWeights.Medium,
        FontSize = 10,
        LineHeight = 13,
        Height = 13,
        Foreground = Brushes.Black,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static Grid IconRow(Geometry icon, TextBlock text)
    {
        var row = new Grid { Width = 184, Height = 13, Margin = new Thickness(0, 6, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(Glyph(icon, Brushes.Black, 12));
        Grid.SetColumn(text, 2);
        row.Children.Add(text);
        return row;
    }

    private static Path Glyph(Geometry data, Brush fill, double size) => new()
    {
        Data = data, Fill = fill, Width = size, Height = size, Stretch = Stretch.Uniform,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
    };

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
        var button = new Button { Content = content, Template = template, Padding = new Thickness(0), Cursor = Cursors.Hand,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        AutomationProperties.SetName(button, name);
        return button;
    }

    public void Apply(NowPlayingState state, string appName, bool expanded, BitmapSource? art, OutputVolume? volume = null, string? device = null,
        BitmapSource? nextArt = null, Color? nextSurface = null, int slideToken = 0, Color? currentSurface = null)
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

        // Expanded (§8.3)
        _playPauseGlyph.Data = paused ? MaterialSymbols.PlayArrow : MaterialSymbols.Pause;
        AutomationProperties.SetName(_playPause, paused ? "Play" : "Pause");
        _playPause.IsEnabled = state.Controls.PlayPause;
        _previous.IsEnabled = state.Controls.Previous;
        _next.IsEnabled = state.Controls.Next;

        Color surface = currentSurface ?? MusicModule.DefaultSurface;
        if (art != null)
        {
            _artImage.Source = art;
            _artImage.Visibility = Visibility.Visible;
            _artPlaceholder.Visibility = Visibility.Collapsed;
            _artContainer.Background = Brushes.Transparent;
        }
        else
        {
            _artImage.Source = null;
            _artImage.Visibility = Visibility.Collapsed;
            _artPlaceholder.Visibility = Visibility.Visible;
            _artContainer.Background = new SolidColorBrush(Shade(surface, 0.85));
        }
        AutomationProperties.SetName(_art, "Open " + appName);

        _volumeBar.Apply(volume);

        _seek.Apply(state.Progress, state.CanSeek, new SolidColorBrush(surface));
        AutomationProperties.SetName(_seek, state.Progress == null ? "Seek unavailable" : $"Seek, {Spoken(state.Position)} of {Spoken(state.Duration)}");

        _expandedTitle.Text = title;
        _artistText.Text = state.Track.Artist.Length > 0 ? state.Track.Artist : appName;
        _albumText.Text = state.Track.Album;
        _albumRow.Visibility = state.Track.Album.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _deviceText.Text = device ?? "";
        _deviceRow.Visibility = string.IsNullOrEmpty(device) ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(_deviceRow, device == null ? "" : "Playing on " + device);

        _sourcePill.Visibility = state.SessionCount > 1 ? Visibility.Visible : Visibility.Collapsed;
        _sourceName.Text = appName;
        AutomationProperties.SetName(_sourcePill, $"{appName}, app {state.SessionIndex + 1} of {state.SessionCount}");

        AutomationProperties.SetName(this, (paused ? "Paused " : split ? "Next up " + (state.NextTrack!.Title.Length > 0 ? state.NextTrack.Title : appName) + ", after " : "Playing ") + title +
            (state.Track.Artist.Length > 0 ? " by " + state.Track.Artist : "") +
            (state.Progress != null ? $", {Spoken(state.Position)} of {Spoken(state.Duration)}" : ""));
    }

    private static Color Shade(Color c, double factor) =>
        Color.FromRgb((byte)Math.Clamp(Math.Round(c.R * factor), 0, 255),
                      (byte)Math.Clamp(Math.Round(c.G * factor), 0, 255),
                      (byte)Math.Clamp(Math.Round(c.B * factor), 0, 255));

    private void LayoutCredits(string artist, string album, double available)
    {
        _artist.Text = artist; _album.Text = album;
        if (artist.Length == 0) { _artistColumn.Width = new GridLength(0); _gapColumn.Width = new GridLength(0); _album.Visibility = Visibility.Visible; return; }
        double width = Math.Min(Math.Ceiling(Measure(artist, _artist)), available);
        double left = available - width - CreditGap;
        bool showAlbum = album.Length > 0 && left >= Measure("Ab…", _album);
        _artistColumn.Width = new GridLength(width);
        _gapColumn.Width = new GridLength(showAlbum ? CreditGap : 0);
        _album.Visibility = showAlbum ? Visibility.Visible : Visibility.Collapsed;
    }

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
