using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Controls.Snow;
using AgyPet.Utils;
using AgyPet.Views;

namespace AgyPet;

// Settings → Festive → Snow: decides when it snows and feeds the shell's position to the simulation (docs/snow-plan.md).
public partial class MainWindow
{
    private readonly SnowSimulation _snow = new();
    private readonly DispatcherTimer _snowWatch = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Stopwatch _snowClock = new();
    private SnowOverlayWindow? _snowWindow;
    private bool _snowRendering, _snowDisposed;
    private DateTime _snowPreviewUntil = DateTime.MinValue;
    private double _snowZClock;

    public SnowSimulation Snow => _snow;
    public bool IsSnowRendering => _snowRendering;

    private void InitializeSnow()
    {
        _snowWatch.Tick += (_, _) => SnowWatchTick();
        SettingsService.Instance.PropertyChanged += SnowSettingsChanged;
        Closed += (_, _) => DisposeSnow();
        _snowWatch.Start();
    }

    private void SnowSettingsChanged(object? sender, PropertyChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() => { if (!_snowDisposed) SnowWatchTick(); });

    // Settings → Festive → Preview: snow falls for a while whatever the date or the pod is doing.
    public void PreviewSnow(TimeSpan duration)
    {
        _snowPreviewUntil = DateTime.Now + duration;
        SnowWatchTick();
    }

    private bool SnowPreviewing => DateTime.Now < _snowPreviewUntil;

    private bool SnowEnabled =>
        (SettingsService.Instance.Snow.IsOnAt(DateTime.Now) || SnowPreviewing)
        && SettingsService.Instance.CurrentConfig.AnimationMode != AnimationMode.Off;

    // Never over a full-screen app or game, or on the lock screen.
    private bool SnowBlocked => _aodFullscreen || UserActivity.Instance.IsLocked;

    // The pod is active: showing at least one normal card in its shell, not the drawer or the always-on display.
    public bool IsPodActiveForSnow =>
        IsVisible && !IsPodHidden()
        && ShellBorder.Visibility == Visibility.Visible
        && ShellBorder.Width > PodVisualSpec.ShellWidthCollapsedIdle + .5
        && !_launcher.IsOpen && !_aodOverCards && _aodProgress <= .001;

    private bool SnowFalling => SnowEnabled && !SnowBlocked && (IsPodActiveForSnow || SnowPreviewing);

    private void SnowWatchTick()
    {
        if (_snowDisposed) return;
        bool enabled = SnowEnabled;
        // Out of season the date only needs checking now and then.
        _snowWatch.Interval = enabled ? TimeSpan.FromMilliseconds(250) : TimeSpan.FromSeconds(30);
        if (!enabled || SnowBlocked) { StopSnow(clear: true); return; }
        if (SnowFalling || !_snow.IsIdle) StartSnowRendering();
    }

    private void StartSnowRendering()
    {
        if (_snowRendering) return;
        if (_snowWindow == null)
        {
            _snowWindow = new SnowOverlayWindow();
            _snowWindow.Layer.Simulation = _snow;
            _snowWindow.Closed += (_, _) => { _snowWindow = null; StopSnowFrames(); };
        }
        _snowWindow.Place(_workArea);
        _snow.Resize((int)Math.Round(_workArea.Width), (int)Math.Round(_workArea.Height));
        if (!_snowWindow.IsVisible) _snowWindow.Show();
        _snowWindow.PlaceBelow(new WindowInteropHelper(this).Handle);
        _snowRendering = true;
        _snowClock.Restart();
        CompositionTarget.Rendering += OnSnowFrame;
    }

    private void StopSnowFrames()
    {
        if (!_snowRendering) return;
        _snowRendering = false;
        CompositionTarget.Rendering -= OnSnowFrame;
    }

    private void StopSnow(bool clear)
    {
        StopSnowFrames();
        if (clear) _snow.Clear();
        if (_snowWindow is { IsVisible: true })
        {
            _snowWindow.Layer.InvalidateVisual();
            _snowWindow.Hide();
        }
    }

    private void OnSnowFrame(object? sender, EventArgs e)
    {
        double dt = _snowClock.Elapsed.TotalSeconds;
        _snowClock.Restart();
        if (_snowWindow == null || _snowDisposed) { StopSnowFrames(); return; }
        if (!SnowEnabled || SnowBlocked) { StopSnow(clear: true); return; }

        var area = _workArea;
        _snowWindow.Place(area);
        _snow.Resize((int)Math.Round(area.Width), (int)Math.Round(area.Height));

        var s = SettingsService.Instance.Snow;
        bool falling = SnowFalling;
        var options = new SnowOptions(s.Density, s.SpeedFactor, s.Coverage == SnowCoverage.WholeScreen, s.SettleOnPod, falling);
        _snow.Step(dt, IsPodActiveForSnow ? ShellSurface(area) : null, options);
        _snowWindow.Layer.InvalidateVisual();

        // Other topmost windows can come between; put the snow back under the pod now and then.
        _snowZClock += dt;
        if (_snowZClock > 2) { _snowZClock = 0; _snowWindow.PlaceBelow(new WindowInteropHelper(this).Handle); }

        if (!falling && _snow.IsIdle) StopSnow(clear: false);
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

    private void DisposeSnow()
    {
        if (_snowDisposed) return;
        _snowDisposed = true;
        _snowWatch.Stop();
        SettingsService.Instance.PropertyChanged -= SnowSettingsChanged;
        StopSnowFrames();
        _snowWindow?.Close();
        _snowWindow = null;
    }
}
