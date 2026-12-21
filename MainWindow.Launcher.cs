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
    private readonly DispatcherTimer _launcherHoverTimer = new() { Interval = TimeSpan.FromMilliseconds(PodVisualSpec.HoverExpandDelayMs) };
    private readonly Stopwatch _launcherOutsideClock = new();
    private readonly Stopwatch _launcherRadiusClock = new();
    private readonly Stopwatch _launcherOpenClock = new();
    private readonly Stopwatch _launcherSelectionClock = new();
    private bool _launcherPointerEntered;
    private readonly List<IModule> _launcherSubscriptions = new();
    private PodLauncherCorner _pendingCorner;
    private CornerRadius _launcherStartRadius = PodVisualSpec.ShellCorners;
    private CornerRadius _launcherTargetRadius = PodVisualSpec.ShellCorners;
    private bool _launcherCornerPressed;
    private Point _launcherPressPoint;
    private bool _launcherInitialized;
    private bool _launcherDisposed;
    private bool _launcherAccessExpanded;
    private bool _launcherAccessHovered;
    private bool _launcherTooltipOpen;
    private readonly Stopwatch _launcherMorphClock = new();
    private double _launcherStartWidth, _launcherTargetWidth;
    private double _launcherStartHeight = PodVisualSpec.ShellHeight;
    private double _launcherTargetHeight = PodVisualSpec.ShellHeight;
    private double _launcherHeight = PodVisualSpec.ShellHeight;

    public bool IsModuleDrawerOpen => _launcher.IsOpen;
    public string? SelectedDrawerModuleId => _launcher.SelectedModuleId;

    private void InitializeLauncher()
    {
        _launcherInitialized = true;
        PodCanvas.Children.Add(_launcherView);
        _launcherView.ModuleSelected += SelectDrawerModule;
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
        _launcherHoverTimer.Tick += (_, _) =>
        {
            _launcherHoverTimer.Stop();
            if (_launcher.IsOpen && _launcher.SelectedModule != null && _launcherAccessHovered)
            {
                _launcherAccessExpanded = true;
                RefreshLauncherView(true);
            }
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
            or nameof(SettingsService.CaptivePortal) or nameof(SettingsService.PrivacyMode)
            or nameof(SettingsService.PrivacyHides)) DispatchLauncherRefresh();
    }

    private void LauncherPresentationChanged(object? sender, EventArgs e) => DispatchLauncherRefresh();

    private void DispatchLauncherRefresh()
    {
        if (_launcherDisposed) return;
        if (Dispatcher.CheckAccess()) RefreshLauncherView();
        else Dispatcher.BeginInvoke(() => { if (!_launcherDisposed) RefreshLauncherView(); });
    }

    public void OpenModuleDrawer()
    {
        // Browsing replaces the pod contents, so never replace actionable approval UI.
        if (_cards.Any(c => c.Applied.HoldsPointerCriticalUi || c.Module.Presentation.HoldsPointerCriticalUi)) return;
        _launcher.Refresh(ModuleRegistry.Modules);
        _launcher.Open();
        if (!_launcher.IsOpen) return;
        _launcherAccessExpanded = _launcherAccessHovered = false;
        _launcherPointerEntered = false;
        _launcherOpenClock.Restart();
        _launcherOutsideClock.Reset();
        _launcherPointerTimer.Start();
        RefreshLauncherView(true);
        UpdateWindowVisibility();
    }

    public void CloseModuleDrawer()
    {
        _launcher.Close();
        _pendingCorner = PodLauncherCorner.None;
        _launcherHoverTimer.Stop();
        _launcherRevealTimer.Stop();
        _launcherPointerTimer.Stop();
        _launcherOutsideClock.Reset();
        _launcherAccessExpanded = _launcherAccessHovered = false;
        _launcherView.Visibility = Visibility.Collapsed;
        SetLauncherCorner(PodLauncherCorner.None);
        if (_launcherInitialized)
        {
            var (_, width) = ComputeOffsets(c => c.Visibility == Visibility.Visible ? c.Width : 0.0);
            if (width > 0) BeginLauncherMorph(width, PodVisualSpec.ShellHeight);
            else
            {
                // A hidden window has no frames to animate; leave a clean starting size for tray access.
                _launcherMorphClock.Reset();
                _launcherHeight = PodVisualSpec.ShellHeight;
            }
            UpdateShellLayout();
            UpdateHostHeight(false);
            UpdateWindowVisibility();
        }
    }

    public void SelectDrawerModule(string moduleId)
    {
        if (!_launcher.Select(moduleId)) return;
        _launcherHoverTimer.Stop();
        _launcherAccessExpanded = _launcherAccessHovered = false;
        _launcherSelectionClock.Restart();
        RefreshLauncherView(true);
    }

    private void RefreshLauncherView(bool animate = false)
    {
        if (!_launcherInitialized || _launcherDisposed) return;
        _launcher.Refresh(ModuleRegistry.Modules);
        if (!_launcher.IsOpen)
        {
            if (_launcherView.Visibility == Visibility.Visible) CloseModuleDrawer();
            else if (_launcher.EnabledModules.Count == 0) SetLauncherCorner(PodLauncherCorner.None);
            return;
        }
        double maxWidth = Math.Max(46, Math.Min(_workArea.Width - 2 * EdgeMargin, Width - 16));
        if (_launcher.SelectedModule is { } selected)
            _launcherView.ShowModule(selected, _launcherAccessExpanded, maxWidth, Math.Max(46, _workArea.Height - 24));
        else _launcherView.ShowCatalogue(_launcher.EnabledModules, maxWidth);
        _launcherView.Visibility = Visibility.Visible;
        if (animate && PodMotion.Morphs)
            _launcherView.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(PodCardHost.MorphDurationMs))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        _launcherView.Measure(new Size(maxWidth, double.PositiveInfinity));
        BeginLauncherMorph(_launcherView.Width, _launcherView.DesiredSize.Height);
        SetLauncherCorner(_launcher.Corner == PodLauncherCorner.Left ? PodLauncherCorner.Left : PodLauncherCorner.Right);
        UpdateShellLayout();
        UpdateHostHeight(true);
    }

    private void BeginLauncherMorph(double width, double height)
    {
        if (_launcherMorphClock.IsRunning && Math.Abs(width - _launcherTargetWidth) < .01
            && Math.Abs(height - _launcherTargetHeight) < .01) return;
        _launcherTargetWidth = width;
        _launcherTargetHeight = height;
        // Data-only updates (for example download speed) do not need another animation.
        if (!_launcherMorphClock.IsRunning && Math.Abs(width - ShellBorder.Width) < .01
            && Math.Abs(height - _launcherHeight) < .01) return;
        _launcherStartWidth = ShellBorder.Width;
        _launcherStartHeight = _launcherHeight;
        _launcherMorphClock.Restart();
        StartRendering();
    }

    private double LauncherShellWidth(double notificationWidth)
    {
        double target = _launcher.IsOpen ? _launcherTargetWidth : notificationWidth;
        if (!_launcherMorphClock.IsRunning) return target;
        double p = PodMotion.Morphs ? Math.Clamp(_launcherMorphClock.Elapsed.TotalMilliseconds / PodCardHost.MorphDurationMs, 0, 1) : 1;
        double t = 1 - Math.Pow(1 - p, 3);
        _launcherHeight = _launcherStartHeight + (_launcherTargetHeight - _launcherStartHeight) * t;
        if (p >= 1) _launcherMorphClock.Stop();
        return _launcherStartWidth + (target - _launcherStartWidth) * t;
    }

    private void UpdateLauncherLayout()
    {
        if (!_launcherInitialized || !_launcher.IsOpen) return;
        _launcherView.Width = ShellBorder.Width;
        _launcherView.Height = _launcherHeight;
        _launcherView.ClipToBounds = true;
        Canvas.SetLeft(_launcherView, Canvas.GetLeft(ShellBorder));
        Canvas.SetTop(_launcherView, 0);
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
            : _launcher.IsOpen && _launcher.SelectedModuleId == null ? "Close modules" : "All modules";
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
        if (e.OriginalSource is DependencyObject source && FindParent<ButtonBase>(source) != null) return;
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
        if (_launcher.IsOpen && _launcher.SelectedModuleId != null)
        {
            _launcher.Back();
            _launcherHoverTimer.Stop();
            _launcherAccessExpanded = _launcherAccessHovered = false;
            RefreshLauncherView(true);
        }
        else if (_launcher.IsOpen) CloseModuleDrawer();
        else OpenModuleDrawer();
    }

    private void TrackLauncherPointer()
    {
        TrackLauncherPointerAt(Mouse.GetPosition(this), _launcherView.IsMouseOver);
    }

    private void TrackLauncherPointerAt(Point point, bool onAccess)
    {
        if (!_launcher.IsOpen) return;
        if (onAccess && !_launcherAccessHovered && _launcher.SelectedModule != null
            && _launcherSelectionClock.Elapsed.TotalMilliseconds >= PodCardHost.MorphDurationMs)
        {
            _launcherAccessHovered = true;
            _launcherHoverTimer.Start();
        }
        else if (!onAccess)
        {
            _launcherAccessHovered = false;
            _launcherHoverTimer.Stop();
        }
        bool ownedPopup = (PodHost.ContextMenu?.IsOpen == true) || _launcherTooltipOpen || _launcherView.HasTooltipOpen || _settingsWindow?.IsVisible == true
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
        if (_launcherOutsideClock.Elapsed.TotalMilliseconds >= PodVisualSpec.LauncherDismissDelayMs) CloseModuleDrawer();
    }

    private void DisposeLauncher()
    {
        if (_launcherDisposed) return;
        _launcherDisposed = true;
        _launcherRevealTimer.Stop();
        _launcherPointerTimer.Stop();
        _launcherHoverTimer.Stop();
        ModuleRegistry.Modules.CollectionChanged -= LauncherModulesChanged;
        SettingsService.Instance.PropertyChanged -= LauncherSettingsChanged;
        UnsubscribeLauncherModules();
        StopRendering();
    }
}
