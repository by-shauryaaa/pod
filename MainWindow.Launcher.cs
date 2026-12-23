using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AgyPet.Controls;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.State;

namespace AgyPet;

public partial class MainWindow
{
    private readonly PodLauncherController _launcher = new();
    private readonly PodLauncherView _launcherView = new() { Visibility = Visibility.Collapsed };
    private readonly DispatcherTimer _launcherRevealTimer = new() { Interval = TimeSpan.FromMilliseconds(PodVisualSpec.LauncherRevealDelayMs) };
    private readonly DispatcherTimer _launcherPointerTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly Stopwatch _launcherOutsideClock = new();
    private readonly Stopwatch _launcherRadiusClock = new();
    private readonly Stopwatch _launcherOpenClock = new();
    private bool _launcherPointerEntered;
    private readonly List<IModule> _launcherSubscriptions = new();
    private PodLauncherCorner _pendingCorner;
    private CornerRadius _launcherStartRadius = PodVisualSpec.ShellCorners;
    private CornerRadius _launcherTargetRadius = PodVisualSpec.ShellCorners;
    private bool _launcherCornerPressed;
    private Point _launcherPressPoint;
    private bool _launcherInitialized;
    private bool _launcherDisposed;
    private bool _launcherTooltipOpen;
    private readonly Stopwatch _launcherMorphClock = new();
    private double _launcherStartWidth, _launcherStartLeft;
    // How far the open drawer sits from its resting place, so the circle under the pointer stays under it.
    private TimeSpan? _drawerShiftStart; // In the drawer's frame time; null until the first frame.
    private bool _drawerShifting;
    private double _drawerShiftFrom, _drawerShiftTo;
    private string? _settledShape;

    public bool IsModuleDrawerOpen => _launcher.IsOpen;
    public string? SelectedDrawerModuleId => _launcher.SelectedModuleId;

    private void InitializeLauncher()
    {
        _launcherInitialized = true;
        PodCanvas.Children.Add(_launcherView);
        _launcherView.OpenRequested += SelectDrawerModule;
        _launcherView.StretchRequested += StretchDrawerModule;
        PodHost.PreviewMouseLeftButtonDown += Launcher_MouseDown;
        PodHost.PreviewMouseLeftButtonUp += Launcher_MouseUp;
        PodHost.LostMouseCapture += (_, _) => _launcherCornerPressed = false;
        PodHost.MouseLeave += (_, _) =>
        {
            if (!_launcher.IsOpen && !_launcherCornerPressed)
            {
                _pendingCorner = PodLauncherCorner.None;
                _launcherRevealTimer.Stop();
                SetLauncherCorner(PodLauncherCorner.None);
            }
        };
        PodHost.AddHandler(ToolTipService.ToolTipOpeningEvent, new ToolTipEventHandler((_, _) => _launcherTooltipOpen = true));
        PodHost.AddHandler(ToolTipService.ToolTipClosingEvent, new ToolTipEventHandler((_, _) => _launcherTooltipOpen = false));
        _launcherRevealTimer.Tick += (_, _) =>
        {
            _launcherRevealTimer.Stop();
            if (!_isDragging && CornerAt(Mouse.GetPosition(this)) == _pendingCorner) SetLauncherCorner(_pendingCorner);
        };
        _launcherPointerTimer.Tick += (_, _) => TrackLauncherPointer();
        ModuleRegistry.Modules.CollectionChanged += LauncherModulesChanged;
        SettingsService.Instance.PropertyChanged += LauncherSettingsChanged;
        SubscribeLauncherModules();
        // Test previews may remove the production Closing handler.
        Closed += (_, _) => DisposeLauncher();
    }

    private void SubscribeLauncherModules()
    {
        UnsubscribeLauncherModules();
        foreach (var module in ModuleRegistry.Modules)
        {
            module.PropertyChanged += LauncherModuleChanged;
            if (module is IPodCardModule card) card.PresentationChanged += LauncherPresentationChanged;
            if (module is Modules.Calendar.CalendarModule calendar) calendar.StatusChanged += LauncherPresentationChanged;
            if (module is Modules.Scrobbler.ScrobblerModule scrobbler) scrobbler.StatusChanged += LauncherPresentationChanged;
            _launcherSubscriptions.Add(module);
        }
        _launcher.Refresh(ModuleRegistry.Modules);
    }

    private void UnsubscribeLauncherModules()
    {
        foreach (var module in _launcherSubscriptions)
        {
            module.PropertyChanged -= LauncherModuleChanged;
            if (module is IPodCardModule card) card.PresentationChanged -= LauncherPresentationChanged;
            if (module is Modules.Calendar.CalendarModule calendar) calendar.StatusChanged -= LauncherPresentationChanged;
            if (module is Modules.Scrobbler.ScrobblerModule scrobbler) scrobbler.StatusChanged -= LauncherPresentationChanged;
        }
        _launcherSubscriptions.Clear();
    }

    private void LauncherModulesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        SubscribeLauncherModules();
        RefreshLauncherView();
    }

    private void LauncherModuleChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IModule.IsEnabled) or null or "") DispatchLauncherRefresh();
    }

    private void LauncherSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsService.EnableAntigravity) or nameof(SettingsService.CalendarActive)
            or nameof(SettingsService.Calendar) or nameof(SettingsService.PomodoroEnabled)
            or nameof(SettingsService.Pomodoro) or nameof(SettingsService.DownloadsEnabled)
            or nameof(SettingsService.Downloads) or nameof(SettingsService.ScreenshotsEnabled)
            or nameof(SettingsService.Screenshots) or nameof(SettingsService.MusicEnabled)
            or nameof(SettingsService.Music) or nameof(SettingsService.CaptivePortalEnabled)
            or nameof(SettingsService.CaptivePortal) or nameof(SettingsService.ScrobblerEnabled)
            or nameof(SettingsService.Scrobbler) or nameof(SettingsService.PrivacyMode)
            or nameof(SettingsService.PrivacyHides)) DispatchLauncherRefresh();
    }

    // Only the mod that changed redraws, so another mod's updates never disturb the open card.
    private void LauncherPresentationChanged(object? sender, EventArgs e) => DispatchLauncherRefresh((sender as IModule)?.Id);

    private void DispatchLauncherRefresh(string? moduleId = null)
    {
        if (_launcherDisposed) return;
        if (Dispatcher.CheckAccess()) RefreshLauncherView(moduleId);
        else Dispatcher.BeginInvoke(() => { if (!_launcherDisposed) RefreshLauncherView(moduleId); });
    }

    public void OpenModuleDrawer()
    {
        // Browsing replaces the pod contents, so never replace actionable approval UI.
        if (_cards.Any(c => c.Applied.HoldsPointerCriticalUi || c.Module.Presentation.HoldsPointerCriticalUi)) return;
        _launcher.Refresh(ModuleRegistry.Modules);
        _launcher.Open();
        if (!_launcher.IsOpen) return;
        _launcherPointerEntered = false;
        _launcherOpenClock.Restart();
        _launcherOutsideClock.Reset();
        _launcherPointerTimer.Start();
        BeginLauncherMorph();
        _drawerShifting = false;
        _drawerShiftTo = 0;
        _settledShape = null;
        _launcherView.Clear();
        RefreshLauncherView();
        UpdateWindowVisibility();
    }

    public void CloseModuleDrawer()
    {
        bool wasOpen = _launcher.IsOpen;
        _launcher.Close();
        _pendingCorner = PodLauncherCorner.None;
        _launcherRevealTimer.Stop();
        _launcherPointerTimer.Stop();
        _launcherOutsideClock.Reset();
        _launcherView.Visibility = Visibility.Collapsed;
        _launcherView.Clear();
        _settledShape = null;
        if (wasOpen && ShellBorder.Width > 0)
        {
            // Glide back to the centre from wherever the row's end was.
            _drawerShiftFrom = _windowLeft + Canvas.GetLeft(ShellBorder) - CenteredLeft(ShellBorder.Width);
            _drawerShiftTo = 0;
            StartDrawerShift();
        }
        SetLauncherCorner(PodLauncherCorner.None);
        if (_launcherInitialized)
        {
            var (_, width) = ComputeOffsets(c => c.Visibility == Visibility.Visible ? c.Width : 0.0);
            if (width > 0) BeginLauncherMorph();
            else
            {
                // A hidden window has no frames to animate; leave a clean starting size for tray access.
                _launcherMorphClock.Reset();
                _drawerShifting = false;
            }
            UpdateShellLayout();
            UpdateHostHeight(false);
            UpdateWindowVisibility();
        }
    }

    // Opens a mod's circle at once: a click, or resting on it.
    public void SelectDrawerModule(string moduleId)
    {
        if (!_launcher.Select(moduleId)) return;
        _launcherView.Stretch(moduleId, open: true);
        SettleDrawer();
    }

    private void StretchDrawerModule(string? moduleId)
    {
        if (!_launcher.IsOpen) return;
        _launcher.Back();
        _launcherView.Stretch(moduleId, open: false);
        SettleDrawer();
    }

    private void RefreshLauncherView(string? moduleId = null)
    {
        if (!_launcherInitialized || _launcherDisposed) return;
        _launcher.Refresh(ModuleRegistry.Modules);
        if (!_launcher.IsOpen)
        {
            if (_launcherView.Visibility == Visibility.Visible) CloseModuleDrawer();
            else if (_launcher.EnabledModules.Count == 0) SetLauncherCorner(PodLauncherCorner.None);
            return;
        }
        _launcherView.MaxOpenHeight = Math.Max(PodVisualSpec.CardHeightCollapsed, _workArea.Height - 24);
        _launcherView.ShowModules(_launcher.EnabledModules);
        _launcherView.Refresh(moduleId);
        _launcherView.Visibility = Visibility.Visible;
        SetLauncherCorner(_launcher.Corner == PodLauncherCorner.Left ? PodLauncherCorner.Left : PodLauncherCorner.Right);
        SettleDrawer();
    }

    // After the circles got new sizes: keep the pointed one in reach, make room below and start the frames.
    private void SettleDrawer()
    {
        // Content updates that don't change the row's shape leave it exactly where it is.
        string shape = string.Join('|', _launcherView.Circles.Select(c => c.Module.Id + c.TargetWidth));
        if (shape != _settledShape) { _settledShape = shape; ShiftDrawer(ShiftFor()); }
        if (_launcherView.IsAnimating || _launcherMorphClock.IsRunning || _drawerShifting) StartRendering();
        UpdateShellLayout();
        UpdateHostHeight(true);
    }

    // The row's left end stays where the plain row of circles has it, so a stretch only pushes what is to its right.
    // Two exceptions: the pod is at the screen's right edge, or the stretched circle would slip from under the pointer.
    private double ShiftFor()
    {
        double rest = CenteredLeft(_launcherView.RestWidth);
        double shift = Math.Min(0, Math.Max(_workArea.Left, _workArea.Right - RightMargin - _launcherView.TargetWidth) - rest);
        if (_launcherView.Circles.FirstOrDefault(c => c.IsMouseOver) is not { } circle) return shift;
        double left = rest + DrawerShift() + _launcherView.CurrentOffset(circle), right = left + circle.Width;
        double nextLeft = rest + shift + _launcherView.TargetOffset(circle), nextRight = nextLeft + circle.TargetWidth;
        return shift + (nextLeft > left ? left - nextLeft : nextRight < right ? right - nextRight : 0);
    }

    private void ShiftDrawer(double target)
    {
        if (Math.Abs(target - _drawerShiftTo) < 0.01) return;
        _drawerShiftFrom = DrawerShift();
        _drawerShiftTo = target;
        StartDrawerShift();
        StartRendering();
    }

    // Runs on the circles' own duration and curve, so one end of the row always stays still.
    private double DrawerShift()
    {
        if (!_drawerShifting) return _drawerShiftTo;
        if (_drawerShiftStart is not { } start) return _drawerShiftFrom;
        double t = PodMotion.Morphs ? DrawerCircle.EaseOut(Math.Clamp((_launcherView.Frame - start).TotalMilliseconds / DrawerCircle.StretchMs, 0, 1)) : 1;
        if (t >= 1) _drawerShifting = false;
        return _drawerShiftFrom + (_drawerShiftTo - _drawerShiftFrom) * t;
    }

    private void StartDrawerShift() { _drawerShifting = true; _drawerShiftStart = null; }

    // Once per window frame, before anything is placed.
    private bool TickDrawer()
    {
        bool animating = _launcher.IsOpen && _launcherView.Tick();
        if (!_launcher.IsOpen) _launcherView.BeginFrame();
        if (_drawerShifting) _drawerShiftStart ??= _launcherView.Frame;
        return animating;
    }

    private static double MorphProgress(Stopwatch clock) =>
        DrawerCircle.EaseOut(PodMotion.Morphs ? Math.Clamp(clock.Elapsed.TotalMilliseconds / PodCardHost.MorphDurationMs, 0, 1) : 1);

    // Where the open drawer's row stands on screen. The circles are there from the first frame.
    private double DrawerLeft() => CenteredLeft(_launcherView.RestWidth) + DrawerShift();

    // The shell's left end: on the row while browsing, sliding there from where the pod was as the drawer opens.
    private double ShellLeft(double shellWidth)
    {
        if (!_launcher.IsOpen) return CenteredLeft(shellWidth) + DrawerShift();
        double left = DrawerLeft();
        return _launcherMorphClock.IsRunning ? _launcherStartLeft + (left - _launcherStartLeft) * MorphProgress(_launcherMorphClock) : left;
    }

    // Opening and closing slide the shell between the cards' width and the drawer's.
    private void BeginLauncherMorph()
    {
        _launcherStartWidth = double.IsNaN(ShellBorder.Width) ? 0 : ShellBorder.Width;
        double shell = Canvas.GetLeft(ShellBorder);
        _launcherStartLeft = _launcherStartWidth > 0 && !double.IsNaN(shell) ? _windowLeft + shell : CenteredLeft(_launcherStartWidth);
        _launcherMorphClock.Restart();
        StartRendering();
    }

    private double LauncherShellWidth(double notificationWidth)
    {
        double target = _launcher.IsOpen ? _launcherView.CurrentWidth : notificationWidth;
        if (!_launcherMorphClock.IsRunning) return target;
        double t = MorphProgress(_launcherMorphClock);
        if (t >= 1) _launcherMorphClock.Reset();
        return _launcherStartWidth + (target - _launcherStartWidth) * t;
    }

    private void UpdateLauncherLayout()
    {
        if (!_launcherInitialized || !_launcher.IsOpen) return;
        double left = DrawerLeft() - _windowLeft;
        Canvas.SetLeft(_launcherView, left);
        Canvas.SetTop(_launcherView, 0);
        // While the shell is still widening, it uncovers the circles; they don't ride along with its edge.
        _launcherView.Clip = _launcherMorphClock.IsRunning ? new RectangleGeometry(new Rect(Canvas.GetLeft(ShellBorder) - left, 0, Math.Max(0, ShellBorder.Width), 4096)) : null;
    }

    private PodLauncherCorner CornerAt(Point point)
    {
        if (_launcher.EnabledModules.Count == 0 || _cards.Any(c => c.Applied.HoldsPointerCriticalUi)
            || _aodOverCards || ShellBorder.Visibility != Visibility.Visible || !IsInside(ShellBorder, point))
            return PodLauncherCorner.None;
        Point local = TranslatePoint(point, ShellBorder);
        if (local.Y < ShellBorder.ActualHeight - PodVisualSpec.LauncherCornerZone) return PodLauncherCorner.None;
        double zone = Math.Min(PodVisualSpec.LauncherCornerZone, ShellBorder.ActualWidth / 2);
        if (local.X <= zone) return PodLauncherCorner.Left;
        if (local.X >= ShellBorder.ActualWidth - zone) return PodLauncherCorner.Right;
        return PodLauncherCorner.None;
    }

    private void TrackLauncherEdge(Point point)
    {
        if (_isDragging || _launcherCornerPressed || _launcher.IsOpen) return;
        var side = CornerAt(point);
        if (side == PodLauncherCorner.None)
        {
            _pendingCorner = side;
            _launcherRevealTimer.Stop();
            SetLauncherCorner(side);
        }
        else if (_pendingCorner != side)
        {
            _pendingCorner = side;
            _launcherRevealTimer.Stop();
            _launcherRevealTimer.Start();
        }
    }

    private void SetLauncherCorner(PodLauncherCorner side)
    {
        _launcher.Reveal(side);
        ShellBorder.ToolTip = side == PodLauncherCorner.None ? null
            : _launcher.IsOpen ? "Close modules" : "All modules";
        System.Windows.Automation.AutomationProperties.SetName(ShellBorder, side == PodLauncherCorner.None ? "Pod" : "All modules");
        AnimateLauncherRadius(new CornerRadius(23, 23,
            side == PodLauncherCorner.Right ? PodVisualSpec.LauncherCornerRadius : 23,
            side == PodLauncherCorner.Left ? PodVisualSpec.LauncherCornerRadius : 23));
    }

    private void AnimateLauncherRadius(CornerRadius target)
    {
        if (_launcherTargetRadius == target && (_launcherRadiusClock.IsRunning || ShellBorder.CornerRadius == target)) return;
        _launcherStartRadius = ShellBorder.CornerRadius;
        _launcherTargetRadius = target;
        _launcherRadiusClock.Restart();
        StartRendering();
    }

    private bool TickLauncherRadius()
    {
        if (!_launcherRadiusClock.IsRunning) return false;
        double p = PodMotion.Morphs ? Math.Clamp(_launcherRadiusClock.Elapsed.TotalMilliseconds / PodVisualSpec.LauncherRadiusDurationMs, 0, 1) : 1;
        double t = 1 - Math.Pow(1 - p, 3);
        double Mix(double a, double b) => a + (b - a) * t;
        ShellBorder.CornerRadius = new CornerRadius(Mix(_launcherStartRadius.TopLeft, _launcherTargetRadius.TopLeft),
            Mix(_launcherStartRadius.TopRight, _launcherTargetRadius.TopRight),
            Mix(_launcherStartRadius.BottomRight, _launcherTargetRadius.BottomRight),
            Mix(_launcherStartRadius.BottomLeft, _launcherTargetRadius.BottomLeft));
        if (p >= 1) _launcherRadiusClock.Stop();
        return p < 1;
    }

    private void Launcher_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && (FindParent<ButtonBase>(source) != null || FindParent<DrawerCircle>(source) != null)) return;
        var side = CornerAt(e.GetPosition(this));
        if (side == PodLauncherCorner.None) return;
        _launcherCornerPressed = true;
        _launcherPressPoint = e.GetPosition(this);
        SetLauncherCorner(side);
        PodHost.CaptureMouse();
        e.Handled = true;
    }

    private void Launcher_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_launcherCornerPressed) return;
        var point = e.GetPosition(this);
        _launcherCornerPressed = false;
        PodHost.ReleaseMouseCapture();
        e.Handled = true;
        if ((point - _launcherPressPoint).Length > 4 || CornerAt(point) == PodLauncherCorner.None) return;
        ActivateLauncherCorner();
    }

    private void ActivateLauncherCorner()
    {
        if (_launcher.IsOpen) CloseModuleDrawer();
        else OpenModuleDrawer();
    }

    private void TrackLauncherPointer() => TrackLauncherPointerAt(Mouse.GetPosition(this));

    private void TrackLauncherPointerAt(Point point)
    {
        if (!_launcher.IsOpen) return;
        bool ownedPopup = (PodHost.ContextMenu?.IsOpen == true) || _launcherTooltipOpen || _launcherView.IsDragging
            || _podSettingsWindow?.IsVisible == true
            || Application.Current.Windows.OfType<Views.EventDetailsWindow>().Any(w => w.IsVisible);
        if (IsPointOnPod(point) || ownedPopup || _launcherCornerPressed)
        {
            if (IsPointOnPod(point)) _launcherPointerEntered = true;
            _launcherOutsideClock.Reset();
            return;
        }
        // Give tray users time to reach the top-docked drawer before normal dismissal starts.
        if (!_launcherPointerEntered && _launcherOpenClock.Elapsed.TotalSeconds < 2) return;
        if (!_launcherOutsideClock.IsRunning) _launcherOutsideClock.Start();
        double away = _launcherOutsideClock.Elapsed.TotalMilliseconds;
        bool open = _launcherView.OpenCircle != null;
        if (away < PodVisualSpec.LauncherDismissDelayMs)
        {
            if (!open && _launcherView.Stretched != null && away >= 250) StretchDrawerModule(null);
        }
        // An open card closes into its circle before the drawer goes.
        else if (open) StretchDrawerModule(null);
        else if (!_launcherView.IsAnimating) CloseModuleDrawer();
    }

    private void DisposeLauncher()
    {
        if (_launcherDisposed) return;
        _launcherDisposed = true;
        _launcherRevealTimer.Stop();
        _launcherPointerTimer.Stop();
        _launcherView.Clear();
        ModuleRegistry.Modules.CollectionChanged -= LauncherModulesChanged;
        SettingsService.Instance.PropertyChanged -= LauncherSettingsChanged;
        UnsubscribeLauncherModules();
        StopRendering();
    }
}
