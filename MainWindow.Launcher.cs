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
    private readonly DispatcherTimer _launcherHoverTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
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

    public bool IsModuleDrawerOpen => _launcher.IsOpen;
    public string? SelectedDrawerModuleId => _launcher.SelectedModuleId;
    private void MenuAllModules_Click(object sender, RoutedEventArgs e) => OpenModuleDrawer();

    private void InitializeLauncher()
    {
        _launcherInitialized = true;
        PodCanvas.Children.Add(_launcherView);
        _launcherView.ModuleSelected += SelectDrawerModule;
        _launcherView.BackRequested += () => { _launcher.Back(); _launcherAccessExpanded = false; RefreshLauncherView(true); };
        _launcherView.CloseRequested += CloseModuleDrawer;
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
        if (e.PropertyName is nameof(SettingsService.EnableAntigravity) or nameof(SettingsService.CalendarEnabled)
            or nameof(SettingsService.Calendar) or nameof(SettingsService.PomodoroEnabled)
            or nameof(SettingsService.Pomodoro)) DispatchLauncherRefresh();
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
            _launcherView.ShowModule(selected, _launcherAccessExpanded, maxWidth, Math.Max(70, _workArea.Height - LauncherTop() - 24));
        else _launcherView.ShowCatalogue(_launcher.EnabledModules, maxWidth);
        _launcherView.Visibility = Visibility.Visible;
        if (animate)
            _launcherView.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(PodCardHost.MorphDurationMs))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        _launcherView.Measure(new Size(maxWidth, double.PositiveInfinity));
        UpdateLauncherLayout();
        UpdateHostHeight(true);
    }

    // Access UI stays below the entire visible notification footprint, including morphs.
    private double LauncherTop()
    {
        if (ShellBorder.Visibility != Visibility.Visible) return 0;
        double bottom = PodVisualSpec.ShellHeight;
        foreach (var card in _cards.Where(c => c.Visibility == Visibility.Visible))
            bottom = Math.Max(bottom, PodVisualSpec.CardInsetY + Math.Max(card.Height, card.TargetHeight));
        return bottom + PodVisualSpec.LauncherGap;
    }

    private void UpdateLauncherLayout()
    {
        if (!_launcherInitialized || !_launcher.IsOpen) return;
        double center = ShellBorder.Visibility == Visibility.Visible
            ? _windowLeft + Canvas.GetLeft(ShellBorder) + ShellBorder.Width / 2 : _currentPillCenterX;
        double left = ClampCenter(center, _launcherView.Width) - _launcherView.Width / 2;
        Canvas.SetLeft(_launcherView, left - _windowLeft);
        Canvas.SetTop(_launcherView, LauncherTop());
    }

    private PodLauncherCorner CornerAt(Point point)
    {
        if (_launcher.EnabledModules.Count == 0 || ShellBorder.Visibility != Visibility.Visible || !IsInside(ShellBorder, point))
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
        ShellBorder.ToolTip = side == PodLauncherCorner.None ? null : "All modules";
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
        double p = Math.Clamp(_launcherRadiusClock.Elapsed.TotalMilliseconds / PodVisualSpec.LauncherRadiusDurationMs, 0, 1);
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
        if (_launcher.IsOpen) CloseModuleDrawer(); else OpenModuleDrawer();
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
        bool ownedPopup = PillContextMenu.IsOpen || _launcherTooltipOpen || _launcherView.HasTooltipOpen || _settingsWindow?.IsVisible == true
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
