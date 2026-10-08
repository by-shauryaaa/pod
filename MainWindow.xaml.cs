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

    private const int MONITOR_DEFAULTTONEAREST = 2;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    private readonly NamedPipeServer _pipeServer = new();
    private readonly NativeApprovalMonitor _nativeApprovals = new();
    public Task<bool> AnswerNativeApprovalAsync(NativeApproval approval, bool allow) => _nativeApprovals.RespondAsync(approval, allow);
    private double _currentPillCenterX;
    private bool _isDragging;
    private Point _dragStartMousePos;
    private double _dragStartPillCenterX;
    private bool _hasMovedBeyondThreshold;

    // Morph engine state
    private PillContentView _activeLayer = null!;
    private PillContentView _incomingLayer = null!;
    private bool _isMorphing;
    private Stopwatch _morphStopwatch = new();
    private double _morphDurationMs = 300.0;
    private double _morphStartW, _morphTargetW;
    private double _morphStartH, _morphTargetH;
    private double _morphStartR, _morphTargetR;
    private Color _morphStartColor, _morphTargetColor;
    private Point _morphStartCenter, _morphTargetCenter;
    private double _morphStartRadX, _morphTargetRadX;
    private double _morphStartRadY, _morphTargetRadY;

    private PetState _lastState = PetState.Ready;
    private bool _lastExpanded = false;

    // Demo cycling
    private DispatcherTimer? _demoTimer;
    private int _demoStep = 0;
    private bool _isApplyingDemo;

    public MainWindow()
    {
        InitializeComponent();

        _activeLayer = LayerA;
        _incomingLayer = LayerB;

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

            if (PillBorder.IsLoaded)
            {
                Point pillPos = PillBorder.TranslatePoint(new Point(0, 0), this);
                Rect pillRect = new Rect(pillPos.X, pillPos.Y, PillBorder.ActualWidth, PillBorder.ActualHeight);

                if (!pillRect.Contains(clientPt))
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

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        ThemeHelper.ApplyTheme(Application.Current.Resources);
        SystemEvents.UserPreferenceChanged += (s, ev) =>
        {
            Dispatcher.Invoke(() => ThemeHelper.ApplyTheme(Application.Current.Resources));
        };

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
        var specs = GetTargetSpecs(PetState.Ready, false);
        PillBorder.Width = specs.width;
        PillBorder.Height = specs.height;
        PillBorder.CornerRadius = new CornerRadius(specs.cornerRadius);
        GlowStopInner.Color = specs.glowColor;
        PillGlowBrush.Center = specs.glowCenter;
        PillGlowBrush.GradientOrigin = specs.glowOrigin;
        PillGlowBrush.RadiusX = specs.radiusX;
        PillGlowBrush.RadiusY = specs.radiusY;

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
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        SavePillPosition();
        _demoTimer?.Stop();
        StopWorkingGlow();
        PetStateManager.Instance.PropertyChanged -= StateManager_PropertyChanged;
        CompositionTarget.Rendering -= OnRendering;
        _pipeServer.Dispose();
        _nativeApprovals.Dispose();
    }

    private void StateManager_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            if (!_isApplyingDemo) _demoTimer?.Stop();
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
            }
        });
    }

    #region Morph Engine

    private (double width, double height, double cornerRadius, Color glowColor, Point glowCenter, Point glowOrigin, double radiusX, double radiusY) GetTargetSpecs(PetState state, bool isExpanded)
    {
        var size = state switch
        {
            PetState.Working when !isExpanded => (250.0, 53.0, 26.5),
            PetState.Working => (312.0, 80.0, 17.0),
            PetState.NeedsApproval => (360.0, 176.0, 17.0),
            PetState.Error or PetState.Done => (250.0, 53.0, 26.5),
            _ => (100.0, 40.0, 20.0)
        };
        var center = StateGlowStyle.Center(state);
        return (size.Item1, size.Item2, size.Item3, StateGlowStyle.PeakColor(state), center, center,
            StateGlowStyle.RadialRadiusX, StateGlowStyle.RadialRadiusY);
    }

    private void StartMorphTransition(PetState targetState, bool isExpanded)
    {
        var specs = GetTargetSpecs(targetState, isExpanded);

        _morphStartW = PillBorder.ActualWidth > 0 ? PillBorder.ActualWidth : PillBorder.Width;
        _morphStartH = PillBorder.ActualHeight > 0 ? PillBorder.ActualHeight : PillBorder.Height;
        _morphStartR = PillBorder.CornerRadius.TopLeft;
        _morphStartColor = GlowStopInner.Color;
        StopWorkingGlow();
        GlowStopInner.Color = _morphStartColor;
        _morphStartCenter = PillGlowBrush.Center;
        _morphStartRadX = PillGlowBrush.RadiusX;
        _morphStartRadY = PillGlowBrush.RadiusY;

        _morphTargetW = specs.width;
        _morphTargetH = specs.height;
        _morphTargetR = specs.cornerRadius;
        _morphTargetColor = specs.glowColor;
        _morphTargetCenter = specs.glowCenter;
        _morphTargetRadX = specs.radiusX;
        _morphTargetRadY = specs.radiusY;

        // Prepare incoming layer with target data
        _incomingLayer.ApplySnapshot(PetStateManager.Instance);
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

        PillBorder.Width = _morphStartW + (_morphTargetW - _morphStartW) * ease;
        PillBorder.Height = _morphStartH + (_morphTargetH - _morphStartH) * ease;
        PillBorder.CornerRadius = new CornerRadius(_morphStartR + (_morphTargetR - _morphStartR) * ease);

        GlowStopInner.Color = LerpColor(_morphStartColor, _morphTargetColor, ease);
        PillGlowBrush.Center = LerpPoint(_morphStartCenter, _morphTargetCenter, ease);
        PillGlowBrush.GradientOrigin = PillGlowBrush.Center;
        PillGlowBrush.RadiusX = _morphStartRadX + (_morphTargetRadX - _morphStartRadX) * ease;
        PillGlowBrush.RadiusY = _morphStartRadY + (_morphTargetRadY - _morphStartRadY) * ease;

        // Cross fade layers: Active layer fades out fast (0..0.4), incoming fades in (0.3..1.0)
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
            PillBorder.Width = _morphTargetW;
            PillBorder.Height = _morphTargetH;
            PillBorder.CornerRadius = new CornerRadius(_morphTargetR);
            GlowStopInner.Color = _morphTargetColor;
            PillGlowBrush.Center = _morphTargetCenter;
            PillGlowBrush.GradientOrigin = _morphTargetCenter;
            PillGlowBrush.RadiusX = _morphTargetRadX;
            PillGlowBrush.RadiusY = _morphTargetRadY;

            // Swap layer pointers
            _incomingLayer.Opacity = 1.0;
            _activeLayer.Opacity = 0.0;
            _incomingLayer.IsHitTestVisible = true;
            _activeLayer.IsHitTestVisible = false;
            var temp = _activeLayer;
            _activeLayer = _incomingLayer;
            _incomingLayer = temp;
            if (PetStateManager.Instance.CurrentState == PetState.Working) StartWorkingGlow();
        }
    }

    private void StopWorkingGlow()
    {
        GlowStopInner.BeginAnimation(GradientStop.ColorProperty, null);
    }

    private void StartWorkingGlow()
    {
        var pulse = new ColorAnimation
        {
            From = StateGlowStyle.PeakColor(PetState.Working),
            To = StateGlowStyle.WorkingDimColor,
            Duration = TimeSpan.FromSeconds(StateGlowStyle.WorkingGlowHalfCycleSeconds),
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        Timeline.SetDesiredFrameRate(pulse, StateGlowStyle.WorkingGlowFramesPerSecond);
        GlowStopInner.BeginAnimation(GradientStop.ColorProperty, pulse, HandoffBehavior.SnapshotAndReplace);
    }

    private static Color LerpColor(Color c1, Color c2, double t)
    {
        byte a = (byte)(c1.A + (c2.A - c1.A) * t);
        byte r = (byte)(c1.R + (c2.R - c1.R) * t);
        byte g = (byte)(c1.G + (c2.G - c1.G) * t);
        byte b = (byte)(c1.B + (c2.B - c1.B) * t);
        return Color.FromArgb(a, r, g, b);
    }

    private static Point LerpPoint(Point p1, Point p2, double t)
    {
        return new Point(p1.X + (p2.X - p1.X) * t, p1.Y + (p2.Y - p1.Y) * t);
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
        PillBorder.CaptureMouse();
    }

    private void Pill_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging) return;

        Point currentMouse = PointToScreen(e.GetPosition(this));
        double deltaX = currentMouse.X - _dragStartMousePos.X;

        if (Math.Abs(deltaX) > 4)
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
        double pillHalfWidth = PillBorder.ActualWidth / 2.0;
        targetCenterX = Math.Clamp(targetCenterX, workArea.Left + 8.0 + pillHalfWidth, workArea.Right - 8.0 - pillHalfWidth);

        _currentPillCenterX = targetCenterX;
        PositionHostWindow(workArea.Top);
    }

    private void Pill_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;

        _isDragging = false;
        PillBorder.ReleaseMouseCapture();

        if (!_hasMovedBeyondThreshold)
        {
            if (PetStateManager.Instance.ActiveApproval?.Native is { } native)
            {
                AntigravityWindow.Focus(native.WindowProcessId);
                return;
            }
            // Counted as a click: toggle expanded on Working, or dismiss Done/Error
            if (PetStateManager.Instance.CurrentState == PetState.Working)
            {
                PetStateManager.Instance.ToggleExpanded();
            }
            else if (PetStateManager.Instance.CurrentState == PetState.Done || PetStateManager.Instance.CurrentState == PetState.Error)
            {
                PetStateManager.Instance.ResetToReady();
            }
        }
        else
        {
            SavePillPosition();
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
        double pillHalfWidth = PillBorder.ActualWidth > 0 ? PillBorder.ActualWidth / 2.0 : 50.0;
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
        PetStateManager.Instance.ResetToReady();
    }

    private void MenuTestWorkingCollapsed_Click(object sender, RoutedEventArgs e)
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        StopDemoUnlessCycling();
        PetStateManager.Instance.OnStatusMessage(new IpcMessage
        {
            Type = "status",
            State = PetState.Working,
            Title = "Compiling project",
            Project = "pod",
            ProjectPath = @"c:\Users\Shaurya\Code\pod",
            Detail = "Running: dotnet build --configuration Release"
        });
        PetStateManager.Instance.IsExpanded = false;
    }

    private void MenuTestWorkingExpanded_Click(object sender, RoutedEventArgs e)
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        StopDemoUnlessCycling();
        PetStateManager.Instance.OnStatusMessage(new IpcMessage
        {
            Type = "status",
            State = PetState.Working,
            Title = "Compiling project",
            Project = "pod",
            ProjectPath = @"c:\Users\Shaurya\Code\pod",
            Detail = "Running: dotnet build --configuration Release"
        });
        PetStateManager.Instance.IsExpanded = true;
    }

    private void MenuTestDone_Click(object sender, RoutedEventArgs e)
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        StopDemoUnlessCycling();
        PetStateManager.Instance.EditCount = 4;
        PetStateManager.Instance.OnDoneMessage(new IpcMessage
        {
            Type = "done",
            State = PetState.Done,
            Project = "pod",
            EditCount = 4,
            Detail = "Edited 4 files"
        });
    }

    private void MenuTestError_Click(object sender, RoutedEventArgs e)
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        StopDemoUnlessCycling();
        PetStateManager.Instance.OnDoneMessage(new IpcMessage
        {
            Type = "done",
            State = PetState.Error,
            Project = "pod",
            Detail = "dotnet build exited with code 1"
        });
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

    public void StartDemoCycle()
    {
        if (PetStateManager.Instance.PendingCount > 0) return;
        _demoStep = 0;
        _demoTimer?.Stop();
        _demoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5.8) };
        _demoTimer.Tick += (s, e) =>
        {
            _demoStep = (_demoStep + 1) % 6;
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
                        MenuTestDone_Click(this, new RoutedEventArgs());
                        break;
                    case 5:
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

    private void MenuResetPosition_Click(object sender, RoutedEventArgs e)
    {
        var workArea = GetCurrentWorkArea();
        _currentPillCenterX = workArea.Left + workArea.Width / 2.0;
        PositionHostWindow(workArea.Top);
        SavePillPosition();
    }

    private void MenuExit_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    #endregion
}
