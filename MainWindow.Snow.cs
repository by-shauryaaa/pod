using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Controls.Snow;
using AgyPet.Modules;
using AgyPet.Modules.Pomodoro;
using AgyPet.Utils;
using AgyPet.Views;

namespace AgyPet;

// Settings → Festive → Snow: decides when it snows and feeds the shell's position to the simulation (docs/snow-plan.md).
public partial class MainWindow
{
    private readonly SnowSimulation _snow = new();
    private readonly DispatcherTimer _snowWatch = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _snowFrame = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(1000.0 / 24.0) };
    private readonly Stopwatch _snowClock = new();
    private SnowOverlayWindow? _snowWindow;
    private bool _snowRendering, _snowDisposed, _snowFadingOut;
    private DateTime _snowPreviewUntil = DateTime.MinValue;
    private double _snowZClock;
    private double _snowFadeOpacity = 1.0;

    private readonly FrostModel _frost = new();
    private readonly FrostLayer _frostLayer = new();
    private readonly Stopwatch _frostClock = new();
    private double _frostShown;
    private bool _frostCardOpen;
    private Point? _frostPointer;

    public SnowSimulation Snow => _snow;
    public bool IsSnowRendering => _snowRendering;
    internal SnowOverlayWindow? SnowOverlay => _snowWindow;
    // For tests: how the overlay is made, so a GPU failure can be simulated.
    internal Func<SnowOverlayWindow> CreateSnowOverlay { get; set; } = () => new SnowOverlayWindow();
    // The overlay couldn't draw (no usable GPU or DirectComposition): no snow until pod restarts.
    public bool SnowUnavailable { get; private set; }
    internal string SnowErrorLogPath { get; set; } =
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "agPod", "snow-error.log");
    public FrostModel Frost => _frost;
    public FrostLayer FrostLayer => _frostLayer;

    private void InitializeSnow()
    {
        _snowWatch.Tick += (_, _) => SnowWatchTick();
        _snowFrame.Tick += OnSnowFrame;
        SettingsService.Instance.PropertyChanged += SnowSettingsChanged;
        Closed += (_, _) => DisposeSnow();
        Panel.SetZIndex(_frostLayer, 1);
        PodCanvas.Children.Add(_frostLayer);
        _frostClock.Start();
        _snowWatch.Start();
    }

    private void SnowSettingsChanged(object? sender, PropertyChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() => { if (!_snowDisposed) { EvaluateAod(); SnowWatchTick(); } });

    // Settings → Festive → Preview: snow falls for a while whatever the date or the pod is doing.
    public void PreviewSnow(TimeSpan duration)
    {
        _snowPreviewUntil = DateTime.Now + duration;
        SnowWatchTick();
    }

    private bool SnowPreviewing => DateTime.Now < _snowPreviewUntil;

    private bool SnowEnabled =>
        _activeCinema == AgyPet.Controls.Festive.CinemaTheme.Christmas
        && (SettingsService.Instance.Snow.IsOnAt(DateTime.Now) || SnowPreviewing)
        && SettingsService.Instance.CurrentConfig.AnimationMode != AnimationMode.Off
        && !SnowUnavailable;

    private bool SpiceAllowed =>
        SettingsService.Instance.CurrentConfig.AnimationMode != AnimationMode.Off
        && !SnowUnavailable && !SnowBlocked;

    // Never over a full-screen app or game, on the lock screen, or while the pod is paused.
    private bool SnowBlocked => _paused || _aodFullscreen || UserActivity.Instance.IsLocked;

    private bool SnowBatteryBlocked =>
        !SnowPreviewing
        && !SettingsService.Instance.Snow.OnBattery
        && AgyPet.Native.BatteryStatus.IsPowerThrottled();

    // The pod is active: showing at least one normal card in its shell, not the drawer or the always-on display.
    public bool IsPodActiveForSnow =>
        IsVisible && !IsPodHidden()
        && ShellBorder.Visibility == Visibility.Visible
        && ShellBorder.Width > PodVisualSpec.ShellWidthCollapsedIdle + .5
        && !_launcher.IsOpen && !_aodOverCards && _aodProgress <= .001;

    private bool SnowFalling => SnowEnabled && !SnowBlocked && !SnowBatteryBlocked && (IsPodActiveForSnow || SnowPreviewing);

    private void PauseSnow(bool paused)
    {
        SnowWatchTick();
        if (paused) _snowWatch.Stop();
        else if (!_snowDisposed) _snowWatch.Start();
    }

    private void SnowWatchTick()
    {
        if (_snowDisposed) return;
        bool enabled = SnowEnabled;
        bool spiceActive = (_spiceWanted || !_spiceStorm.IsGone) && SpiceAllowed;
        // Out of season the date only needs checking now and then.
        _snowWatch.Interval = enabled || spiceActive ? TimeSpan.FromMilliseconds(250) : TimeSpan.FromSeconds(30);
        if ((!enabled && !spiceActive) || SnowBlocked)
        {
            _spiceStorm.Clear();
            StopSnow(clear: true);
            TickFrost();
            return;
        }
        if (spiceActive)
        {
            if (!_snow.IsIdle) _snow.Clear();
            TickFrost();
            StartSnowRendering();
            return;
        }
        if (SnowBatteryBlocked)
        {
            if (_snowWindow is { IsVisible: true } && !_snow.IsIdle)
            {
                _snowFadingOut = true;
                StartSnowRendering();
            }
            else
            {
                StopSnow(clear: true);
                TickFrost();
            }
            return;
        }
        if (_snowFadingOut)
        {
            _snowFadingOut = false;
            _snowFadeOpacity = 1.0;
            if (_snowWindow != null) _snowWindow.Opacity = 1.0;
        }
        if (SnowFalling || !_snow.IsStill) StartSnowRendering();
        else if (!_snowRendering)
        {
            TickFrost();
            if (!_snow.IsIdle) MeltSlowly();
        }
    }

    // Only the taskbar's snow is left: a redraw a second is plenty while it melts.
    private void MeltSlowly()
    {
        if (_snowWindow == null) return;
        if (_snowWindow.Failed) { DisableSnow(_snowWindow.FailureReason); return; }
        double dt = _snowClock.Elapsed.TotalSeconds;
        if (dt < 1) return;
        _snowClock.Restart();
        _snowWindow.Place(_workArea);
        _snow.Resize((int)Math.Round(_workArea.Width), (int)Math.Round(_workArea.Height));
        _snow.Melt(dt, SettingsService.Instance.Snow.SettleOnTaskbar);
        _snowWindow.InvalidateVisual();
        _snowWindow.PlaceBelow(new WindowInteropHelper(this).Handle);
        if (_snow.IsIdle) StopSnow(clear: false);
    }

    private void StartSnowRendering()
    {
        if (_snowRendering) return;
        ShowSnowWindow();
        if (_snowWindow == null) return;
        _snowRendering = true;
        _snowClock.Restart();
        _snowFrame.Start();
    }

    private void ShowSnowWindow()
    {
        if (_snowWindow == null)
        {
            try { _snowWindow = CreateSnowOverlay(); }
            catch (Exception ex)
            {
                DisableSnow(ex);
                return;
            }
            _snowWindow.Simulation = _snow;
            _snowWindow.SpiceStorm = _spiceStorm;
            _snowWindow.Closed += (_, _) => { _snowWindow = null; StopSnowFrames(); };
        }
        _snowWindow.Place(_workArea);
        _snow.Resize((int)Math.Round(_workArea.Width), (int)Math.Round(_workArea.Height));
        if (_snowWindow.IsVisible) return;
        _snowWindow.Show();
        _snowWindow.PlaceBelow(new WindowInteropHelper(this).Handle);
        if (!_snowRendering) _snowClock.Restart();
    }

    private void StopSnowFrames()
    {
        if (!_snowRendering) return;
        _snowRendering = false;
        _snowFrame.Stop();
    }

    private void StopSnow(bool clear)
    {
        StopSnowFrames();
        _snowFadingOut = false;
        _snowFadeOpacity = 1.0;
        if (_snowWindow != null) _snowWindow.Opacity = 1.0;
        if (clear) { _snow.Clear(); _spiceStorm.Clear(); }
        if (_snowWindow is { IsVisible: true })
        {
            _snowWindow.InvalidateVisual();
            _snowWindow.Hide();
        }
    }

    private void OnSnowFrame(object? sender, EventArgs e)
    {
        double dt = _snowClock.Elapsed.TotalSeconds;
        _snowClock.Restart();
        if (_snowWindow == null || _snowDisposed) { StopSnowFrames(); return; }
        if (_snowWindow.Failed) { DisableSnow(_snowWindow.FailureReason); return; }
        bool spiceActive = (_spiceWanted || !_spiceStorm.IsGone) && SpiceAllowed;
        if ((!SnowEnabled && !spiceActive) || SnowBlocked) { StopSnow(clear: true); return; }
        if (!spiceActive && SnowBatteryBlocked) _snowFadingOut = true;
        if (_snowFadingOut)
        {
            _snowFadeOpacity = Math.Max(0, _snowFadeOpacity - Math.Min(dt, 0.25) / 0.5);
            _snowWindow.Opacity = _snowFadeOpacity;
            _snowWindow.InvalidateVisual();
            if (_snowFadeOpacity <= 0) StopSnow(clear: true);
            return;
        }

        var area = _workArea;
        _snowWindow.Place(area);
        int w = (int)Math.Round(area.Width), h = (int)Math.Round(area.Height);
        _snow.Resize(w, h);
        _spiceStorm.Resize(w, h);

        if (spiceActive)
        {
            if (!_snow.IsIdle) _snow.Clear();
            TickFrost();
            _spiceStorm.Step(dt, _spiceWanted);
            _snowWindow.InvalidateVisual();
            _snowZClock += dt;
            if (_snowZClock > 2) { _snowZClock = 0; _snowWindow.PlaceBelow(new WindowInteropHelper(this).Handle); }
            if (!_spiceWanted && _spiceStorm.IsGone) StopSnow(clear: false);
            return;
        }

        var s = SettingsService.Instance.Snow;
        bool falling = SnowFalling;
        TickFrost();
        var options = new SnowOptions(s.Density, s.SpeedFactor, s.Coverage == SnowCoverage.WholeScreen, s.SettleOnPod, falling,
            s.SettleOnTaskbar, s.FrostPod ? _frost.Ice : 0, SnowPreviewing ? 1 : SnowSimulation.IcicleGrowth);
        var surface = IsPodActiveForSnow ? ShellSurface(area) : null;
        // SnowSimulation.Step clamps each step to 0.05 s; substep so 24 fps jitter never loses time.
        double remaining = Math.Min(dt, 0.25);
        while (remaining > 0)
        {
            double stepDt = Math.Min(remaining, 0.05);
            _snow.Step(stepDt, surface, options);
            remaining -= stepDt;
        }
        _snowWindow.InvalidateVisual();

        // Other topmost windows can come between; put the snow back under the pod now and then.
        _snowZClock += dt;
        if (_snowZClock > 2) { _snowZClock = 0; _snowWindow.PlaceBelow(new WindowInteropHelper(this).Handle); }

        if (falling) return;
        if (_snow.IsIdle && _spiceStorm.IsGone) StopSnow(clear: false);
        else if (_snow.IsStill && _frostShown <= 0 && _spiceStorm.IsGone) StopSnowFrames();
    }

    // Freezes or thaws the pod by however long it's been, and redraws its frost.
    private void TickFrost()
    {
        double dt = _frostClock.Elapsed.TotalSeconds;
        _frostClock.Restart();
        if (!SnowEnabled || !SettingsService.Instance.Snow.FrostPod)
        {
            _frost.Reset();
            _frostShown = 0;
            if (_frostLayer.Visibility == Visibility.Visible) _frostLayer.Clear();
            return;
        }

        bool active = IsPodActiveForSnow && !SnowBlocked;
        bool approval = _cards.Any(c => c.Visibility == Visibility.Visible && c.Applied.HoldsPointerCriticalUi);
        var pomodoro = ModuleRegistry.Modules.OfType<PomodoroModule>().FirstOrDefault(m => m.IsEnabled);
        _frost.Step(Math.Min(dt, 60), active, approval, pomodoro == null ? null : FrostModel.TimerLevel(pomodoro.State, pomodoro.Services.Now()), SnowPreviewing);

        // The drawer, the always-on display and the idle dot show none, however frozen the pod is.
        double frame = Math.Min(dt, .1);
        _frostShown = Math.Clamp(_frostShown + (active ? frame : -frame) / .4, 0, 1);

        // Opening a card shakes the icicles loose and clears the frost over it.
        bool open = active && _cards.Any(c => c.Visibility == Visibility.Visible && c.Applied.Visibility == CardVisibility.Expanded);
        if (open && !_frostCardOpen) _snow.SnapIcicles();
        _frostCardOpen = open;

        double left = Canvas.GetLeft(ShellBorder), width = ShellBorder.Width;
        if (double.IsNaN(left) || double.IsNaN(width)) return;
        Canvas.SetLeft(_frostLayer, left);
        if (open)
            foreach (var card in _cards.Where(c => c.Visibility == Visibility.Visible && c.Applied.Visibility == CardVisibility.Expanded))
                _frostLayer.ClearColumns(Canvas.GetLeft(card) - left - 2, Canvas.GetLeft(card) - left + card.Width + 2, frame / .25);
        WipeFrost(active);
        _frostLayer.Opacity = _frostShown;
        _frostLayer.Update(dt, _frostShown > 0 ? _frost.Level : 0, width);
    }

    private void WipeFrost(bool active)
    {
        Point? at = null;
        if (active && _frost.Level > 0 && GetCursorPos(out var pt) && PresentationSource.FromVisual(ShellBorder) != null)
        {
            Point p = ShellBorder.PointFromScreen(new Point(pt.X, pt.Y));
            if (p.X >= 0 && p.X <= ShellBorder.Width && p.Y >= 0 && p.Y <= PodVisualSpec.ShellHeight) at = p;
        }
        if (at is Point now) _frostLayer.Wipe(_frostPointer ?? now, now);
        _frostPointer = at;
    }

    // The shell's rectangle in the overlay's coordinates.
    private SnowSurface? ShellSurface(Rect area)
    {
        if (ShellBorder.Visibility != Visibility.Visible || ShellBorder.Width <= 0 || double.IsNaN(ShellBorder.Width)) return null;
        Point p;
        try { p = ShellBorder.TranslatePoint(new Point(0, 0), this); }
        catch (InvalidOperationException) { return null; }
        double height = ShellBorder.ActualHeight > 0 ? ShellBorder.ActualHeight : PodVisualSpec.ShellHeight;
        return new SnowSurface(Left + p.X - area.Left, Top + p.Y - area.Top, ShellBorder.Width, height);
    }

    // Turns snow off for this run instead of crashing, and notes why in snow-error.log.
    private void DisableSnow(Exception? reason)
    {
        SnowUnavailable = true;
        StopSnowFrames();
        _snow.Clear();
        var window = _snowWindow;
        _snowWindow = null;
        try { window?.Close(); } catch (Exception) { }
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(SnowErrorLogPath)!);
            System.IO.File.WriteAllText(SnowErrorLogPath,
                $"{DateTime.Now:o} Snow turned off: the overlay couldn't draw.{Environment.NewLine}{reason}");
        }
        catch (Exception) { }
    }

    private void DisposeSnow()
    {
        if (_snowDisposed) return;
        _snowDisposed = true;
        _snowWatch.Stop();
        _snowFrame.Stop();
        SettingsService.Instance.PropertyChanged -= SnowSettingsChanged;
        StopSnowFrames();
        _snowWindow?.Close();
        _snowWindow = null;
    }
}
