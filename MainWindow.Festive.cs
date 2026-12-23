using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Controls.Festive;
using AgyPet.Controls.Snow;
using AgyPet.Modules;
using AgyPet.Modules.Music;
using AgyPet.Native;
using AgyPet.State;
using AgyPet.Utils;
using AgyPet.Views;

namespace AgyPet;

// Settings → Festive → Ultra Festive: decides when there are lights, a snowman, Santa and fireworks, and gives each a
// click-through window no bigger than it needs (docs/ultra-festive-plan.md).
public partial class MainWindow
{
    private const double NewYearPreviewSeconds = 15;
    private static readonly TimeSpan SongGrace = TimeSpan.FromSeconds(4);

    private readonly DispatcherTimer _festiveWatch = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _festiveFrame = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch _festiveClock = new(), _skyClock = new();
    private readonly LightString _lights = new();
    private readonly SnowmanModel _snowman = new();
    private readonly TaskbarFestiveModel _taskbarFestive = new();
    private readonly SkyShow _sky = new();
    private readonly AuroraModel _aurora = new();
    private readonly SpiceStormModel _spiceStorm = new();
    private readonly LightsLayer _lightsLayer = new();
    private readonly SnowmanLayer _snowmanLayer = new();
    private readonly TaskbarFestiveLayer _taskbarFestiveLayer = new();
    private readonly System.Windows.Controls.Grid _bottomFestiveRoot = new();
    private readonly SkyLayer _skyLayer = new();
    private readonly AuroraLayer _auroraLayer = new();
    private readonly DoomRunesLayer _doomRunesLayer = new();
    private readonly LongTaskWatch _longTask = new();
    private FestiveOverlayWindow? _lightsWindow, _snowmanWindow, _skyWindow, _auroraWindow;
    private bool _festiveDisposed, _lightsWanted, _snowmanWanted, _treesWanted, _auroraWanted, _doomRunesWanted, _spiceWanted, _skyRendering, _driftTouched;
    private DateTime _festivePreviewUntil, _dunePreviewUntil, _doomsdayPreviewUntil, _newYearPreviewAt, _songSeen, _cinemaSongSeen, _festiveLastTick;
    private CinemaTheme _activeCinema = CinemaTheme.Christmas, _cinemaSongTheme = CinemaTheme.None;
    private int _newYearPreviewYear;
    private Point? _festivePointer;

    public LightString Lights => _lights;
    public SnowmanModel Snowman => _snowman;
    public AuroraModel Aurora => _aurora;
    public SpiceStormModel SpiceStorm => _spiceStorm;
    public CinemaTheme ActiveCinema => _activeCinema;
    public SkyShow Sky => _sky;
    // For tests: what the festive clock reads, and what's playing.
    public Func<DateTime> FestiveNow { get; set; } = () => DateTime.Now;
    public Func<MediaTrack?>? FestiveSongOverride { get; set; }

    private void InitializeFestive()
    {
        _lightsLayer.Lights = _lights;
        _snowmanLayer.Model = _snowman;
        _taskbarFestiveLayer.Model = _taskbarFestive;
        _auroraLayer.Model = _aurora;
        _bottomFestiveRoot.Children.Add(_taskbarFestiveLayer);
        _bottomFestiveRoot.Children.Add(_snowmanLayer);
        _skyLayer.Show = _sky;

        System.Windows.Controls.Panel.SetZIndex(_doomRunesLayer, -1);
        System.Windows.Controls.Canvas.SetTop(_doomRunesLayer, -8);
        PodCanvas.Children.Add(_doomRunesLayer);

        Action<double, double> dropSnow = (x, v) =>
        {
            if (!SnowEnabled || SnowBlocked || !SettingsService.Instance.Snow.SettleOnTaskbar) return;
            ShowSnowWindow();
            _snow.AddGround(x, v);
            _driftTouched = true;
        };

        _snowman.GroundAt = x => _snow.GroundHeight(x);
        _snowman.Scoop = (x, r) => { if (_snow.ScoopGround(x, r)) _driftTouched = true; };
        _snowman.Drop = dropSnow;

        _taskbarFestive.GroundAt = x => _snow.GroundHeight(x);
        _taskbarFestive.SnowmanSite = () => _snowman.HasBody ? _snowman.Site : null;
        _taskbarFestive.DropSnow = dropSnow;

        _sky.GroundAt = x => _snow.GroundHeight(x);
        _sky.OnGiftLanded = (x, size, colour) =>
        {
            _taskbarFestive.Resize((int)Math.Round(_workArea.Width));
            _taskbarFestive.AddLandedGift(x, size, colour);
            if (!_festiveFrame.IsEnabled && FestiveAllowed)
            {
                _festiveClock.Restart();
                _festiveFrame.Start();
            }
        };
        _festiveLastTick = FestiveNow();
        _festiveWatch.Tick += (_, _) => FestiveTick();
        _festiveFrame.Tick += (_, _) => FestiveFrame();
        SettingsService.Instance.PropertyChanged += FestiveSettingsChanged;
        Closed += (_, _) => DisposeFestive();
        _festiveWatch.Start();
    }

    private void FestiveSettingsChanged(object? sender, PropertyChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() => { if (!_festiveDisposed) FestiveTick(); });

    // ---- Previews (Settings → Festive) ----
    public void PreviewFestive(TimeSpan duration)
    {
        _dunePreviewUntil = _doomsdayPreviewUntil = DateTime.MinValue;
        _festivePreviewUntil = FestiveNow() + duration;
        FestiveTick();
    }

    public void PreviewDune(TimeSpan duration)
    {
        _festivePreviewUntil = _doomsdayPreviewUntil = DateTime.MinValue;
        _dunePreviewUntil = FestiveNow() + duration;
        FestiveTick();
    }

    public void PreviewDoomsday(TimeSpan duration)
    {
        _festivePreviewUntil = _dunePreviewUntil = DateTime.MinValue;
        _doomsdayPreviewUntil = FestiveNow() + duration;
        FestiveTick();
    }

    public void PreviewSanta() { if (FestiveAllowed && _activeCinema == CinemaTheme.Christmas) FlySanta(); }

    public void PreviewNewYear()
    {
        var now = FestiveNow();
        _newYearPreviewAt = now.AddSeconds(NewYearPreviewSeconds);
        _newYearPreviewYear = now.Year + 1;
        PreviewFestive(TimeSpan.FromSeconds(NewYearPreviewSeconds + SkyShow.FireworkSeconds));
    }

    private bool FestivePreviewing => FestiveNow() < _festivePreviewUntil;

    // Never with animations off, over a full-screen app, on the lock screen, or while the pod is paused.
    private bool FestiveAllowed =>
        !_paused && SettingsService.Instance.CurrentConfig.AnimationMode != AnimationMode.Off && !UserActivity.Instance.IsLocked
        && (SuppressFullscreenCheck || !FullscreenState.IsActive());

    private MediaTrack? CurrentMusicTrack()
    {
        if (FestiveSongOverride != null) return FestiveSongOverride();
        var music = ModuleRegistry.Modules.OfType<MusicModule>().FirstOrDefault(m => m.IsEnabled);
        var state = music?.State;
        return state?.Form switch { NowPlayingForm.Playing => state.Track, NowPlayingForm.Next => state.NextTrack ?? state.Track, _ => null };
    }

    private bool ChristmasSongPlaying()
    {
        var track = CurrentMusicTrack();
        var now = FestiveNow();
        if (track != null && ChristmasSongs.Matches(track)) _songSeen = now;
        // Between one carol and the next the lights stay on.
        return now - _songSeen < SongGrace && now >= _songSeen;
    }

    private CinemaTheme CinemaSongPlaying(DateTime now)
    {
        var track = CurrentMusicTrack();
        if (track != null)
        {
            if (CinemaSongs.MatchesDune(track)) { _cinemaSongTheme = CinemaTheme.Dune; _cinemaSongSeen = now; }
            else if (CinemaSongs.MatchesDoomsday(track)) { _cinemaSongTheme = CinemaTheme.Doomsday; _cinemaSongSeen = now; }
        }
        return now - _cinemaSongSeen < SongGrace && now >= _cinemaSongSeen ? _cinemaSongTheme : CinemaTheme.None;
    }

    private CinemaTheme ResolveCinemaTheme(FestiveSettings s, DateTime now, bool allowed)
    {
        if (!allowed) return CinemaTheme.None;
        if (now < _dunePreviewUntil) return CinemaTheme.Dune;
        if (now < _doomsdayPreviewUntil) return CinemaTheme.Doomsday;
        if (FestivePreviewing) return CinemaTheme.Christmas;
        if (s.CinemaThemes)
        {
            var song = CinemaSongPlaying(now);
            if (song != CinemaTheme.None) return song;
            if (CinemaRules.IsDoomsdayDay(now)) return CinemaTheme.Doomsday;
            var cameo = CinemaRules.CameoAt(now);
            if (cameo != CinemaTheme.None) return cameo;
        }
        return CinemaTheme.Christmas;
    }

    private void PauseFestive(bool paused)
    {
        // What came and went during the pause (Santa's hour, midnight) isn't made up for afterwards.
        _festiveLastTick = FestiveNow();
        FestiveTick();
        if (paused) _festiveWatch.Stop();
        else if (!_festiveDisposed) _festiveWatch.Start();
    }

    private void FestiveTick()
    {
        if (_festiveDisposed) return;
        var s = SettingsService.Instance.Festive;
        DateTime now = FestiveNow(), before = _festiveLastTick;
        _festiveLastTick = now;
        bool allowed = FestiveAllowed;
        var prevCinema = _activeCinema;
        _activeCinema = ResolveCinemaTheme(s, now, allowed);

        bool xmasActive = _activeCinema == CinemaTheme.Christmas;
        bool ultra = xmasActive && (s.IsOnAt(now) || FestivePreviewing);
        bool longTask = _longTask.Update(PetStateManager.Instance.CurrentState, now);

        _auroraWanted = _activeCinema == CinemaTheme.Doomsday;
        _doomRunesWanted = _auroraWanted && IsVisible && !IsPodHidden()
            && ShellBorder.Visibility == Visibility.Visible
            && !_launcher.IsOpen && !_aodOverCards && _aodProgress <= .001;
        _spiceWanted = _activeCinema == CinemaTheme.Dune && !SnowBlocked && !SnowUnavailable;

        _lightsWanted = xmasActive && ((ultra && (s.Lights || _newYearPreviewAt > now)) || (s.LightsForSongs && ChristmasSongPlaying()));
        _snowmanWanted = ultra && s.Snowman;
        _treesWanted = ultra && SettingsService.Instance.Snow.SettleOnTaskbar;
        if (_snowWindow != null) _snowWindow.Crystals = ultra;

        if (_activeCinema != prevCinema)
        {
            if (!xmasActive) StopSky();
            SnowWatchTick();
        }

        if (ultra)
        {
            if (s.Santa && (longTask || FestiveRules.SantaHourBetween(before, now))) FlySanta();
            if (FestiveRules.NewYearBetween(before, now)) StartFireworks(now.Year);
            if (_newYearPreviewAt != default && now >= _newYearPreviewAt)
            {
                _newYearPreviewAt = default;
                StartFireworks(_newYearPreviewYear);
            }
        }
        if (!allowed)
        {
            // Straight away, not with a farewell: something full-screen is up.
            StopSky();
            _taskbarFestive.Clear();
            _aurora.Clear();
            _doomRunesLayer.Clear();
            _lightsWindow?.Hide();
            _snowmanWindow?.Hide();
            _auroraWindow?.Hide();
            _festiveFrame.Stop();
            return;
        }
        if ((_lightsWanted || _snowmanWanted || _treesWanted || _auroraWanted || _doomRunesWanted
            || !_lights.IsGone || !_snowman.IsAway || !_aurora.IsGone || _doomRunesLayer.Visibility == Visibility.Visible || _taskbarFestive.IsActive)
            && !_festiveFrame.IsEnabled)
        {
            _festiveClock.Restart();
            _festivePointer = null;
            _festiveFrame.Start();
        }
        // Other topmost windows can come between; keep these under the pod.
        var pod = new WindowInteropHelper(this).Handle;
        foreach (var w in new[] { _lightsWindow, _snowmanWindow, _skyWindow, _auroraWindow })
            if (w is { IsVisible: true }) w.PlaceBelow(pod);
    }

    private FestiveOverlayWindow Overlay(ref FestiveOverlayWindow? window, string title, FrameworkElement layer, Rect area)
    {
        window ??= new FestiveOverlayWindow(title, layer);
        window.Place(area);
        if (!window.IsVisible)
        {
            window.Show();
            window.PlaceBelow(new WindowInteropHelper(this).Handle);
        }
        return window;
    }

    private void FestiveFrame()
    {
        double dt = Math.Min(.12, _festiveClock.Elapsed.TotalSeconds);
        _festiveClock.Restart();
        if (_festiveDisposed || dt <= 0) return;
        var area = _workArea;
        int width = (int)Math.Round(area.Width);

        // The pointer in the work area's DIPs, and how fast it's moving.
        Point? at = FestivePointer(area);
        Vector v = at is Point p && _festivePointer is Point q ? (p - q) / dt : default;
        _festivePointer = at;

        if (_auroraWanted || !_aurora.IsGone)
        {
            _aurora.Resize(width);
            Overlay(ref _auroraWindow, "pod aurora", _auroraLayer, new Rect(area.Left, area.Top, area.Width, AuroraModel.StripHeight));
            if (_aurora.Step(dt, _auroraWanted, at is Point ap ? (ap.X, ap.Y) : null, !PodMotion.Decorative)) _auroraLayer.Refresh();
        }
        else if (_auroraWindow is { IsVisible: true }) _auroraWindow.Hide();

        if (_doomRunesWanted || _doomRunesLayer.Visibility == Visibility.Visible)
        {
            double sLeft = System.Windows.Controls.Canvas.GetLeft(ShellBorder);
            double sWidth = ShellBorder.Width;
            if (!double.IsNaN(sLeft) && !double.IsNaN(sWidth))
            {
                bool podNear = at is Point rp && rp.X >= Left - area.Left + sLeft - 30 && rp.X <= Left - area.Left + sLeft + sWidth + 30 && rp.Y < PodVisualSpec.ShellHeight + 28;
                _doomRunesLayer.Update(dt, _doomRunesWanted, sLeft, sWidth, podNear, !PodMotion.Decorative);
            }
        }

        if (_lightsWanted || !_lights.IsGone)
        {
            _lights.Resize(width);
            Overlay(ref _lightsWindow, "pod lights", _lightsLayer, new Rect(area.Left, area.Top, area.Width, LightString.StripHeight));
            var now = FestiveNow();
            double alight = _newYearPreviewAt > now ? Math.Clamp((_newYearPreviewAt - now).TotalSeconds / (NewYearPreviewSeconds - 3), 0, 1)
                : SettingsService.Instance.Festive.IsOnAt(now) ? FestiveRules.Countdown(now) ?? 1 : 1;
            if (_lights.Step(dt, _lightsWanted, at is Point l ? (l.X, l.Y, v.X) : null, alight, !PodMotion.Decorative)) _lightsLayer.InvalidateVisual();
        }
        else if (_lightsWindow is { IsVisible: true }) _lightsWindow.Hide();

        bool bottomNeeded = _snowmanWanted || !_snowman.IsAway || _treesWanted || _taskbarFestive.IsActive;
        if (bottomNeeded)
        {
            _snowman.Resize(width);
            _taskbarFestive.Resize(width);
            _taskbarFestiveLayer.Calm = !PodMotion.Decorative;
            Overlay(ref _snowmanWindow, "pod snowman", _bottomFestiveRoot, new Rect(area.Left, area.Bottom - SnowmanModel.StripHeight, area.Width, SnowmanModel.StripHeight));
            var bottomPtr = at is Point m ? (m.X, area.Height - m.Y, v.X, -v.Y) : ((double, double, double, double)?)null;
            if (_snowman.Step(dt, _snowmanWanted, bottomPtr, FestivePreviewing)) _snowmanLayer.InvalidateVisual();
            if (_taskbarFestive.Step(dt, _treesWanted, bottomPtr, FestivePreviewing)) _taskbarFestiveLayer.InvalidateVisual();
            if (_driftTouched && !_snowRendering) _snowWindow?.InvalidateVisual();
            _driftTouched = false;
        }
        else if (_snowmanWindow is { IsVisible: true }) _snowmanWindow.Hide();

        // Smooth while something moves or the pointer might touch it; otherwise ten times a second will do.
        bool close = at is Point c && (c.Y < LightString.StripHeight + 60 || c.Y > area.Height - SnowmanModel.StripHeight - 60);
        int ms = _auroraWanted || !_aurora.IsGone ? 40 : (close || _lights.IsMoving || _snowman.IsMoving || _taskbarFestive.IsMoving ? 33 : 100);
        var pace = TimeSpan.FromMilliseconds(ms);
        if (_festiveFrame.Interval != pace) _festiveFrame.Interval = pace;

        if (!_lightsWanted && !_snowmanWanted && !_treesWanted && !_auroraWanted && !_doomRunesWanted
            && _lights.IsGone && _snowman.IsAway && _aurora.IsGone && _doomRunesLayer.Visibility != Visibility.Visible && !_taskbarFestive.IsActive)
        {
            _festiveFrame.Stop();
            _lightsWindow?.Hide();
            _snowmanWindow?.Hide();
            _auroraWindow?.Hide();
        }
    }

    private Point? FestivePointer(Rect area)
    {
        if (!GetCursorPos(out var pt)) return null;
        var target = PresentationSource.FromVisual(this)?.CompositionTarget;
        if (target == null) return null;
        Point d = target.TransformFromDevice.Transform(new Point(pt.X, pt.Y));
        return new Point(d.X - area.Left, d.Y - area.Top);
    }

    // ---- The sky ----
    private void FlySanta()
    {
        _sky.Resize((int)_workArea.Width, (int)_workArea.Height);
        _sky.FlySanta();
        StartSky();
    }

    private void StartFireworks(int year)
    {
        _sky.Resize((int)_workArea.Width, (int)_workArea.Height);
        _sky.StartFireworks(SkyLayer.YearPoints(year, _sky.Width, _sky.Height));
        StartSky();
    }

    private void StartSky()
    {
        _skyLayer.Refresh();
        Overlay(ref _skyWindow, "pod sky", _skyLayer, _workArea);
        if (_skyRendering) return;
        _skyRendering = true;
        _skyClock.Restart();
        CompositionTarget.Rendering += OnSkyFrame;
    }

    private void OnSkyFrame(object? sender, EventArgs e)
    {
        double dt = _skyClock.Elapsed.TotalSeconds;
        if (dt <= 0) return;
        _skyClock.Restart();
        var at = FestivePointer(_workArea);
        _sky.Step(dt, at is Point p ? (p.X, p.Y) : null);
        _skyLayer.Refresh();
        if (_sky.IsIdle) StopSky();
    }

    private void StopSky()
    {
        if (_skyRendering)
        {
            _skyRendering = false;
            CompositionTarget.Rendering -= OnSkyFrame;
        }
        _sky.Clear();
        if (_skyWindow is { IsVisible: true }) _skyWindow.Hide();
    }

    private void DisposeFestive()
    {
        if (_festiveDisposed) return;
        _festiveDisposed = true;
        _festiveWatch.Stop();
        _festiveFrame.Stop();
        SettingsService.Instance.PropertyChanged -= FestiveSettingsChanged;
        StopSky();
        _auroraWindow?.Close();
        _auroraWindow = null;
        _lightsWindow?.Close();
        _lightsWindow = null;
        _snowmanWindow?.Close();
        _snowmanWindow = null;
        _skyWindow?.Close();
        _skyWindow = null;
    }
}
