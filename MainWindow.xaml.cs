using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using AgyPet.Config;
using AgyPet.Install;
using AgyPet.Ipc;
using AgyPet.Models;
using AgyPet.State;

namespace AgyPet;

public partial class MainWindow : Window
{
    private readonly NamedPipeServer _pipeServer = new();
    private bool _isDragging;

    public MainWindow()
    {
        InitializeComponent();

        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // Restore saved position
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
            // Default position: bottom right of primary work area
            Left = SystemParameters.WorkArea.Right - 220;
            Top = SystemParameters.WorkArea.Bottom - 200;
        }

        // Connect PetStateManager to PetCircle
        PetStateManager.Instance.PropertyChanged += StateManager_PropertyChanged;
        PetCircle.SetState(PetStateManager.Instance.CurrentState);

        // Start Named Pipe listener for Antigravity hooks
        _pipeServer.Start();

    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        PetConfig.Save(Left, Top);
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
        // Check if the click came from interactive elements like buttons
        if (e.OriginalSource is DependencyObject dep)
        {
            // Allow clicking buttons without starting window drag
            var parentBtn = FindParent<System.Windows.Controls.Button>(dep);
            if (parentBtn != null) return;
        }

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
            PetConfig.Save(Left, Top);
        }
    }

    private static T? FindParent<T>(DependencyObject child) where T : DependencyObject
    {
        DependencyObject? parent = child;
        while (parent != null)
        {
            if (parent is T typed) return typed;
            parent = System.Windows.Media.VisualTreeHelper.GetParent(parent);
        }
        return null;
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
        if (menu.Items.Count > 7 && menu.Items[7] is System.Windows.Controls.MenuItem hookItem)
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
        Left = SystemParameters.WorkArea.Right - 220;
        Top = SystemParameters.WorkArea.Bottom - 200;
        PetConfig.Save(Left, Top);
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