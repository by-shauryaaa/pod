using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Install;
using AgyPet.Ipc;
using AgyPet.Models;
using AgyPet.State;
using AgyPet.Native;
using AgyPet.Utils;
using Microsoft.Win32;

namespace AgyPet;

public partial class MainWindow : Window
{
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public int dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, int dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SW_RESTORE = 9;
    private const int MONITOR_DEFAULTTONEAREST = 2;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    public static MainWindow? Instance { get; private set; }

    private readonly NamedPipeServer _pipeServer = new();
    private readonly NativeApprovalMonitor _nativeApprovals = new();
    public Task<bool> AnswerNativeApprovalAsync(NativeApproval approval, bool allow) => _nativeApprovals.RespondAsync(approval, allow);
    private double _currentPillCenterX;
    private bool _isDragging;
    private Point _dragStartMousePos;
    private double _dragStartPillCenterX;
    private bool _hasMovedBeyondThreshold;
    private UserPreferenceChangedEventHandler? _userPreferenceChangedHandler;

    // Morph engine state
    private PillContentView _activeLayer = null!;
    private PillContentView _incomingLayer = null!;
    private bool _isMorphing;
    private Stopwatch _morphStopwatch = new();
    private double _morphDurationMs = 300.0;
    private double _morphStartShellW, _morphTargetShellW;
    private double _morphStartCardW, _morphTargetCardW;
    private double _morphStartCardH, _morphTargetCardH;
    private double _morphStartCardR_Top, _morphTargetCardR_Top;
    private double _morphStartCardR_Bottom, _morphTargetCardR_Bottom;
    private Color _morphStartCardColor, _morphTargetCardColor;

    private PetState _lastState = PetState.Ready;
    private bool _lastExpanded = false;

    // Demo cycling
    private DispatcherTimer? _demoTimer;
    private int _demoStep = 0;
    private bool _isApplyingDemo;

    public bool IsDemoCycling => _demoTimer?.IsEnabled == true;
    public void StopDemoCycle()
    {
        _demoTimer?.Stop();
        _isApplyingDemo = false;
    }

    private Views.SettingsWindow? _settingsWindow;
    private TrayIconManager? _trayIconManager;

    public void OpenSettingsWindow(string? targetPage = null)
    {
        if (_settingsWindow == null)
        {
            _settingsWindow = new Views.SettingsWindow();
            _settingsWindow.Closed += (s, e) => _settingsWindow = null;
            if (!string.IsNullOrEmpty(targetPage)) _settingsWindow.NavigateTo(targetPage);
            _settingsWindow.Show();
        }
        else
        {
            if (!string.IsNullOrEmpty(targetPage)) _settingsWindow.NavigateTo(targetPage);
            if (_settingsWindow.WindowState == WindowState.Minimized)
                _settingsWindow.WindowState = WindowState.Normal;
        }

        try
        {
            _settingsWindow.Topmost = true;
            _settingsWindow.Topmost = false;
            _settingsWindow.Activate();
            _settingsWindow.Focus();

            IntPtr hwnd = new WindowInteropHelper(_settingsWindow).EnsureHandle();
            if (hwnd != IntPtr.Zero)
            {
                ShowWindow(hwnd, SW_RESTORE);
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }
        }
        catch { }
    }

    // Hover expansion timers: 180ms open delay, 300ms close delay
    private bool _isHovering;
    private readonly DispatcherTimer _hoverExpandTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly DispatcherTimer _hoverCollapseTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };

    public MainWindow()
    {
        Instance = this;
        if (Application.Current != null) Application.Current.MainWindow = this;
        InitializeComponent();

        _activeLayer = LayerA;
        _incomingLayer = LayerB;

        _hoverExpandTimer.Tick += (s, e) =>
        {
            _hoverExpandTimer.Stop();
            if (PetStateManager.Instance.IsApproval) return; // Approval pills stay expanded
            if (PetStateManager.Instance.CurrentState == PetState.Ready && !PetStateManager.Instance.HasPreviousTask) return;
            if (_demoTimer?.IsEnabled != true && !PetStateManager.Instance.IsExpanded)
            {
                PetStateManager.Instance.IsExpanded = true;
            }
        };
        _hoverCollapseTimer.Tick += (s, e) =>
        {
            _hoverCollapseTimer.Stop();
            if (PetStateManager.Instance.IsApproval) return; // Approval pills stay expanded
            if (!_isHovering && _demoTimer?.IsEnabled != true && PetStateManager.Instance.IsExpanded && !_isDragging)
            {
                PetStateManager.Instance.IsExpanded = false;
            }
        };

        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        HwndSource? source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);

        // Make window not activate on click and hide from Alt+Tab
        int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_NCHITTEST = 0x0084;
        const int HTTRANSPARENT = -1;
        const int HTCLIENT = 1;

        if (msg == WM_NCHITTEST)
        {
            int screenX = unchecked((short)(long)lParam);
            int screenY = unchecked((short)((long)lParam >> 16));
            Point clientPt = PointFromScreen(new Point(screenX, screenY));

            if (ShellBorder.IsLoaded && CardBorder.IsLoaded)
            {
                Point shellPos = ShellBorder.TranslatePoint(new Point(0, 0), this);
                Rect shellRect = new Rect(shellPos.X, shellPos.Y, ShellBorder.ActualWidth, ShellBorder.ActualHeight);
                bool inShell = IsPointInsideRoundedRect(clientPt, shellRect, ShellBorder.CornerRadius);

                Point cardPos = CardBorder.TranslatePoint(new Point(0, 0), this);
                Rect cardRect = new Rect(cardPos.X, cardPos.Y, CardBorder.ActualWidth, CardBorder.ActualHeight);
                bool inCard = IsPointInsideRoundedRect(clientPt, cardRect, CardBorder.CornerRadius);

                if (!inShell && !inCard)
                {
                    handled = true;
                    return (IntPtr)HTTRANSPARENT; // Let clicks pass through empty window space
                }
                else
                {
                    handled = true;
                    return (IntPtr)HTCLIENT;
                }
            }
        }
        return IntPtr.Zero;
    }

    private static bool IsPointInsideRoundedRect(Point pt, Rect rect, CornerRadius cr)
    {
        if (!rect.Contains(pt)) return false;

        // Check top-left corner
        if (pt.X < rect.Left + cr.TopLeft && pt.Y < rect.Top + cr.TopLeft)
        {
            double dx = pt.X - (rect.Left + cr.TopLeft);
            double dy = pt.Y - (rect.Top + cr.TopLeft);
            return (dx * dx + dy * dy) <= (cr.TopLeft * cr.TopLeft);
        }

        // Check top-right corner
        if (pt.X > rect.Right - cr.TopRight && pt.Y < rect.Top + cr.TopRight)
        {
            double dx = pt.X - (rect.Right - cr.TopRight);
            double dy = pt.Y - (rect.Top + cr.TopRight);
            return (dx * dx + dy * dy) <= (cr.TopRight * cr.TopRight);
        }

        // Check bottom-left corner
        if (pt.X < rect.Left + cr.BottomLeft && pt.Y > rect.Bottom - cr.BottomLeft)
        {
            double dx = pt.X - (rect.Left + cr.BottomLeft);
            double dy = pt.Y - (rect.Bottom - cr.BottomLeft);
            return (dx * dx + dy * dy) <= (cr.BottomLeft * cr.BottomLeft);
        }

        // Check bottom-right corner
        if (pt.X > rect.Right - cr.BottomRight && pt.Y > rect.Bottom - cr.BottomRight)
        {
            double dx = pt.X - (rect.Right - cr.BottomRight);
            double dy = pt.Y - (rect.Bottom - cr.BottomRight);
            return (dx * dx + dy * dy) <= (cr.BottomRight * cr.BottomRight);
        }

        return true;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        ThemeHelper.ApplyTheme(Application.Current.Resources);
        _userPreferenceChangedHandler = (s, ev) =>
        {
            Dispatcher.Invoke(() => ThemeHelper.ApplyTheme(Application.Current.Resources));
        };
        SystemEvents.UserPreferenceChanged += _userPreferenceChangedHandler;

        var config = PetConfig.Load();
        var workArea = SystemParameters.WorkArea;

        if (config.XFraction >= 0.0 && config.XFraction <= 1.0)
        {
            _currentPillCenterX = workArea.Left + workArea.Width * config.XFraction;
        }
        else
        {
            _currentPillCenterX = workArea.Left + workArea.Width / 2.0;
        }

        ClampPillPosition(workArea);
        PositionHostWindow(workArea.Top);

        // Initialize layers
        _activeLayer.ApplySnapshot(PetStateManager.Instance);
        _activeLayer.Opacity = 1;
        _incomingLayer.Opacity = 0;
        _activeLayer.IsHitTestVisible = true;
        _incomingLayer.IsHitTestVisible = false;

        // Apply initial specs
        var specs = GetTargetSpecs(PetState.Ready, false, _activeLayer);
        ShellBorder.Width = specs.shellWidth;
        ShellBorder.Height = PodVisualSpec.ShellHeight;
        ShellBorder.CornerRadius = new CornerRadius(PodVisualSpec.ShellCornerRadius);
        CardBorder.Width = specs.cardWidth;
        CardBorder.Height = specs.cardHeight;
        CardBorder.CornerRadius = specs.cardCornerRadius;
        CardBorder.Background = new SolidColorBrush(specs.cardColor);

        // Subscribe to state changes
        PetStateManager.Instance.PropertyChanged += StateManager_PropertyChanged;

        // Start Named Pipe listener for Antigravity hooks
        _pipeServer.Start();
        _nativeApprovals.Updated += approvals => Dispatcher.BeginInvoke(() =>
        {
            // A real prompt always takes precedence over a visual-only demo.
            if (approvals.Count > 0) _demoTimer?.Stop();
            PetStateManager.Instance.SyncNativeApprovals(approvals);
        });
        _nativeApprovals.Diagnostic += message =>
        {
            try
            {
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AgyPet");
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "native-approvals.log"), $"{DateTime.UtcNow:o} {message}{Environment.NewLine}");
            }
            catch { }
        };
        _nativeApprovals.Start();
        HookInstaller.RemoveLegacyApprovalGate();

        this.Opacity = config.Opacity;
        _trayIconManager = new TrayIconManager(this, () => OpenSettingsWindow(), () => Close());
        _trayIconManager.Initialize();
        _trayIconManager.SetVisible(config.ShowTrayIcon);

        SettingsService.Instance.ConfigChanged += (s, cfg) => Dispatcher.Invoke(() => ApplySettings(cfg));
    }

    private void ApplySettings(AppConfigData cfg)
    {
        ThemeHelper.ApplyTheme(Application.Current.Resources);
        this.Opacity = cfg.Opacity;
        _trayIconManager?.SetVisible(cfg.ShowTrayIcon);
        if (cfg.PositionPreset is "Top centre" or "Top left" or "Top right")
        {
            SnapToPreset(cfg.PositionPreset);
        }
    }

    public void SnapToPreset(string preset)
    {
        var pt = new POINT { X = (int)Left, Y = (int)Top };
        IntPtr hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        Rect workArea = GetMonitorInfo(hMon, ref mi)
            ? new Rect(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right - mi.rcWork.Left, mi.rcWork.Bottom - mi.rcWork.Top)
            : SystemParameters.WorkArea;

        double pillHalfWidth = (ShellBorder.ActualWidth > 0 ? ShellBorder.ActualWidth : PodVisualSpec.ShellWidthDefault) / 2.0;
        if (preset == "Top centre")
        {
            _currentPillCenterX = workArea.Left + workArea.Width / 2.0;
        }
        else if (preset == "Top left")
        {
            _currentPillCenterX = workArea.Left + 16.0 + pillHalfWidth;
        }
        else if (preset == "Top right")
        {
            _currentPillCenterX = workArea.Right - 16.0 - pillHalfWidth;
        }

        ClampPillPosition(workArea);
        PositionHostWindow(workArea.Top);
        SavePillPosition();
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        SavePillPosition();
        _demoTimer?.Stop();
        if (_userPreferenceChangedHandler != null)
        {
            SystemEvents.UserPreferenceChanged -= _userPreferenceChangedHandler;
            _userPreferenceChangedHandler = null;
        }
        _trayIconManager?.Dispose();
        _settingsWindow?.Close();
        PetStateManager.Instance.PropertyChanged -= StateManager_PropertyChanged;
        CompositionTarget.Rendering -= OnRendering;
        _pipeServer.Dispose();
        _nativeApprovals.Dispose();
    }

    private void StateManager_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            var state = PetStateManager.Instance;
            bool stateChanged = state.CurrentState != _lastState || state.IsExpanded != _lastExpanded;

            if (stateChanged)
            {
                _lastState = state.CurrentState;
                _lastExpanded = state.IsExpanded;
                StartMorphTransition(state.CurrentState, state.IsExpanded);
            }
            else
            {
                // Just text or queue badge updated within current state
                _activeLayer.ApplySnapshot(state);
                if (_isMorphing) _incomingLayer.ApplySnapshot(state);

                // If in an expandable/dynamic height state, check if content height changed
                if (state.CurrentState == PetState.NeedsApproval || state.IsExpanded)
                {
                    _activeLayer.UpdateLayout();
                    var specs = GetTargetSpecs(state.CurrentState, state.IsExpanded, _activeLayer);
                    if (Math.Abs(CardBorder.Height - specs.cardHeight) > 1.0)
                    {
                        if (!_isMorphing)
                        {
                            StartMorphTransition(state.CurrentState, state.IsExpanded);
                        }
                        else
                        {
                            _morphTargetCardH = specs.cardHeight;
                            _morphTargetCardW = specs.cardWidth;
                            _morphTargetShellW = specs.shellWidth;
                            Height = Math.Max(Height, specs.cardHeight + 19.0);
                        }
                    }
                }
            }
        });
    }

    #region Morph Engine

    private (double shellWidth, double cardWidth, double cardHeight, CornerRadius cardCornerRadius, Color cardColor) GetTargetSpecs(PetState state, bool isExpanded, PillContentView? layer = null)
    {
        var moduleSize = AgyPet.Modules.ModuleRegistry.Modules[0].NormalSize;
        double shellWidth = PodVisualSpec.GetShellWidth(state, isExpanded, moduleSize);
        double cardWidth = PodVisualSpec.GetCardWidth(state, isExpanded, moduleSize);
        CornerRadius cornerRadius = PodVisualSpec.GetCardCornerRadius(state, isExpanded);
        Color color = PodVisualSpec.GetCardColor(state);

        bool isTruncated = layer?.ViewModel.VisibilityTruncationBadge == Visibility.Visible;
        double baseHeight = PodVisualSpec.GetCardBaseHeight(state, isExpanded, isTruncated);

        double height;
        if (state == PetState.NeedsApproval || isExpanded)
        {
            if (layer != null)
            {
                layer.UpdateLayout();
                layer.Measure(new Size(cardWidth, double.PositiveInfinity));
                double measured = Math.Ceiling(layer.DesiredSize.Height);
                height = Math.Max(baseHeight, measured);
            }
            else
            {
                height = baseHeight;
            }
        }
        else
        {
            height = PodVisualSpec.CardHeightCollapsed;
        }

        return (shellWidth, cardWidth, height, cornerRadius, color);
    }

    private void StartMorphTransition(PetState targetState, bool isExpanded)
    {
        // Prepare incoming layer with target data before measuring
        _incomingLayer.ApplySnapshot(PetStateManager.Instance);
        _incomingLayer.UpdateLayout();

        var specs = GetTargetSpecs(targetState, isExpanded, _incomingLayer);

        _morphStartShellW = ShellBorder.ActualWidth > 0 ? ShellBorder.ActualWidth : ShellBorder.Width;
        _morphStartCardW = CardBorder.ActualWidth > 0 ? CardBorder.ActualWidth : CardBorder.Width;
        _morphStartCardH = CardBorder.ActualHeight > 0 ? CardBorder.ActualHeight : CardBorder.Height;
        _morphStartCardR_Top = CardBorder.CornerRadius.TopLeft;
        _morphStartCardR_Bottom = CardBorder.CornerRadius.BottomLeft;
        _morphStartCardColor = (CardBorder.Background as SolidColorBrush)?.Color ?? PodVisualSpec.GetCardColor(_lastState);

        _morphTargetShellW = specs.shellWidth;
        _morphTargetCardW = specs.cardWidth;
        _morphTargetCardH = specs.cardHeight;
        _morphTargetCardR_Top = specs.cardCornerRadius.TopLeft;
        _morphTargetCardR_Bottom = specs.cardCornerRadius.BottomLeft;
        _morphTargetCardColor = specs.cardColor;

        // Expanded content can grow below the fixed shell without window clipping.
        Height = Math.Max(220.0, Math.Max(_morphStartCardH, specs.cardHeight) + 19.0);

        _activeLayer.IsHitTestVisible = false;
        _incomingLayer.IsHitTestVisible = false;

        if (!_isMorphing)
        {
            _isMorphing = true;
            CompositionTarget.Rendering += OnRendering;
        }

        _morphStopwatch.Restart();
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        double elapsed = _morphStopwatch.Elapsed.TotalMilliseconds;
        double progress = Math.Clamp(elapsed / _morphDurationMs, 0.0, 1.0);

        // Ease-out cubic: 1 - (1 - t)^3
        double ease = 1.0 - Math.Pow(1.0 - progress, 3);

        ShellBorder.Width = _morphStartShellW + (_morphTargetShellW - _morphStartShellW) * ease;
        ShellBorder.Height = PodVisualSpec.ShellHeight;

        CardBorder.Width = _morphStartCardW + (_morphTargetCardW - _morphStartCardW) * ease;
        CardBorder.Height = _morphStartCardH + (_morphTargetCardH - _morphStartCardH) * ease;

        double rTop = _morphStartCardR_Top + (_morphTargetCardR_Top - _morphStartCardR_Top) * ease;
        double rBottom = _morphStartCardR_Bottom + (_morphTargetCardR_Bottom - _morphStartCardR_Bottom) * ease;
        CardBorder.CornerRadius = new CornerRadius(rTop, rTop, rBottom, rBottom);

        Color currentColor = LerpColor(_morphStartCardColor, _morphTargetCardColor, ease);
        CardBorder.Background = new SolidColorBrush(currentColor);

        // Cross fade layers: Active layer fades out fast (0..0.4), incoming fades in (0.25..1.0)
        double fadeOutProgress = Math.Clamp(progress / 0.4, 0.0, 1.0);
        _activeLayer.Opacity = 1.0 - fadeOutProgress;

        double fadeInProgress = Math.Clamp((progress - 0.25) / 0.75, 0.0, 1.0);
        _incomingLayer.Opacity = fadeInProgress;

        if (progress >= 1.0)
        {
            _isMorphing = false;
            CompositionTarget.Rendering -= OnRendering;
            _morphStopwatch.Stop();

            // Settle target values explicitly
            ShellBorder.Width = _morphTargetShellW;
            ShellBorder.Height = PodVisualSpec.ShellHeight;
            CardBorder.Width = _morphTargetCardW;
            CardBorder.Height = _morphTargetCardH;
            Height = Math.Max(220.0, _morphTargetCardH + 19.0);
            CardBorder.CornerRadius = new CornerRadius(_morphTargetCardR_Top, _morphTargetCardR_Top, _morphTargetCardR_Bottom, _morphTargetCardR_Bottom);
            CardBorder.Background = new SolidColorBrush(_morphTargetCardColor);

            // Swap layer pointers
            _incomingLayer.Opacity = 1.0;
            _activeLayer.Opacity = 0.0;
            _incomingLayer.IsHitTestVisible = true;
            _activeLayer.IsHitTestVisible = false;
            var temp = _activeLayer;
            _activeLayer = _incomingLayer;
            _incomingLayer = temp;
        }
    }

    private static Color LerpColor(Color c1, Color c2, double t)
    {
        byte a = (byte)(c1.A + (c2.A - c1.A) * t);
        byte r = (byte)(c1.R + (c2.R - c1.R) * t);
        byte g = (byte)(c1.G + (c2.G - c1.G) * t);
        byte b = (byte)(c1.B + (c2.B - c1.B) * t);
        return Color.FromArgb(a, r, g, b);
    }

    #endregion

    #region Drag & Top-Edge Docking

    private void Pill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Ignore if clicking a button inside PillContentView
        if (e.OriginalSource is DependencyObject dep && FindParent<Button>(dep) != null)
        {
            return;
        }

        _isDragging = true;
        _dragStartMousePos = PointToScreen(e.GetPosition(this));
        _dragStartPillCenterX = _currentPillCenterX;
        _hasMovedBeyondThreshold = false;
        PodHost.CaptureMouse();
    }

    private void Pill_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging) return;
        if (!SettingsService.Instance.AllowDragging) return;

        Point currentMouse = PointToScreen(e.GetPosition(this));
        double deltaX = currentMouse.X - _dragStartMousePos.X;
        double deltaY = currentMouse.Y - _dragStartMousePos.Y;

        if (Math.Abs(deltaX) > 4 || Math.Abs(deltaY) > 4)
        {
            _hasMovedBeyondThreshold = true;
        }

        double targetCenterX = _dragStartPillCenterX + deltaX;

        // Determine current monitor under cursor
        var pt = new POINT { X = (int)currentMouse.X, Y = (int)currentMouse.Y };
        IntPtr hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        Rect workArea = GetMonitorInfo(hMon, ref mi)
            ? new Rect(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right - mi.rcWork.Left, mi.rcWork.Bottom - mi.rcWork.Top)
            : SystemParameters.WorkArea;

        // Magnetic center: ease to exact monitor center within 24px
        double monitorCenter = workArea.Left + workArea.Width / 2.0;
        if (Math.Abs(targetCenterX - monitorCenter) < 24.0)
        {
            targetCenterX = monitorCenter;
        }

        // Clamp pill so it stays on screen with 8px margin
        double pillHalfWidth = (ShellBorder.ActualWidth > 0 ? ShellBorder.ActualWidth : PodVisualSpec.ShellWidthDefault) / 2.0;
        targetCenterX = Math.Clamp(targetCenterX, workArea.Left + 8.0 + pillHalfWidth, workArea.Right - 8.0 - pillHalfWidth);

        _currentPillCenterX = targetCenterX;
        PositionHostWindow(workArea.Top);
    }

    private void Pill_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;

        _isDragging = false;
        PodHost.ReleaseMouseCapture();

        if (!_hasMovedBeyondThreshold)
        {
            string project = PetStateManager.Instance.CurrentProject;
            string projectPath = PetStateManager.Instance.CurrentProjectPath;
            int preferredPid = PetStateManager.Instance.ActiveApproval?.Native?.WindowProcessId ?? 0;
            AntigravityWindow.FocusProjectOrRecent(project, projectPath, preferredPid);

            if (PetStateManager.Instance.CurrentState == PetState.Done ||
                PetStateManager.Instance.CurrentState == PetState.Error ||
                PetStateManager.Instance.CurrentState == PetState.QuotaReached)
            {
                PetStateManager.Instance.ResetToReady();
            }
        }
        else
        {
            SavePillPosition();
            var workArea = SystemParameters.WorkArea;
            double center = workArea.Left + workArea.Width / 2.0;
            if (Math.Abs(_currentPillCenterX - center) < 24.0)
                SettingsService.Instance.PositionPreset = "Top centre";
            else if (_currentPillCenterX <= workArea.Left + 80.0)
                SettingsService.Instance.PositionPreset = "Top left";
            else if (_currentPillCenterX >= workArea.Right - 80.0)
                SettingsService.Instance.PositionPreset = "Top right";
            else
                SettingsService.Instance.PositionPreset = "Custom";
        }
    }

    private void Pill_MouseEnter(object sender, MouseEventArgs e)
    {
        _isHovering = true;
        _hoverCollapseTimer.Stop();
        if (PetStateManager.Instance.IsApproval) return; // Approval pills stay expanded
        if (PetStateManager.Instance.CurrentState == PetState.Ready && !PetStateManager.Instance.HasPreviousTask) return;
        if (_demoTimer?.IsEnabled != true && !PetStateManager.Instance.IsExpanded)
        {
            _hoverExpandTimer.Start();
        }
    }

    private void Pill_MouseLeave(object sender, MouseEventArgs e)
    {
        _isHovering = false;
        _hoverExpandTimer.Stop();
        if (PetStateManager.Instance.IsApproval) return; // Approval pills stay expanded while an approval is pending, regardless of hover.
        if (_demoTimer?.IsEnabled != true && PetStateManager.Instance.IsExpanded && !_isDragging)
        {
            _hoverCollapseTimer.Start();
        }
    }

    private async void Pill_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Double-click resets to monitor top-center
        var workArea = GetCurrentWorkArea();
        double targetCenter = workArea.Left + workArea.Width / 2.0;

        double startX = _currentPillCenterX;
        var sw = Stopwatch.StartNew();
        const double duration = 200.0;

        while (sw.ElapsedMilliseconds < duration)
        {
            double progress = sw.ElapsedMilliseconds / duration;
            double ease = 1.0 - Math.Pow(1.0 - progress, 3);
            _currentPillCenterX = startX + (targetCenter - startX) * ease;
            PositionHostWindow(workArea.Top);
            await Task.Delay(10);
        }

        _currentPillCenterX = targetCenter;
        PositionHostWindow(workArea.Top);
        SavePillPosition();
    }

    private void PositionHostWindow(double workAreaTop)
    {
        Left = _currentPillCenterX - Width / 2.0;
        Top = workAreaTop;
    }

    private void ClampPillPosition(Rect workArea)
    {
        double pillHalfWidth = (ShellBorder.ActualWidth > 0 ? ShellBorder.ActualWidth : PodVisualSpec.ShellWidthDefault) / 2.0;
        _currentPillCenterX = Math.Clamp(_currentPillCenterX, workArea.Left + 8.0 + pillHalfWidth, workArea.Right - 8.0 - pillHalfWidth);
    }

    private Rect GetCurrentWorkArea()
    {
        var pt = new POINT { X = (int)_currentPillCenterX, Y = (int)(Top + 10) };
        IntPtr hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        return GetMonitorInfo(hMon, ref mi)
            ? new Rect(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right - mi.rcWork.Left, mi.rcWork.Bottom - mi.rcWork.Top)
            : SystemParameters.WorkArea;
    }

    private void SavePillPosition()
    {
        var workArea = GetCurrentWorkArea();
        double xFraction = (workArea.Width > 0) ? (_currentPillCenterX - workArea.Left) / workArea.Width : 0.5;
        PetConfig.Save(xFraction, 0, Left, Top, 0.6);
    }

    private static T? FindParent<T>(DependencyObject child) where T : DependencyObject
    {
        DependencyObject? parent = VisualTreeHelper.GetParent(child);
        while (parent != null && parent is not T)
        {
            parent = VisualTreeHelper.GetParent(parent);
        }
        return parent as T;
    }

    #endregion

    #region Context Menu & State Tests

    private void ContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        ThemeHelper.ApplyTheme(Application.Current.Resources);
        GlobalHooksMenuItem.Header = HookInstaller.IsInstalled() ? "Uninstall Global Hooks" : "Install Global Hooks";
    }

    private void MenuTestReady_Click(object sender, RoutedEventArgs e)
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        StopDemoUnlessCycling();
        PetStateManager.Instance.ShowReadyDemo();
    }

    private void MenuTestReadyExpanded_Click(object sender, RoutedEventArgs e)
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        StopDemoUnlessCycling();
        PetStateManager.Instance.ShowReadyDemo(true);
    }

    private void MenuTestWorkingCollapsed_Click(object sender, RoutedEventArgs e)
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        StopDemoUnlessCycling();
        PetStateManager.Instance.ShowWorkingCollapsedDemo();
    }

    private void MenuTestWorkingExpanded_Click(object sender, RoutedEventArgs e)
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        StopDemoUnlessCycling();
        PetStateManager.Instance.ShowWorkingExpandedDemo();
    }

    private void MenuTestDone_Click(object sender, RoutedEventArgs e)
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        StopDemoUnlessCycling();
        PetStateManager.Instance.ShowDoneDemo();
    }

    private void MenuTestDoneExpanded_Click(object sender, RoutedEventArgs e)
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        StopDemoUnlessCycling();
        PetStateManager.Instance.ShowDoneDemo(true);
    }

    private void MenuTestError_Click(object sender, RoutedEventArgs e)
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        StopDemoUnlessCycling();
        PetStateManager.Instance.ShowErrorDemo();
    }

    private void MenuTestErrorExpanded_Click(object sender, RoutedEventArgs e)
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        StopDemoUnlessCycling();
        PetStateManager.Instance.ShowErrorDemo(true);
    }

    private void MenuCycleDemo_Click(object sender, RoutedEventArgs e)
    {
        StartDemoCycle();
    }

    private void StopDemoUnlessCycling() { if (!_isApplyingDemo) _demoTimer?.Stop(); }
    private void MenuTestApproval_Click(object sender, RoutedEventArgs e)
    {
        StopDemoUnlessCycling();
        PetStateManager.Instance.ShowApprovalDemo();
    }

    private void MenuTestApprovalTruncated_Click(object sender, RoutedEventArgs e)
    {
        StopDemoUnlessCycling();
        PetStateManager.Instance.ShowApprovalTruncatedDemo();
    }

    private void MenuTestQuota_Click(object sender, RoutedEventArgs e)
    {
        StopDemoUnlessCycling();
        PetStateManager.Instance.ShowQuotaReachedDemo();
    }

    private void MenuTestQuotaExpanded_Click(object sender, RoutedEventArgs e)
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        StopDemoUnlessCycling();
        PetStateManager.Instance.ShowQuotaReachedDemo(true);
    }

    public void StartDemoCycle()
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        PetStateManager.Instance.IsDemoMode = true;
        _demoStep = 0;
        _demoTimer?.Stop();
        _demoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5.8) };
        _demoTimer.Tick += (s, e) =>
        {
            _demoStep = (_demoStep + 1) % 8;
            _isApplyingDemo = true;
            try
            {
                switch (_demoStep)
                {
                    case 0:
                        PetStateManager.Instance.ResetToReady();
                        break;
                    case 1:
                        MenuTestWorkingCollapsed_Click(this, new RoutedEventArgs());
                        break;
                    case 2:
                        MenuTestWorkingExpanded_Click(this, new RoutedEventArgs());
                        break;
                    case 3:
                        MenuTestApproval_Click(this, new RoutedEventArgs());
                        break;
                    case 4:
                        MenuTestApprovalTruncated_Click(this, new RoutedEventArgs());
                        break;
                    case 5:
                        MenuTestQuota_Click(this, new RoutedEventArgs());
                        break;
                    case 6:
                        MenuTestDone_Click(this, new RoutedEventArgs());
                        break;
                    case 7:
                        MenuTestError_Click(this, new RoutedEventArgs());
                        break;
                }
            }
            finally { _isApplyingDemo = false; }
        };
        PetStateManager.Instance.ResetToReady();
        _demoTimer.Start();
    }

    private void MenuInstallHooks_Click(object sender, RoutedEventArgs e)
    {
        if (HookInstaller.IsInstalled())
        {
            if (MessageBox.Show(this, "Uninstall global hooks? Pod will stop receiving hook-based task updates. Native approval monitoring will remain available.",
                "Pod", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            var (ok, msg) = HookInstaller.Uninstall();
            MessageBox.Show(this, msg, "Pod", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        else
        {
            var (ok, msg) = HookInstaller.Install();
            MessageBox.Show(this, msg, "Pod", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
    }

    private void MenuSettings_Click(object sender, RoutedEventArgs e)
    {
        OpenSettingsWindow();
    }

    private void MenuResetPosition_Click(object sender, RoutedEventArgs e)
    {
        SnapToPreset("Top centre");
        SettingsService.Instance.PositionPreset = "Top centre";
    }

    private void MenuExit_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    #endregion
}
