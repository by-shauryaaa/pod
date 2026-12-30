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
using System.Windows.Threading;
using AgyPet.Modules.Music;
using AgyPet.Modules.Scrobbler;
using AgyPet.Native;

namespace AgyPet.Controls;

// The Music card (plan §4, standard-mods-plan §8).
// Normal L: the album art ring at (4, 4) and a 150-wide text column from x = 42 with the title, then the
// artist and album (the album trims first).
// Next – Normal L (the song-change split): the left segment narrows to 157 with a rounded right end, a 3 DIP
// shell-black gap, and a 40 DIP circle in the new song's colour holding its art; the text column narrows to 107.
// The swap back slides the new art from that circle into the left ring.
// The Sweep: when the song has been scrobbled, the ring's tick, a light fill that runs across the card, and "Scrobbled".
// Expanded L (docs/music-redesign-plan.md): a 184 wide column, padding 8, gap 6. The transport row (184 × 36) comes
// first so it's nearest the pointer; then the player bar, title, artist and album rows, the volume pill, the output row,
// the app row when several apps play, and the album art last, filling the width at its own aspect ratio (at most square),
// with the scrobble mark on it.
public sealed record MusicCardContent(NowPlayingState State, string AppName, BitmapSource? Art, Color Surface)
{
    public OutputVolume? Volume { get; init; }
    public MusicBoost? Boost { get; init; }
    public string? News { get; init; }
    public IReadOnlyList<AudioOutput> Outputs { get; init; } = [];
    public string? OutputInUse { get; init; }
    public IReadOnlyList<PillChoice> Apps { get; init; } = [];
    public ScrobbleNow? Scrobble { get; init; }
    public BitmapSource? NextArt { get; init; }
    public Color? NextSurface { get; init; }
    // Something to play once: the new song sliding in, and the Sweep.
    public int SlideToken { get; init; }
    public int SweepToken { get; init; }
    // The song changed just now, so its lines come in with the weight wave.
    public bool Fresh { get; init; }
}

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

    private readonly Grid _normal = new();
    private readonly StackPanel _expanded = new();
    private readonly ArtRing _ring = new();
    private readonly MovingText _title = new(12, 16), _artist = new(10, 13), _album = new(10, 13);
    private readonly CardFlood _flood = new();
    private readonly ScaleTransform _bounce = new();
    private readonly List<DispatcherTimer> _sweepSteps = new();
    private bool _sweeping, _albumWaits;
    private string? _word; // Stands in for the artist and album during the Sweep.
    private string _creditArtist = "", _creditAlbum = "", _sweepSong = "";
    private int _sweepToken;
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

    // Expanded elements
    public const double ColumnWidth = 184, TransportHeight = 36, ArtRadius = 12;
    private static readonly Brush TransparentBlack = Frozen(new SolidColorBrush(Color.FromArgb(41, 0, 0, 0)));
    private readonly Border _transport;
    private readonly Button _playPause, _previous, _next, _art, _previousSource, _nextSource;
    private readonly Path _playPauseGlyph = Glyph(MaterialSymbols.Pause, Brushes.White, 24);
    private readonly Border _artContainer;
    private readonly Image _artImage = new() { Stretch = Stretch.UniformToFill };
    private readonly MusicSeekBar _seek = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly MovingText _expandedTitle = new(12, 16) { Margin = new Thickness(0, 6, 0, 0) };
    private readonly Grid _artistRow, _albumRow;
    private readonly MusicVolumePill _volume = new() { Margin = new Thickness(0, PodPill.Gap, 0, 0) };
    private readonly PillRow _outputs = new("Sound output") { Margin = new Thickness(0, PodPill.Gap, 0, 0) };
    private readonly PillRow _apps = new("Playing apps") { Margin = new Thickness(0, PodPill.Gap, 0, 0) };
    private readonly Border _sourcePill;
    private readonly ScrobbleMark _mark = new();
    private readonly MovingText _artistText = new(10, 13), _albumText = new(10, 13);
    private readonly TextBlock _sourceName = RowText();
    // Three names fit side by side; with more apps there are arrows.
    public const int MostAppsInRow = 3;

    public ArtRing Ring => _ring;
    public MusicSeekBar Seek => _seek;
    public MusicVolumePill Volume => _volume;
    public PillRow Outputs => _outputs;
    public PillRow Apps => _apps;
    public ScrobbleMark Mark => _mark;
    public bool ShowsVolume => _volume.Visibility == Visibility.Visible && _volume.Volume != null;
    public bool ShowsOutputs => _outputs.Visibility == Visibility.Visible;
    public bool ShowsApps => _apps.Visibility == Visibility.Visible;
    public bool IsSweeping => _sweeping;
    public int SweepsStarted { get; private set; }
    public Button PlayPauseButton => _playPause;
    public Button PreviousButton => _previous;
    public Button NextButton => _next;
    public Button ArtButton => _art;
    public FrameworkElement Transport => _transport;
    public FrameworkElement ArtistRow => _artistRow;
    public FrameworkElement AlbumRow => _albumRow;
    public FrameworkElement SourcePill => _sourcePill;
    public bool ShowsArt => _art.Visibility == Visibility.Visible;

    public string Title => _title.Text;
    public string Artist => _artist.Text;
    public string Album => _album.Visibility == Visibility.Visible ? _album.Text : "";
    public double ArtistWidth { get; private set; }
    public string Time { get; private set; } = "";
    public bool ShowsSplit => _split.Visibility == Visibility.Visible;
    public double TextColumnWidth => _text.Width;
    public BitmapSource? NextArt { get; private set; }
    public Color NextSurface => (_nextCircle.Fill as SolidColorBrush)?.Color ?? Colors.Transparent;
    public int SlidesStarted { get; private set; }
    public double SlideOffset => _slide.X;
    public bool ShowsSourcePill => _sourcePill.Visibility == Visibility.Visible;
    public string SourceName => _sourceName.Text;

    public event Action? PlayPausePressed, PreviousPressed, NextPressed, ArtPressed, PreviousSourcePressed, NextSourcePressed;
    public event Action<double>? SeekCommitted;
    public event Action<int>? VolumeChangeRequested, VolumeDragged, BoostLevelRequested;
    public event Action? BoostPressed, ProfilePressed, SignInPressed;
    public event Action<string>? OutputPicked, AppPicked;

    public MusicCardView()
    {
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal); // Allo's in-between weights need exact widths.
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
        _normal.RenderTransformOrigin = new Point(0.5, 0.5);
        _normal.RenderTransform = _bounce;
        _normal.Children.Add(_flood);
        _normal.Children.Add(_text);
        _split.Children.Add(new Path { Data = SplitMask, Fill = Brushes.Black });
        var next = new Grid { Width = NextCircleSize, Height = NextCircleSize, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(NextCircleLeft, 0, 0, 0) };
        next.Children.Add(_nextCircle); next.Children.Add(_nextPlaceholder); next.Children.Add(_nextArt);
        _split.Children.Add(next);
        _normal.Children.Add(_split);
        _normal.Children.Add(_ring);

        // Expanded: padding 8, one 184-wide column, gap 6
        _expanded.Margin = new Thickness(8);
        _expanded.Width = ColumnWidth;

        // Transport: 184 × 36, black 16 %, radius 18, padding 0/12, gap 12: fast_rewind 20, a black play pill
        // (radius 18, white play/pause 24) taking the rest, fast_forward 20.
        // Icons are 24 × 24 boxes (with Material's padding), centred in the 20-wide columns of the frame.
        _previous = PlainButton(Glyph(MaterialSymbols.FastRewindRounded, Brushes.Black, 24), "Previous");
        _previous.Width = 20; _previous.Height = TransportHeight;
        _previous.Click += (_, _) => PreviousPressed?.Invoke();
        _next = PlainButton(Glyph(MaterialSymbols.FastForwardRounded, Brushes.Black, 24), "Next");
        _next.Width = 20; _next.Height = TransportHeight;
        _next.Click += (_, _) => NextPressed?.Invoke();
        _playPause = PlainButton(new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(TransportHeight / 2), Child = _playPauseGlyph }, "Pause");
        _playPause.Height = TransportHeight;
        _playPause.Click += (_, _) => PlayPausePressed?.Invoke();
        var transportGrid = new Grid();
        foreach (var width in new[] { new GridLength(20), new GridLength(12), new GridLength(1, GridUnitType.Star), new GridLength(12), new GridLength(20) })
            transportGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        Grid.SetColumn(_playPause, 2); Grid.SetColumn(_next, 4);
        transportGrid.Children.Add(_previous); transportGrid.Children.Add(_playPause); transportGrid.Children.Add(_next);
        _transport = new Border { Width = ColumnWidth, Height = TransportHeight, CornerRadius = new CornerRadius(TransportHeight / 2),
            Background = TransparentBlack, Padding = new Thickness(12, 0, 12, 0), Child = transportGrid };
        _expanded.Children.Add(_transport);

        _seek.SeekCommitted += fraction => SeekCommitted?.Invoke(fraction);
        _expanded.Children.Add(_seek);
        _expanded.Children.Add(_expandedTitle);

        // Artist and album rows: 184 × 13, a 12 glyph, gap 4, Medium 10/13
        _artistRow = IconRow(MaterialSymbols.Artist, _artistText);
        _albumRow = IconRow(MaterialSymbols.Album, _albumText);
        _expanded.Children.Add(_artistRow);
        _expanded.Children.Add(_albumRow);

        _volume.VolumeChangeRequested += delta => VolumeChangeRequested?.Invoke(delta);
        _volume.VolumeDragged += percent => VolumeDragged?.Invoke(percent);
        _volume.BoostLevelRequested += level => BoostLevelRequested?.Invoke(level);
        _volume.BoostPressed += () => BoostPressed?.Invoke();
        _outputs.Picked += id => OutputPicked?.Invoke(id);
        _apps.Picked += id => AppPicked?.Invoke(id);
        _expanded.Children.Add(_volume);
        _expanded.Children.Add(_outputs);
        _expanded.Children.Add(_apps);

        // Four or more apps: arrows on either side of the name.
        _previousSource = PlainButton(Glyph(MaterialSymbols.ArrowBackIosNew, Brushes.Black, 12), "Previous app");
        _previousSource.Width = 16;
        _previousSource.Click += (_, _) => PreviousSourcePressed?.Invoke();
        _nextSource = PlainButton(Glyph(MaterialSymbols.ArrowForwardIos, Brushes.Black, 12), "Next app");
        _nextSource.Width = 16;
        _nextSource.Click += (_, _) => NextSourcePressed?.Invoke();
        var sourceGrid = new Grid();
        sourceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sourceGrid.ColumnDefinitions.Add(new ColumnDefinition());
        sourceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _sourceName.HorizontalAlignment = HorizontalAlignment.Stretch;
        _sourceName.TextAlignment = TextAlignment.Center;
        Grid.SetColumn(_sourceName, 1); Grid.SetColumn(_nextSource, 2);
        sourceGrid.Children.Add(_previousSource); sourceGrid.Children.Add(_sourceName); sourceGrid.Children.Add(_nextSource);
        _sourcePill = new Border { Width = ColumnWidth, Height = PodPill.Height, CornerRadius = new CornerRadius(PodPill.Radius),
            Background = PodPill.Track, Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(0, 6, 0, 0), Child = sourceGrid };
        _expanded.Children.Add(_sourcePill);

        // Album art last: 184 wide at its own aspect ratio (square at most), radius 12. Hidden without art.
        _artContainer = new Border { CornerRadius = new CornerRadius(ArtRadius), Child = _artImage };
        _art = PlainButton(_artContainer, "Open app");
        _art.Width = ColumnWidth;
        _art.Click += (_, _) => ArtPressed?.Invoke();
        _mark.ProfilePressed += () => ProfilePressed?.Invoke();
        _mark.SignInPressed += () => SignInPressed?.Invoke();
        // Beside the button, not in it, so that pressing the mark doesn't open the app.
        _expanded.Children.Add(new Grid { Width = ColumnWidth, Margin = new Thickness(0, 6, 0, 0), Children = { _art, _mark } });

        Children.Add(_normal); Children.Add(_expanded);
    }

    private static T Frozen<T>(T value) where T : Freezable { value.Freeze(); return value; }

    private static TextBlock RowText()
    {
        var text = new TextBlock { FontWeight = FontWeights.Medium, FontSize = 10, LineHeight = 13, Height = 13, Foreground = Brushes.Black,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.FontFamilyProperty, "Allo");
        return text;
    }

    private static Grid IconRow(Geometry icon, FrameworkElement text)
    {
        var row = new Grid { Width = ColumnWidth, Height = 13, Margin = new Thickness(0, 6, 0, 0) };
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
        Data = MaterialSymbols.Framed(data), Fill = fill, Width = size, Height = size, Stretch = Stretch.Uniform,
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

    public void Apply(MusicCardContent content, bool expanded)
    {
        var (state, appName, art, surface) = content;
        // The host fades the next content in over this one: only what could already be seen moves.
        bool moves = expanded && _expanded.Visibility == Visibility.Visible && IsVisible && Opacity > 0;
        _normal.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        _expanded.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        bool paused = state.Form == NowPlayingForm.Paused;
        _ring.Apply(art, state.Progress, paused, state.SessionCount);

        string title = state.Track.Title.Length > 0 ? state.Track.Title : appName;
        string artist = state.Track.Artist, album = state.Track.Album;
        if (artist.Length == 0 && album.Length == 0) artist = appName;
        bool split = state.Form == NowPlayingForm.Next && state.NextTrack != null;
        string song = state.TrackKey + "\u001f" + title;
        if (_sweeping && (expanded || split || song != _sweepSong)) EndSweep();
        _split.Visibility = split ? Visibility.Visible : Visibility.Collapsed;
        _text.Width = split ? SplitTextWidth : TextWidth;
        if (split)
        {
            _nextCircle.Fill = new SolidColorBrush(content.NextSurface ?? Colors.White);
            if (!ReferenceEquals(NextArt, content.NextArt))
                _nextArt.Fill = content.NextArt == null ? null : Frozen(new ImageBrush(content.NextArt) { Stretch = Stretch.UniformToFill });
            NextArt = content.NextArt;
            _nextPlaceholder.Visibility = NextArt == null ? Visibility.Visible : Visibility.Collapsed;
        }
        _title.Set(title, 600, content.Fresh && !expanded);
        (_creditArtist, _creditAlbum) = (artist, album);
        LayoutCredits(content.Fresh && !expanded);
        if (content.SlideToken != 0 && content.SlideToken != _slideToken && !split)
        {
            _slideToken = content.SlideToken;
            SlideIn();
        }
        if (content.SweepToken != 0 && content.SweepToken != _sweepToken && !split && !expanded)
        {
            _sweepToken = content.SweepToken;
            StartSweep(song, surface);
        }
        Time = state.Progress == null ? "" : $"{Format(state.Position)} / {Format(state.Duration)}";
        AutomationProperties.SetName(this, (paused ? "Paused " : split ? "Next up " + (state.NextTrack!.Title.Length > 0 ? state.NextTrack.Title : appName) + ", after " : "Playing ") + title +
            (state.Track.Artist.Length > 0 ? " by " + state.Track.Artist : "") +
            (state.Progress != null ? $", {Spoken(state.Position)} of {Spoken(state.Duration)}" : ""));

        if (expanded) ApplyExpanded(content, title, paused, moves);
    }

    private void ApplyExpanded(MusicCardContent content, string title, bool paused, bool moves)
    {
        var (state, appName, art, surface) = content;
        _playPauseGlyph.Data = MaterialSymbols.Framed(paused ? MaterialSymbols.PlayArrow : MaterialSymbols.Pause);
        AutomationProperties.SetName(_playPause, paused ? "Play" : "Pause");
        _playPause.IsEnabled = state.Controls.PlayPause;
        _previous.IsEnabled = state.Controls.Previous;
        _next.IsEnabled = state.Controls.Next;
        _seek.Apply(state.Position, state.Progress == null ? null : state.Duration, state.CanSeek, paused, moves);

        _expandedTitle.Set(title, 600, content.Fresh);
        _artistText.Set(state.Track.Artist.Length > 0 ? state.Track.Artist : appName, 500, content.Fresh);
        _albumText.Set(state.Track.Album, 500, content.Fresh);
        _albumRow.Visibility = state.Track.Album.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        int inUse = content.Outputs.ToList().FindIndex(o => o.Id == content.OutputInUse);
        _volume.Apply(content.Volume, inUse >= 0 ? content.Outputs[inUse].Kind : OutputKind.Speaker, content.Boost, content.News, surface, moves);
        _outputs.Apply(inUse < 0 ? [] : content.Outputs.Select(o => new PillChoice(o.Id, o.Name, o.Kind)).ToList(), inUse, surface, moves);

        bool arrows = state.SessionCount > MostAppsInRow;
        _apps.Apply(arrows ? [] : content.Apps, content.Apps.ToList().FindIndex(a => a.Key == state.SessionId), surface, moves);
        _sourcePill.Visibility = arrows ? Visibility.Visible : Visibility.Collapsed;
        _sourceName.Text = appName;
        AutomationProperties.SetName(_sourcePill, $"{appName}, app {state.SessionIndex + 1} of {state.SessionCount}");

        _art.Visibility = art == null ? Visibility.Collapsed : Visibility.Visible;
        if (art != null)
        {
            if (!ReferenceEquals(_artImage.Source, art)) _artImage.Source = art;
            double height = Math.Round(ColumnWidth * Math.Min(1.0, (double)art.PixelHeight / Math.Max(1, art.PixelWidth)));
            _art.Height = _artContainer.Height = height;
            _artContainer.Clip = new RectangleGeometry(new Rect(0, 0, ColumnWidth, height), ArtRadius, ArtRadius);
        }
        AutomationProperties.SetName(_art, "Open " + appName);
        // Without artwork there's nowhere to put it; Settings says how Last.fm is doing.
        _mark.Apply(art == null ? null : content.Scrobble, surface, moves && !content.Fresh);
    }

    private void LayoutCredits(bool wave)
    {
        string artist = _word ?? _creditArtist, album = _word != null || _albumWaits ? "" : _creditAlbum;
        double weight = _word != null ? 800 : 600, available = _text.Width;
        // Without an album beside it, the artist gets all the room, because letters are wider while they move.
        double width = artist.Length == 0 ? 0 : Math.Min(Math.Ceiling(AlloText.Width(artist, weight, 10) is var known && AlloText.Has(artist) ? known + 1
            : AlloText.Line(artist, weight, 10, Brushes.Black, 1).WidthIncludingTrailingWhitespace), available);
        double left = available - width - (artist.Length == 0 ? 0 : CreditGap);
        bool showAlbum = album.Length > 0 && (artist.Length == 0 || left >= AlloText.Width("Ab…", 500, 10));
        _artistColumn.Width = new GridLength(showAlbum || artist.Length == 0 ? width : available);
        _gapColumn.Width = new GridLength(showAlbum && artist.Length > 0 ? CreditGap : 0);
        ArtistWidth = width;
        _album.Visibility = showAlbum ? Visibility.Visible : Visibility.Collapsed;
        _artist.Set(artist, weight, wave);
        _album.Set(album, 500, wave);
    }

    // --- The Sweep ---

    private const double WordAt = 430, AlbumBackAt = ArtRing.SweepMs + 900;

    private void StartSweep(string song, Color surface)
    {
        EndSweep();
        SweepsStarted++;
        _sweeping = true; _sweepSong = song;
        bool moves = PodMotion.Decorative;
        _ring.Sweep(surface, moves);
        if (moves)
        {
            _flood.Start(surface);
            double[] Frames(double first, double second) => [0, 1, 1 / 3.0, first, 2 / 3.0, second, 1, 1];
            _bounce.BeginAnimation(ScaleTransform.ScaleXProperty, Bounce(Frames(1.045, .985)));
            _bounce.BeginAnimation(ScaleTransform.ScaleYProperty, Bounce(Frames(.94, 1.03)));
        }
        void Say() { _word = "Scrobbled"; if (moves) _title.Replay(); LayoutCredits(moves); }
        if (!moves) Say(); else After(WordAt, Say);
        After(ArtRing.SweepMs, () =>
        {
            _word = null;
            if (!moves) { EndSweep(); return; }
            _albumWaits = true;
            LayoutCredits(true);
        });
        if (moves) After(AlbumBackAt, () => { _albumWaits = false; LayoutCredits(true); EndSweep(); });
    }

    private static DoubleAnimationUsingKeyFrames Bounce(double[] frames)
    {
        // One curve over all of it, as in the mockup, so it's sampled into straight pieces.
        var animation = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(360), Duration = TimeSpan.FromMilliseconds(420), FillBehavior = FillBehavior.Stop };
        for (int i = 0; i <= 20; i++) animation.KeyFrames.Add(new LinearDoubleKeyFrame(Keyframes.Value(Bezier.EaseOut.At(i / 20.0), frames), KeyTime.FromPercent(i / 20.0)));
        return animation;
    }

    private void After(double ms, Action step)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); step(); };
        _sweepSteps.Add(timer);
        timer.Start();
    }

    // At once, because another song has started or the card is opening.
    private void EndSweep()
    {
        foreach (var timer in _sweepSteps) timer.Stop();
        _sweepSteps.Clear();
        if (!_sweeping) return;
        _sweeping = _albumWaits = false; _word = null;
        _ring.EndSweep(); _flood.Stop();
        _bounce.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _bounce.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        LayoutCredits(false);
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

    public static string Format(TimeSpan time) => time.TotalHours >= 1
        ? time.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
        : time.ToString(@"m\:ss", CultureInfo.InvariantCulture);

    private static string Spoken(TimeSpan time) => time.TotalMinutes >= 1
        ? $"{(int)time.TotalMinutes} minutes {time.Seconds}" : $"{time.Seconds} seconds";
}

// The light fill that runs in from the left, stays while the card says "Scrobbled", and leaves on the right.
internal sealed class CardFlood : MotionElement
{
    private static readonly Geometry Card = Frozen(new RectangleGeometry(new Rect(0, 0, PodVisualSpec.CardWidthLarge, 40), PodVisualSpec.CardCornerRadius, PodVisualSpec.CardCornerRadius));
    private static readonly Bezier Leave = new(.6, 0, .8, .4);
    private double _start = double.NegativeInfinity;
    private Brush _light = Brushes.White;

    public CardFlood()
    {
        Width = PodVisualSpec.CardWidthLarge; Height = 40;
        HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Top;
        IsHitTestVisible = false;
    }

    public void Start(Color surface) { (_start, _light) = (Now, PodPill.Frozen(PodPill.MixWith(surface, .45))); MoveUntil(_start + ArtRing.SweepMs); }
    public void Stop() { _start = double.NegativeInfinity; InvalidateVisual(); }

    protected override void OnRender(DrawingContext draw)
    {
        double t = Now - _start, away = PodVisualSpec.CardWidthLarge + 1;
        double x = t < 2170 ? -away * (1 - Bezier.Out.At(Math.Clamp((t - 380) / 520, 0, 1))) : away * Leave.At(Math.Clamp((t - 2170) / 420, 0, 1));
        if (t < 380 || Math.Abs(x) >= away) return;
        draw.PushClip(Card);
        draw.PushTransform(new TranslateTransform(x, 0));
        draw.DrawGeometry(_light, null, Card);
        draw.Pop(); draw.Pop();
    }
}
