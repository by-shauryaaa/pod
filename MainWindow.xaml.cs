using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Install;
using AgyPet.Ipc;
using AgyPet.Models;
using AgyPet.State;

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

    private const int MONITOR_DEFAULTTONEAREST = 2;

    private readonly NamedPipeServer _pipeServer = new();
    private BubbleWindow? _bubbleWindow;
    private bool _isDragging;

    public MainWindow()
    {
        InitializeComponent();

        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // Restore saved position for the anchored 120x120 circle
        var config = PetConfig.Load();
        if (config.Left >= 0 && config.Top >= 0 &&
            config.Left < SystemParameters.VirtualScreenWidth &&
            config.Top < SystemParameters.VirtualScreenHeight)
        {
            Left = config.Left;
            Top = config.Top;
        }
        else
        {
            // Default position: bottom right corner of primary work area
            Left = SystemParameters.WorkArea.Right - 150;
            Top = SystemParameters.WorkArea.Bottom - 150;
        }

        // Initialize dedicated BubbleWindow attached to this anchor
        _bubbleWindow = new BubbleWindow
        {
            Owner = this
        };
        _bubbleWindow.UpdatePosition(Left, Top, Width, Height);

        // Connect PetStateManager to PetCircle
        PetStateManager.Instance.PropertyChanged += StateManager_PropertyChanged;
        PetCircle.SetState(PetStateManager.Instance.CurrentState);

        // Start Named Pipe listener for Antigravity hooks
        _pipeServer.Start();
    }

    private void Window_LocationChanged(object? sender, EventArgs e)
    {
        _bubbleWindow?.UpdatePosition(Left, Top, Width, Height);
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        PetConfig.Save(Left, Top);
        _bubbleWindow?.Close();
        _pipeServer.Dispose();
    }

    private void StateManager_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PetStateManager.CurrentState))
        {
            PetCircle.SetState(PetStateManager.Instance.CurrentState);
        }
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            _isDragging = true;
            DragMove();
        }
    }

    private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDragging)
        {
            _isDragging = false;
            ApplyMagneticSnapping();
        }
    }

    private async void ApplyMagneticSnapping()
    {
        var pt = new POINT
        {
            X = (int)(Left + Width / 2),
            Y = (int)(Top + Height / 2)
        };
        IntPtr hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        Rect workArea = GetMonitorInfo(hMon, ref mi)
            ? new Rect(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right - mi.rcWork.Left, mi.rcWork.Bottom - mi.rcWork.Top)
            : new Rect(SystemParameters.WorkArea.Left, SystemParameters.WorkArea.Top, SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);

        const double snapThreshold = 55.0; // Trigger snap if within 55px of screen edge
        const double margin = 16.0;        // Resting margin from screen border

        double targetLeft = Left;
        double targetTop = Top;

        // Horizontal snapping
        double distLeft = Left - workArea.Left;
        double distRight = workArea.Right - (Left + Width);

        if (distLeft < snapThreshold && distLeft >= -50)
        {
            targetLeft = workArea.Left + margin;
        }
        else if (distRight < snapThreshold && distRight >= -50)
        {
            targetLeft = workArea.Right - Width - margin;
        }

        // Vertical snapping
        double distTop = Top - workArea.Top;
        double distBottom = workArea.Bottom - (Top + Height);

        if (distTop < snapThreshold && distTop >= -50)
        {
            targetTop = workArea.Top + margin;
        }
        else if (distBottom < snapThreshold && distBottom >= -50)
        {
            targetTop = workArea.Bottom - Height - margin;
        }

        // If target position differs from current, glide smoothly with ease-out cubic
        if (Math.Abs(targetLeft - Left) > 1 || Math.Abs(targetTop - Top) > 1)
        {
            double startLeft = Left;
            double startTop = Top;
            var sw = Stopwatch.StartNew();
            const double durationMs = 180.0;

            while (sw.ElapsedMilliseconds < durationMs)
            {
                double progress = sw.ElapsedMilliseconds / durationMs;
                // Ease-out cubic: 1 - (1 - t)^3
                double ease = 1.0 - Math.Pow(1.0 - progress, 3);
                Left = startLeft + (targetLeft - startLeft) * ease;
                Top = startTop + (targetTop - startTop) * ease;
                _bubbleWindow?.UpdatePosition(Left, Top, Width, Height);
                await Task.Delay(10);
            }
        }

        Left = targetLeft;
        Top = targetTop;
        PetConfig.Save(Left, Top);
        _bubbleWindow?.UpdatePosition(Left, Top, Width, Height);
    }

    private void ContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.ContextMenu menu)
        {
            UpdateMenuLabels(menu);
        }
    }

    private void UpdateMenuLabels(System.Windows.Controls.ContextMenu menu)
    {
        if (menu.Items.Count > 6 && menu.Items[6] is System.Windows.Controls.MenuItem hookItem)
        {
            bool installed = HookInstaller.IsInstalled();
            hookItem.Header = installed ? "Uninstall Global Hooks" : "Install Global Hooks";
        }
    }

    private void MenuInstallHooks_Click(object sender, RoutedEventArgs e)
    {
        if (HookInstaller.IsInstalled())
        {
            var (ok, msg) = HookInstaller.Uninstall();
            MessageBox.Show(msg, "Antigravity Pet", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        else
        {
            var (ok, msg) = HookInstaller.Install();
            MessageBox.Show(msg, "Antigravity Pet", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        if (sender is System.Windows.Controls.MenuItem item)
        {
            item.Header = HookInstaller.IsInstalled() ? "Uninstall Global Hooks" : "Install Global Hooks";
        }
    }

    private void MenuResetPosition_Click(object sender, RoutedEventArgs e)
    {
        Left = SystemParameters.WorkArea.Right - 150;
        Top = SystemParameters.WorkArea.Bottom - 150;
        PetConfig.Save(Left, Top);
        _bubbleWindow?.UpdatePosition(Left, Top, Width, Height);
    }

    private void MenuExit_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    // --- Demo & Test State Handlers ---
    private void MenuTestWorking_Click(object sender, RoutedEventArgs e)
    {
        PetStateManager.Instance.OnStatusMessage(new IpcMessage
        {
            Type = "status",
            State = PetState.Working,
            Title = "Compiling project",
            Project = "pod",
            ProjectPath = @"c:\Users\Shaurya\Code\pod",
            Text = "Running: dotnet build --configuration Release"
        });
    }

    private void MenuTestApproval_Click(object sender, RoutedEventArgs e)
    {
        var item = new ApprovalItem
        {
            Id = Guid.NewGuid().ToString(),
            ConversationId = Guid.NewGuid().ToString(),
            Project = "pod",
            ProjectPath = @"c:\Users\Shaurya\Code\pod",
            Title = "Run Command?",
            Tool = "run_command",
            Detail = "git push origin main --force"
        };
        PetStateManager.Instance.EnqueueApproval(item);
    }

    private void MenuTestDone_Click(object sender, RoutedEventArgs e)
    {
        PetStateManager.Instance.OnDoneMessage(new IpcMessage
        {
            Type = "done",
            State = PetState.Done,
            Project = "pod",
            Text = "Build succeeded with 0 warnings."
        });
    }

    private void MenuTestIdle_Click(object sender, RoutedEventArgs e)
    {
        PetStateManager.Instance.CurrentState = PetState.Idle;
        PetStateManager.Instance.CurrentTitle = "Ready";
        PetStateManager.Instance.CurrentDetail = "";
    }
}