using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls.EdgeLight;
using AgyPet.Modules.Minis;
using AgyPet.Native;
using AgyPet.Utils;
using AgyPet.Views;

namespace AgyPet;

// Settings → Edge light: a soft light around the pod's display, on while the camera is in use or always
// (docs/edge-light-plan.md).
public partial class MainWindow
{
    // How long the light stays after the camera stops, so apps that reopen the camera don't make it blink.
    private static readonly TimeSpan EdgeLightCameraGrace = TimeSpan.FromSeconds(3);

    private readonly DispatcherTimer _edgeLightWatch = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _edgeLightPointer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch _edgeLightPointerClock = new();
    private EdgeLightOverlayWindow? _edgeLightWindow;
    private DeviceWatch? _edgeLightCamera; // only while the camera decides
    private bool _edgeLightDisposed, _edgeLightCameraSeen, _edgeLightTriggered;
    private bool? _edgeLightManual;
    private DateTime _edgeLightPreviewUntil = DateTime.MinValue, _edgeLightCameraOffAt = DateTime.MinValue;

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);

    public bool IsEdgeLightShowing => _edgeLightWindow?.IsShowingLight == true;
    public EdgeLightOverlayWindow? EdgeLightWindow => _edgeLightWindow;
    // For tests: pretend the camera is on (true), off (false), or ask Windows (null).
    public bool? EdgeLightCameraOverride { get; set; }

    private void InitializeEdgeLight()
    {
        _edgeLightWatch.Tick += (_, _) => EdgeLightTick();
        _edgeLightPointer.Tick += (_, _) => EdgeLightPointerTick();
        SettingsService.Instance.PropertyChanged += EdgeLightSettingsChanged;
        UserActivity.Instance.SessionChanged += EdgeLightSessionChanged;
        Closed += (_, _) => DisposeEdgeLight();
        EdgeLightTick();
    }

    private void EdgeLightSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(SettingsService.EdgeLight) or nameof(SettingsService.CurrentConfig) or null or "")) return;
        Dispatcher.BeginInvoke(() => { if (!_edgeLightDisposed) EdgeLightTick(); });
    }

    private void EdgeLightSessionChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(() => { if (!_edgeLightDisposed) EdgeLightTick(); });

    // Settings → Edge light → Preview, and while you change its settings: shows the light for a while.
    public void PreviewEdgeLight(TimeSpan duration)
    {
        var until = DateTime.Now + duration;
        if (until > _edgeLightPreviewUntil) _edgeLightPreviewUntil = until;
        EdgeLightTick();
    }

    // The tray menu's Edge light item: turns the light on or off now, whatever the settings say, until the
    // camera or the setting changes.
    public void ToggleEdgeLight()
    {
        _edgeLightPreviewUntil = DateTime.MinValue;
        _edgeLightManual = !IsEdgeLightShowing;
        EdgeLightTick();
    }

    private bool EdgeLightCameraOn(EdgeLightMode mode)
    {
        if (mode != EdgeLightMode.WithCamera) { _edgeLightCameraSeen = false; return false; }
        bool on = EdgeLightCameraOverride ?? _edgeLightCamera?.IsCameraOn == true;
        if (on) { _edgeLightCameraSeen = true; return true; }
        if (_edgeLightCameraSeen) { _edgeLightCameraSeen = false; _edgeLightCameraOffAt = DateTime.Now; }
        return DateTime.Now - _edgeLightCameraOffAt < EdgeLightCameraGrace;
    }

    private void EdgeLightTick()
    {
        if (_edgeLightDisposed) return;
        // Not even the camera is checked during a pause, and a light turned on by hand doesn't come back after it.
        if (_paused) _edgeLightManual = null;
        var s = SettingsService.Instance.EdgeLight;
        bool previewing = DateTime.Now < _edgeLightPreviewUntil;
        if (!_paused && s.Mode == EdgeLightMode.WithCamera && EdgeLightCameraOverride == null) _edgeLightCamera ??= new DeviceWatch(mic: false, camera: true, _ => { });
        else { _edgeLightCamera?.Dispose(); _edgeLightCamera = null; }
        bool triggered = !_paused && EdgeLightRules.Triggered(s.Mode, EdgeLightCameraOn(s.Mode));
        // A tray toggle lasts until what the settings ask for changes.
        if (triggered != _edgeLightTriggered) { _edgeLightTriggered = triggered; _edgeLightManual = null; }
        bool show = !_paused && EdgeLightRules.ShouldShow(triggered, _edgeLightManual, previewing, UserActivity.Instance.IsLocked);

        if (show) ShowEdgeLight(s);
        else _edgeLightWindow?.HideLight(EdgeLightAnimates && !_paused);

        // Watch the camera while it can turn the light on; otherwise only while something is showing.
        bool watch = !_paused && (show || previewing || s.Mode != EdgeLightMode.Off || _edgeLightManual != null);
        if (watch && !_edgeLightWatch.IsEnabled) _edgeLightWatch.Start();
        else if (!watch) _edgeLightWatch.Stop();
        if (!show) _edgeLightPointer.Stop();
        (MiniRegistry.Get(EdgeLightMini.Id) as EdgeLightMini)?.SetLightOn(show);
    }

    private static bool EdgeLightAnimates => SettingsService.Instance.CurrentConfig.AnimationMode != AnimationMode.Off;

    private void ShowEdgeLight(EdgeLightSettings s)
    {
        if (_edgeLightWindow == null)
        {
            _edgeLightWindow = new EdgeLightOverlayWindow();
            _edgeLightWindow.Closed += (_, _) => { _edgeLightWindow = null; _edgeLightPointer.Stop(); };
        }
        _edgeLightWindow.Apply(EdgeLightArea(), s, EdgeLightAnimates);
        _edgeLightWindow.ShowLight(EdgeLightAnimates);
        // Other topmost windows can come between; keep the light under the pod.
        _edgeLightWindow.PlaceBelow(new WindowInteropHelper(this).Handle);
        if (s.DodgePointer || _edgeLightWindow.Dodge > 0)
        {
            if (!_edgeLightPointer.IsEnabled) { _edgeLightPointerClock.Restart(); _edgeLightPointer.Start(); }
        }
        else _edgeLightPointer.Stop();
    }

    private void EdgeLightPointerTick()
    {
        double dt = Math.Min(.1, _edgeLightPointerClock.Elapsed.TotalSeconds);
        _edgeLightPointerClock.Restart();
        if (_edgeLightWindow == null || !GetCursorPos(out var pt)) return;
        bool moving = _edgeLightWindow.UpdatePointer(new Point(pt.X, pt.Y), SettingsService.Instance.EdgeLight.DodgePointer, dt, EdgeLightAnimates);
        // Smooth while fading; a slower poll is plenty for noticing the pointer arrive.
        var interval = TimeSpan.FromMilliseconds(moving ? 16 : 33);
        if (_edgeLightPointer.Interval != interval) _edgeLightPointer.Interval = interval;
        if (!_edgeLightWindow.IsShowingLight && !moving) _edgeLightPointer.Stop();
    }

    // The pod's display: its work area, or the whole display while a full-screen app (often the call itself)
    // covers the taskbar.
    private Rect EdgeLightArea()
    {
        if (!FullscreenState.IsActive()) return _workArea;
        var target = PresentationSource.FromVisual(this)?.CompositionTarget;
        if (target == null) return _workArea;
        Point device = target.TransformToDevice.Transform(new Point(_workArea.Left + _workArea.Width / 2, _workArea.Top + _workArea.Height / 2));
        IntPtr monitor = MonitorFromPoint(new POINT { X = (int)Math.Round(device.X), Y = (int)Math.Round(device.Y) }, MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref mi)) return _workArea;
        var fromDevice = target.TransformFromDevice;
        return new Rect(fromDevice.Transform(new Point(mi.rcMonitor.Left, mi.rcMonitor.Top)),
            fromDevice.Transform(new Point(mi.rcMonitor.Right, mi.rcMonitor.Bottom)));
    }

    private void DisposeEdgeLight()
    {
        if (_edgeLightDisposed) return;
        _edgeLightDisposed = true;
        _edgeLightWatch.Stop();
        _edgeLightPointer.Stop();
        _edgeLightCamera?.Dispose();
        SettingsService.Instance.PropertyChanged -= EdgeLightSettingsChanged;
        UserActivity.Instance.SessionChanged -= EdgeLightSessionChanged;
        _edgeLightWindow?.Close();
        _edgeLightWindow = null;
    }
}
