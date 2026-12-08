using System;

using System.Collections.Generic;

using System.ComponentModel;

using System.Diagnostics;

using System.Linq;

using System.Runtime.InteropServices;

using System.Threading.Tasks;

using System.Windows;

using System.Windows.Controls;

using System.Windows.Controls.Primitives;

using System.Windows.Input;

using System.Windows.Interop;

using System.Windows.Media;

using System.Windows.Threading;

using AgyPet.Config;

using AgyPet.Controls;

using AgyPet.Install;

using AgyPet.Ipc;

using AgyPet.Models;

using AgyPet.Modules;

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

    private const double EdgeMargin = 8.0;



    public static MainWindow? Instance { get; private set; }



    private readonly NamedPipeServer _pipeServer = new();

    private readonly NativeApprovalMonitor _nativeApprovals = new();

    public Task<bool> AnswerNativeApprovalAsync(NativeApproval approval, bool allow) => _nativeApprovals.RespondAsync(approval, allow);



    // Desired shell centre in screen DIPs; the shell is clamped to the work area around it.

    private double _currentPillCenterX;

    private Rect _workArea;

    private double _windowLeft;

    private bool _isDragging;

    private Point _dragStartMousePos;

    private double _dragStartPillCenterX;

    private bool _hasMovedBeyondThreshold;

    private PodCardHost? _pressedCard;

    private UserPreferenceChangedEventHandler? _userPreferenceChangedHandler;



    // Module cards, left to right in registry order.

    private readonly List<PodCardHost> _cards = new();

    public IReadOnlyList<PodCardHost> Cards => _cards;

    public PodCardHost? GetCard(string moduleId) => _cards.FirstOrDefault(c => c.Module.Id == moduleId);



    // Animation loop shared by all cards.

    private bool _isRendering;

    private readonly Stopwatch _frameClock = new();

    public bool IsAnimating => _isRendering;



    // Anchoring: while a card shows pointer-critical UI (an approval), it keeps its screen

    // position and the shell grows or shrinks on the other side.

    private PodCardHost? _anchorCard;

    private int _anchorIndex = -1;

    private double _anchorRelX; // Anchored card's left edge relative to _currentPillCenterX.

    private double _anchorBlend; // 0 = centred layout, 1 = anchored layout.



    // Demo cycling

    private DispatcherTimer? _demoTimer;
    private readonly DispatcherTimer _pauseTimer = new();

    private int _demoStep = 0;

    private bool _isApplyingDemo;



    public bool IsDemoCycling => _demoTimer?.IsEnabled == true;

    public void StopDemoCycle()

    {

        _demoTimer?.Stop();

        _isApplyingDemo = false;

    }



    private Views.SettingsWindow? _settingsWindow;

    private Views.PodSettings.PodSettingsWindow? _podSettingsWindow;

    private TrayIconManager? _trayIconManager;



    public void OpenSettingsWindow(string? targetPage = null)

    {

        var (pageId, anchor) = Views.PodSettings.PodSettingsWindow.NormalizePageId(targetPage);



        if (_podSettingsWindow == null)

        {

            _podSettingsWindow = new Views.PodSettings.PodSettingsWindow();

            _podSettingsWindow.Closed += (s, e) => _podSettingsWindow = null;

            _podSettingsWindow.NavigateTo(pageId, anchor);

            _podSettingsWindow.Show();

        }

        else

        {

            _podSettingsWindow.NavigateTo(pageId, anchor);

            if (_podSettingsWindow.WindowState == WindowState.Minimized)

                _podSettingsWindow.WindowState = WindowState.Normal;

        }



        try

        {

            _podSettingsWindow.Topmost = true;

            _podSettingsWindow.Topmost = false;

            _podSettingsWindow.Activate();

            _podSettingsWindow.Focus();



            IntPtr hwnd = new WindowInteropHelper(_podSettingsWindow).EnsureHandle();

            if (hwnd != IntPtr.Zero)

            {

                ShowWindow(hwnd, SW_RESTORE);

                BringWindowToTop(hwnd);

                SetForegroundWindow(hwnd);

            }

        }

        catch { }

    }



    public void OpenClassicSettingsWindow(string? targetPage = null)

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



    public MainWindow()

    {

        Instance = this;

        if (Application.Current != null) Application.Current.MainWindow = this;

        InitializeComponent();



        _workArea = SystemParameters.WorkArea;

        _currentPillCenterX = _workArea.Left + _workArea.Width / 2.0;

        Width = Math.Ceiling(2 * GetMaxShellWidth() + 32.0);

        _windowLeft = _currentPillCenterX - Width / 2.0;

        Left = _windowLeft;

        Top = _workArea.Top;



        foreach (var module in ModuleRegistry.Modules.OfType<IPodCardModule>())

        {

            var card = new PodCardHost(module, () => _demoTimer?.IsEnabled != true && !_isDragging

                && !_launcher.IsOpen && _launcher.Corner == PodLauncherCorner.None && _pendingCorner == PodLauncherCorner.None,

                () => _demoTimer?.IsEnabled != true && !_isDragging);

            card.Gate = MayApplyPresentation;

            card.MorphStarted += (s, e) => OnCardMorphStarted();

            card.AppliedChanged += (s, e) => OnCardCriticalChanged((PodCardHost)s!);

            _cards.Add(card);

            PodCanvas.Children.Add(card);

        }



        foreach (var card in _cards)

        {

            card.Initialize();

            if (card.Applied.HoldsPointerCriticalUi) OnCardCriticalChanged(card);

        }

        InitializeLauncher();

        InitializeAod();
        InitializeSnow();
        InitializeFestive();
        InitializeEdgeLight();

        UpdateShellLayout();

        UpdateHostHeight(false);



        Loaded += MainWindow_Loaded;

        Closing += MainWindow_Closing;

    }



    // Widest possible shell: every card module at its normal width.

    private static double GetMaxShellWidth()

    {

        var cards = ModuleRegistry.Modules.OfType<IPodCardModule>().ToList();

        if (cards.Count == 0) return PodVisualSpec.ShellWidthCollapsedIdle;

        return cards.Sum(m => PodVisualSpec.GetNormalCardWidth(m.NormalSize))

            + PodVisualSpec.CardGap * (cards.Count - 1)

            + 2 * PodVisualSpec.CardInsetX;

    }



    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)

    {

        base.OnRenderSizeChanged(sizeInfo);

        if (sizeInfo.WidthChanged)

        {

            _windowLeft = _currentPillCenterX - ActualWidth / 2.0;

            Left = _windowLeft;

            UpdateShellLayout();

        }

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

        GlobalHotkeys.Attach(hwnd);
        PrivacyShortcut.Initialize();
        InitializeDisplays();
        UpdateCheck.RunDailyIfDue();

    }



    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)

    {

        const int WM_NCHITTEST = 0x0084;

        const int HTTRANSPARENT = -1;

        const int HTCLIENT = 1;



        if (msg == GlobalHotkeys.WM_HOTKEY)

        {

            handled = GlobalHotkeys.Dispatch(wParam.ToInt32());

            return IntPtr.Zero;

        }



        if (msg == WM_NCHITTEST && ShellBorder.IsLoaded)

        {

            int screenX = unchecked((short)(long)lParam);

            int screenY = unchecked((short)((long)lParam >> 16));

            Point clientPt = PointFromScreen(new Point(screenX, screenY));

            handled = true;

            return IsPointOnPod(clientPt) ? (IntPtr)HTCLIENT : (IntPtr)HTTRANSPARENT; // Let clicks pass through empty window space.

        }

        return IntPtr.Zero;

    }



    private bool IsPointOnPod(Point clientPt)

    {

        if (_launcherView.Visibility == Visibility.Visible && IsInside(_launcherView, clientPt)) return true;

        if (!_aodOverCards && ShellBorder.Visibility == Visibility.Visible && IsInside(ShellBorder, clientPt)) return true;

        if (_aodTarget && _aodView.Visibility == Visibility.Visible && IsInside(_aodView, clientPt)) return true;

        // The expanded mini hangs below the shell, so test it separately or the pointer falls through it.

        if (_aodTarget && _aodView.IsAnyMiniExpanded && IsInside(_aodView.ExpandedFrame, clientPt)) return true;

        foreach (var card in _cards.Where(_ => !_launcher.IsOpen && !_aodOverCards))

        {

            if (card.Visibility == Visibility.Visible && IsInside(card, clientPt)) return true;

        }

        return false;

    }



    private bool IsInside(Border border, Point clientPt)

    {

        Point pos = border.TranslatePoint(new Point(0, 0), this);

        var rect = new Rect(pos.X, pos.Y, border.ActualWidth, border.ActualHeight);

        return IsPointInsideRoundedRect(clientPt, rect, border.CornerRadius);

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
        _pauseTimer.Tick += (_, _) => PodPause.Resume();
        PodPause.Changed += OnPodPauseChanged;



        var config = PetConfig.Load();

        _workArea = SystemParameters.WorkArea;



        if (config.XFraction >= 0.0 && config.XFraction <= 1.0)

        {

            _currentPillCenterX = _workArea.Left + _workArea.Width * config.XFraction;

        }

        else

        {

            _currentPillCenterX = _workArea.Left + _workArea.Width / 2.0;

        }



        ClampPillPosition(_workArea);

        PositionHostWindow(_workArea.Top);

        UpdateWindowVisibility();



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

        _trayIconManager = new TrayIconManager(this, () => OpenSettingsWindow(), () => Close(), OnTrayClicked);

        _trayIconManager.Initialize();

        _trayIconManager.SetVisible(config.ShowTrayIcon);



        SettingsService.Instance.ConfigChanged += (s, cfg) => Dispatcher.Invoke(() => ApplySettings(cfg));



        foreach (var module in ModuleRegistry.Modules.OfType<IModuleLifecycle>()) module.Start();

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



    public void SnapToPreset(string preset, Rect? area = null)

    {

        Rect workArea = area ?? WorkAreaAt(new Point(_currentPillCenterX, Top));

        _workArea = workArea;



        double pillHalfWidth = CurrentShellHalfWidth();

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

            // Flush with the right edge; ClampCenter keeps it there as the shell resizes.

            _currentPillCenterX = workArea.Right - pillHalfWidth;

        }



        ClampPillPosition(workArea);

        PositionHostWindow(workArea.Top);

        SavePillPosition();

    }



    private void MainWindow_Closing(object? sender, CancelEventArgs e)

    {

        DisposeLauncher();
        PrivacyShortcut.Dispose();

        SavePillPosition();

        _demoTimer?.Stop();

        if (_userPreferenceChangedHandler != null)

        {

            SystemEvents.UserPreferenceChanged -= _userPreferenceChangedHandler;

            _userPreferenceChangedHandler = null;

        }

        _trayIconManager?.Dispose();

        PodPause.Changed -= OnPodPauseChanged;
        _pauseTimer.Stop();
        _settingsWindow?.Close();

        StopRendering();

        foreach (var module in ModuleRegistry.Modules.OfType<IModuleLifecycle>()) module.Stop();

        _pipeServer.Dispose();

        _nativeApprovals.Dispose();

    }



    #region Shell layout and animation



    private void OnCardMorphStarted()

    {

        UpdateHostHeight(true);

        UpdateWindowVisibility();

        StartRendering();

    }



    private void OnCardCriticalChanged(PodCardHost card)

    {

        if (card.Applied.HoldsPointerCriticalUi)

        {

            if (_launcher.IsOpen) CloseModuleDrawer();

            _launcherMorphClock.Reset();

            if (_anchorCard != null) return;

            _anchorCard = card;

            _anchorIndex = _cards.IndexOf(card);

            // Anchor where the centred layout will settle, then hold it there.

            var (offsets, shellWidth) = ComputeOffsets(c => c.Applied.Visibility == CardVisibility.Hidden ? 0.0 : c.TargetWidth);

            double settledLeft = CenteredLeft(shellWidth);

            _anchorRelX = settledLeft + PodVisualSpec.CardInsetX + offsets[_anchorIndex] - _currentPillCenterX;

        }

        else if (_anchorCard == card)

        {

            _anchorCard = null;

            // Apply anything held back while anchored; the release animates back to centred.

            foreach (var other in _cards.Where(c => c.HasPendingChange)) other.Refresh();

        }

        StartRendering();

    }



    // Holds back a card change that cannot fit while another card is anchored.

    private bool MayApplyPresentation(PodCardHost card, CardPresentation presentation)

    {

        if (_aodView.IsAnyMiniExpanded && presentation.Visibility != CardVisibility.Hidden) return false;

        if (_anchorCard == null || card == _anchorCard) return true;

        var (offsets, shellWidth) = ComputeOffsets(c => c == card

            ? PodVisualSpec.GetCardWidth(presentation.Visibility, c.Module.NormalSize)

            : c.Applied.Visibility == CardVisibility.Hidden ? 0.0 : c.TargetWidth);

        double left = _currentPillCenterX + _anchorRelX - PodVisualSpec.CardInsetX - offsets[_anchorIndex];

        return left >= _workArea.Left + EdgeMargin - 0.5 && left + shellWidth <= _workArea.Right - RightMargin + 0.5;

    }



    // Card offsets from the shell's inner left edge; gaps fade in with each card's width.

    private (double[] offsets, double shellWidth) ComputeOffsets(Func<PodCardHost, double> widthOf)

    {

        var offsets = new double[_cards.Count];

        double x = 0;

        bool any = false;

        for (int i = 0; i < _cards.Count; i++)

        {

            double w = Math.Max(0.0, widthOf(_cards[i]));

            if (any && w > 0) x += PodVisualSpec.CardGap * Math.Min(1.0, w / PodVisualSpec.CardWidthCollapsedIdle);

            offsets[i] = x;

            x += w;

            if (w > 0.01) any = true;

        }

        return (offsets, any ? x + 2 * PodVisualSpec.CardInsetX : 0.0);

    }



    private double ClampCenter(double center, double shellWidth)

    {

        double min = _workArea.Left + EdgeMargin + shellWidth / 2.0;

        double max = _workArea.Right - RightMargin - shellWidth / 2.0;

        return min > max ? _workArea.Left + _workArea.Width / 2.0 : Math.Clamp(center, min, max);

    }



    // The Top right preset sits flush against the screen's right edge.

    private static double RightMargin => SettingsService.Instance.PositionPreset == "Top right" ? 0.0 : EdgeMargin;



    private double CenteredLeft(double shellWidth) => ClampCenter(_currentPillCenterX, shellWidth) - shellWidth / 2.0;



    private double CurrentShellHalfWidth() =>

        (ShellBorder.Width > 0 && !double.IsNaN(ShellBorder.Width) ? ShellBorder.Width : PodVisualSpec.ShellWidthDefault) / 2.0;



    private void UpdateShellLayout()

    {

        var (offsets, shellWidth) = ComputeOffsets(c => c.Visibility == Visibility.Visible ? c.Width : 0.0);

        shellWidth = LauncherShellWidth(shellWidth);

        double left = CenteredLeft(shellWidth);

        if (_anchorBlend > 0 && _anchorIndex >= 0)

        {

            double anchoredLeft = _currentPillCenterX + _anchorRelX - PodVisualSpec.CardInsetX - offsets[_anchorIndex];

            double t = _anchorBlend * _anchorBlend * (3 - 2 * _anchorBlend); // Smoothstep.

            left += (anchoredLeft - left) * t;

        }



        double local = left - _windowLeft;

        ShellBorder.Visibility = shellWidth > 0 ? Visibility.Visible : Visibility.Collapsed;

        ShellBorder.Width = Math.Max(0.0, shellWidth);

        Canvas.SetLeft(ShellBorder, local);

        for (int i = 0; i < _cards.Count; i++)

        {

            // Keep live presentations/lifecycles running while displaying manual access in their place.

            _cards[i].Opacity = _launcher.IsOpen || _aodOverCards ? 0 : 1;

            _cards[i].IsHitTestVisible = !_launcher.IsOpen && !_aodOverCards;

            Canvas.SetLeft(_cards[i], local + PodVisualSpec.CardInsetX + offsets[i]);

            Canvas.SetTop(_cards[i], PodVisualSpec.CardInsetY);

        }

        UpdateLauncherLayout();

        PositionAod();

    }



    // Expanded cards overflow below the fixed shell, so the transparent host grows to fit.

    private void UpdateHostHeight(bool includeCurrent)

    {

        double tallest = PodVisualSpec.CardHeightCollapsed;

        foreach (var card in _cards.Where(c => !_launcher.IsOpen && c.Visibility == Visibility.Visible))

        {

            tallest = Math.Max(tallest, card.TargetHeight);

            if (includeCurrent) tallest = Math.Max(tallest, card.Height);

        }

        if (_aodTarget && _aodView.ExpandedMiniHeight > 0)

        {

            tallest = Math.Max(tallest, _aodView.ExpandedMiniHeight);

        }

        Height = Math.Max(220.0, tallest + 19.0);

        if (_launcher.IsOpen)

            Height = Math.Max(Height, Math.Max(_launcherHeight, _launcherTargetHeight) + 19.0);

    }



    // With nothing to show (e.g. Antigravity disabled and no calendar event) the pod hides, unless the AOD shows instead.

    private void UpdateWindowVisibility()

    {

        EvaluateAod();

        if (!IsLoaded) return;

        bool anyVisible = (_cards.Any(c => c.Visibility == Visibility.Visible) || _launcher.IsOpen || _aodTarget || _aodProgress > 0) && !IsPodHidden();

        if (anyVisible && Visibility != Visibility.Visible) Show();

        else if (!anyVisible && Visibility == Visibility.Visible) Hide();

    }



    private void StartRendering()

    {

        if (_isRendering) return;

        _isRendering = true;

        _frameClock.Restart();

        CompositionTarget.Rendering += OnRendering;

    }



    private void StopRendering()

    {

        if (!_isRendering) return;

        _isRendering = false;

        CompositionTarget.Rendering -= OnRendering;

    }



    private void OnRendering(object? sender, EventArgs e)

    {

        double dt = _frameClock.Elapsed.TotalMilliseconds;

        _frameClock.Restart();



        bool animating = TickLauncherRadius();

        foreach (var card in _cards) animating |= card.Tick();

        animating |= TickAod(dt);



        double blendTarget = _anchorCard != null ? 1.0 : 0.0;

        if (_anchorBlend != blendTarget)

        {

            double step = PodMotion.Morphs ? dt / PodCardHost.MorphDurationMs : 1.0;

            _anchorBlend = blendTarget > _anchorBlend ? Math.Min(1.0, _anchorBlend + step) : Math.Max(0.0, _anchorBlend - step);

            animating |= _anchorBlend != blendTarget;

        }

        if (_anchorCard == null && _anchorBlend == 0) _anchorIndex = -1;



        UpdateShellLayout();

        animating |= _launcherMorphClock.IsRunning;



        if (!animating)

        {

            StopRendering();

            UpdateHostHeight(false);

            UpdateWindowVisibility();

        }

    }



    #endregion



    #region Drag & Top-Edge Docking



    private void Pill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)

    {

        if (e.OriginalSource is DependencyObject drawerSource && FindParent<PodLauncherView>(drawerSource) != null) return;

        // Ignore if clicking a button inside a card

        if (e.OriginalSource is DependencyObject dep && FindParent<ButtonBase>(dep) != null)

        {

            return;

        }



        _pressedCard = e.OriginalSource is DependencyObject source ? FindParent<PodCardHost>(source) : null;

        _pressedMini = e.OriginalSource is DependencyObject miniSource ? FindParent<MiniView>(miniSource) : null;

        _isDragging = true;

        _dragStartMousePos = ScreenPointDips(e.GetPosition(this));

        _dragStartPillCenterX = _currentPillCenterX;

        _hasMovedBeyondThreshold = false;

        PodHost.CaptureMouse();

    }



    private void Pill_MouseMove(object sender, MouseEventArgs e)

    {

        TrackLauncherEdge(e.GetPosition(this));

        if (!_isDragging) return;

        if (!SettingsService.Instance.AllowDragging) return;



        Point currentMouse = ScreenPointDips(e.GetPosition(this));

        double deltaX = currentMouse.X - _dragStartMousePos.X;

        double deltaY = currentMouse.Y - _dragStartMousePos.Y;



        if (Math.Abs(deltaX) > 4 || Math.Abs(deltaY) > 4)

        {

            _hasMovedBeyondThreshold = true;

            if (_launcher.IsOpen) CloseModuleDrawer();

            _launcherRevealTimer.Stop();

            _pendingCorner = PodLauncherCorner.None;

            SetLauncherCorner(PodLauncherCorner.None);

        }



        double targetCenterX = _dragStartPillCenterX + deltaX;



        // Determine current monitor under cursor

        Rect workArea = WorkAreaAt(currentMouse);

        _workArea = workArea;



        // Magnetic center: ease to exact monitor center within 24px

        double monitorCenter = workArea.Left + workArea.Width / 2.0;

        if (Math.Abs(targetCenterX - monitorCenter) < 24.0)

        {

            targetCenterX = monitorCenter;

        }



        // Clamp pill so it stays on screen with 8px margin

        double pillHalfWidth = CurrentShellHalfWidth();

        targetCenterX = Math.Clamp(targetCenterX, workArea.Left + EdgeMargin + pillHalfWidth, workArea.Right - EdgeMargin - pillHalfWidth);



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

            // Expandable minis open on hover (AodView); a click is the mini's own action.

            if (_pressedMini != null) _pressedMini.Provider.OnMiniClicked();

            else

            {

                // A click on the shell itself goes to the first visible card, as before.

                var target = _pressedCard ?? _cards.FirstOrDefault(c => c.Visibility == Visibility.Visible);

                target?.Module.OnCardClicked();

            }

        }

        else

        {

            SavePillPosition();

            var workArea = _workArea;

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

        _pressedCard = null;

        _pressedMini = null;

    }



    private void PositionHostWindow(double workAreaTop)

    {

        _windowLeft = _currentPillCenterX - Width / 2.0;

        Left = _windowLeft;

        Top = workAreaTop;

        UpdateShellLayout();

    }



    private void ClampPillPosition(Rect workArea)

    {

        double pillHalfWidth = CurrentShellHalfWidth();

        _currentPillCenterX = Math.Clamp(_currentPillCenterX, workArea.Left + EdgeMargin + pillHalfWidth, workArea.Right - RightMargin - pillHalfWidth);

    }



    private Rect GetCurrentWorkArea() => WorkAreaAt(new Point(_currentPillCenterX, Top + 10));



    // Win32 monitor rects are physical pixels; the pod is laid out in WPF units (DIPs).

    // Mixing them pushed presets right (and "Top right" off-screen) whenever display scaling was above 100%.

    private Rect WorkAreaAt(Point dips)

    {

        var target = PresentationSource.FromVisual(this)?.CompositionTarget;

        if (target == null) return SystemParameters.WorkArea;

        Point device = target.TransformToDevice.Transform(dips);

        var pt = new POINT { X = (int)Math.Round(device.X), Y = (int)Math.Round(device.Y) };

        IntPtr hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);

        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };

        if (!GetMonitorInfo(hMon, ref mi)) return SystemParameters.WorkArea;

        var fromDevice = target.TransformFromDevice;

        return new Rect(fromDevice.Transform(new Point(mi.rcWork.Left, mi.rcWork.Top)),

            fromDevice.Transform(new Point(mi.rcWork.Right, mi.rcWork.Bottom)));

    }



    private Point ScreenPointDips(Point local)

    {

        Point device = PointToScreen(local);

        var target = PresentationSource.FromVisual(this)?.CompositionTarget;

        return target == null ? device : target.TransformFromDevice.Transform(device);

    }



    private void SavePillPosition()

    {

        var workArea = GetCurrentWorkArea();

        double xFraction = (workArea.Width > 0) ? (_currentPillCenterX - workArea.Left) / workArea.Width : 0.5;

        PetConfig.Save(xFraction, 0, Left, Top, 0.6);

    }



    private static T? FindParent<T>(DependencyObject child) where T : DependencyObject

    {

        DependencyObject? current = child;

        while (current != null && current is not T)

        {

            current = current is Visual or System.Windows.Media.Media3D.Visual3D

                ? VisualTreeHelper.GetParent(current)

                : LogicalTreeHelper.GetParent(current);

        }

        return current as T;

    }



    #endregion



    #region Context Menu & State Tests



    private void PodHost_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        PodCardHost? card = null;
        if (e.OriginalSource is DependencyObject dep)
        {
            var cur = dep;
            while (cur != null && cur is not PodCardHost)
            {
                cur = VisualTreeHelper.GetParent(cur);
            }
            card = cur as PodCardHost;
        }

        ThemeHelper.ApplyMenuTheme(Application.Current.Resources);
        var menu = AgyPet.Controls.PodMenus.BuildPod(this, card?.Module);
        PodHost.ContextMenu = menu;
    }

    private void OnPodPauseChanged(object? sender, EventArgs e)
    {
        _pauseTimer.Stop();
        if (PodPause.Until is { } until && until != DateTime.MaxValue)
        {
            var remaining = until - PodPause.Clock();
            if (remaining > TimeSpan.Zero)
            {
                _pauseTimer.Interval = remaining;
                _pauseTimer.Start();
            }
            else
            {
                PodPause.Resume();
            }
        }

        string desc = PodPause.Describe();
        string tip = string.IsNullOrEmpty(desc) ? "agPod" : $"agPod · {desc}";
        _trayIconManager?.SetTooltip(tip);

        UpdateWindowVisibility();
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

