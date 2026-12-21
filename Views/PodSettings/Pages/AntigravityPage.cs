using System;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Install;
using AgyPet.Native;
using AgyPet.State;
using AgyPet.Utils;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class AntigravityPage : SettingsPage
{
    public override string Id => "antigravity";

    private readonly Action<string> _navigate;
    private readonly StackPanel _mainStack;
    private readonly CheckBox _enableSwitch;

    // Connection controls
    private Border _hookPill = null!;
    private Path _hookPillIcon = null!;
    private TextBlock _hookPillText = null!;
    private TextBlock _hookStatusTb = null!;
    private bool _notInstalled;
    private System.Windows.Controls.Button _repairBtn = null!;
    private System.Windows.Controls.Button _actionBtn = null!;
    private TextBlock _versionTb = null!;

    // Card controls
    private TextBlock _approvalStatusTb = null!;
    private ComboBox _feedStepsSelect = null!;

    // Notifications controls
    private ComboBox _longTaskSelect = null!;

    // Preview section
    private StackPanel? _previewSection;
    private CheckBox? _cycleSwitch;

    private bool _loading;

    private static readonly (int Steps, string Label)[] StepChoices =
    {
        (1, "1 line"),
        (2, "2 lines"),
        (3, "3 lines"),
        (4, "4 lines")
    };

    private static readonly (int Seconds, string Label)[] LongTaskChoices =
    {
        (60, "1 minute"),
        (120, "2 minutes"),
        (300, "5 minutes"),
        (600, "10 minutes")
    };

    public AntigravityPage(Action<string> navigate)
    {
        _navigate = navigate;

        var modInfo = new ModInfo(
            "antigravity",
            "Antigravity",
            "Agent progress, approvals and results. Optional: nothing else in agPod needs it.",
            ModColors.Antigravity,
            SettingsIcons.Antigravity);

        _enableSwitch = (CheckBox)SettingsUi.Switch(SettingsService.Instance.EnableAntigravity, on =>
        {
            if (_loading) return;
            SettingsService.Instance.EnableAntigravity = on;
        }, "Enable Antigravity");

        var (root, body) = SettingsUi.ModPage(modInfo, _enableSwitch);
        _mainStack = body;
        Content = root;

        if (!AntigravityProbe.IsInstalled() && !HookInstaller.IsInstalled())
        {
            // Nothing to connect to: say so instead of showing hook controls that can't work.
            _notInstalled = true;
            _enableSwitch.IsEnabled = false;
            _mainStack.Children.Add(SettingsUi.Card(SettingsUi.Row("Antigravity isn't installed on this PC",
                "This mod shows what Google Antigravity's agent is doing. Install Antigravity, then come back and switch it on.")));
            return;
        }

        BuildConnectionSection();
        BuildCardSection();
        BuildNotificationsSection();
        BuildRecordsSection();
        BuildPreviewStatesSection();

        RefreshHookStatus();
        RefreshApprovalStatus();
    }

    private void BuildConnectionSection()
    {
        // Status pill beside title
        _hookPill = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var pillStack = new StackPanel { Orientation = Orientation.Horizontal };
        _hookPillIcon = new Path
        {
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0)
        };
        _hookPillText = SettingsUi.CreateTextBlock("", 11, FontWeights.SemiBold, "Ps.Text");
        _hookPillText.VerticalAlignment = VerticalAlignment.Center;
        pillStack.Children.Add(_hookPillIcon);
        pillStack.Children.Add(_hookPillText);
        _hookPill.Child = pillStack;

        var titlePanel = new StackPanel { Orientation = Orientation.Horizontal };
        var titleTb = SettingsUi.CreateTextBlock("Global hooks", 14, FontWeights.SemiBold, "Ps.Text");
        titlePanel.Children.Add(titleTb);
        titlePanel.Children.Add(_hookPill);

        _hookStatusTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");

        _repairBtn = SettingsUi.Button("Repair", RepairHooks);
        _actionBtn = SettingsUi.Button("Install", ToggleInstallHooks);

        var hookRow = SettingsUi.Row("Global hooks", _hookStatusTb, _repairBtn, _actionBtn);

        // Replace the title with titlePanel in the grid
        if (hookRow.Child is Grid grid)
        {
            var textStack = grid.Children.OfType<StackPanel>().FirstOrDefault();
            if (textStack != null && textStack.Children.Count > 0 && textStack.Children[0] is TextBlock oldTitle)
            {
                textStack.Children.RemoveAt(0);
                textStack.Children.Insert(0, titlePanel);
            }
        }

        _versionTb = SettingsUi.CreateTextBlock($"Detected version {AntigravityProbe.DetectVersion()}", 12, FontWeights.Medium, "Ps.TextSecondary");
        var versionRow = SettingsUi.Row("Antigravity", _versionTb);

        var card = SettingsUi.Card(hookRow, versionRow);
        var hookSec = SettingsUi.Section("CONNECTION", card); hookSec.Tag = "hooks"; _mainStack.Children.Add(hookSec);
    }

    private void RefreshHookStatus()
    {
        if (_notInstalled) return;
        bool installed = HookInstaller.IsInstalled();
        var (statusText, _) = HookInstaller.GetDetailedStatus(PetStateManager.Instance.LastHookEventTime);
        _hookStatusTb.Text = statusText;

        if (installed)
        {
            _hookPill.Background = new SolidColorBrush(Color.FromRgb(0x0B, 0xDA, 0x51));
            _hookPillIcon.Data = SettingsIcons.StatusOk;
            _hookPillIcon.Fill = Brushes.Black;
            _hookPillText.Text = "Installed";
            _hookPillText.Foreground = Brushes.Black;

            _actionBtn.Content = "Uninstall";
            _actionBtn.SetResourceReference(FrameworkElement.StyleProperty, "PsButtonDanger");
        }
        else
        {
            _hookPill.SetResourceReference(Border.BackgroundProperty, "Ps.TagBg");
            _hookPillIcon.Data = SettingsIcons.StatusProblem;
            _hookPillIcon.SetResourceReference(Path.FillProperty, "Ps.Text");
            _hookPillText.Text = "Not installed";
            _hookPillText.SetResourceReference(TextBlock.ForegroundProperty, "Ps.Text");

            _actionBtn.Content = "Install";
            _actionBtn.SetResourceReference(FrameworkElement.StyleProperty, "PsButtonPrimary");
        }
    }

    private void RepairHooks()
    {
        var (ok, msg) = HookInstaller.Install();
        RefreshHookStatus();
        var win = Window.GetWindow(this);
        MessageBox.Show(win, msg, ok ? "Hooks Repaired" : "Repair Failed", MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void ToggleInstallHooks()
    {
        var win = Window.GetWindow(this);
        if (HookInstaller.IsInstalled())
        {
            if (MessageBox.Show(win, "Remove the hooks? This switches the Antigravity mod off; switch it back on to reconnect.",
                    "agPod", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            SettingsService.Instance.EnableAntigravity = false;
            if (HookInstaller.IsInstalled()) HookInstaller.Uninstall();
        }
        else
        {
            SettingsService.Instance.EnableAntigravity = true;
            var (ok, msg) = HookInstaller.IsInstalled() ? (true, "Connected to Antigravity.") : HookInstaller.Install();
            MessageBox.Show(win, msg, "agPod", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        RefreshHookStatus();
    }

    private void BuildCardSection()
    {
        var s = SettingsService.Instance;

        // Approve in the pod
        _approvalStatusTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");
        var approveSwitch = SettingsUi.Switch(s.EnableNativeApprovals, on =>
        {
            if (_loading) return;
            SettingsService.Instance.EnableNativeApprovals = on;
            RefreshApprovalStatus();
        }, "Approve in the pod");

        var approveRow = SettingsUi.Row(
            "Approve in the pod",
            "Allow and Deny buttons right on the card",
            approveSwitch);

        if (approveRow.Child is Grid grid)
        {
            var textStack = grid.Children.OfType<StackPanel>().FirstOrDefault();
            if (textStack != null && textStack.Children.Count > 1)
            {
                textStack.Children.Add(_approvalStatusTb);
            }
        }

        // Steps shown while working
        int currentSteps = Math.Clamp(s.MaxVisibleFeedSteps, 1, 4);
        _feedStepsSelect = SettingsUi.Select(
            StepChoices,
            currentSteps,
            val =>
            {
                if (_loading) return;
                SettingsService.Instance.MaxVisibleFeedSteps = val;
            },
            "Steps shown while working");

        var stepsRow = SettingsUi.Row(
            "Steps shown while working",
            "Lines of agent progress under the task title",
            _feedStepsSelect);

        // Animate colours while working
        var animColorsRow = SettingsUi.Row(
            "Animate colours while working",
            "Off keeps the card still. Windows' Animation effects setting also turns this off.",
            SettingsUi.Switch(s.AntigravityAnimatedGradient, on =>
            {
                if (_loading) return;
                SettingsService.Instance.AntigravityAnimatedGradient = on;
            }, "Animate colours while working"));

        // Warn about risky commands
        var riskyRow = SettingsUi.Row(
            "Warn about risky commands",
            "Highlight commands that delete files or change the system",
            SettingsUi.Switch(s.EnableDangerousCommandWarnings, on =>
            {
                if (_loading) return;
                SettingsService.Instance.EnableDangerousCommandWarnings = on;
            }, "Warn about risky commands"));

        var hideIdleRow = SettingsUi.Row(
            "Hide when idle",
            "The card leaves two minutes after a task finishes, until work starts again",
            SettingsUi.Switch(SettingsService.Instance.AntigravityHideWhenIdle, on =>
            {
                if (_loading) return;
                SettingsService.Instance.AntigravityHideWhenIdle = on;
            }, "Hide when idle"));

        var card = SettingsUi.Card(approveRow, stepsRow, animColorsRow, riskyRow, hideIdleRow);
        var cardSec = SettingsUi.Section("CARD", card); cardSec.Tag = "card"; _mainStack.Children.Add(cardSec);
    }

    private void RefreshApprovalStatus()
    {
        if (_notInstalled) return;
        if (!SettingsService.Instance.EnableNativeApprovals)
        {
            _approvalStatusTb.Text = "Status: Disabled (notify-only layout)";
            return;
        }

        _approvalStatusTb.Text = "Status: Checking...";
        Task.Run(async () =>
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                var endpoints = await NativeApi.DiscoverAsync(cts.Token);
                string status;
                if (endpoints.Length == 0)
                {
                    status = "Status: Unavailable: Antigravity is not running";
                }
                else
                {
                    var (canRespond, reason) = NativeApprovalMonitor.GetServerCapability(endpoints[0]);
                    status = canRespond ? "Status: Working" : $"Status: Unavailable: {reason ?? "Antigravity binary unverified"}";
                }
                _ = Dispatcher.BeginInvoke(() => _approvalStatusTb.Text = status);
            }
            catch (Exception ex)
            {
                _ = Dispatcher.BeginInvoke(() => _approvalStatusTb.Text = $"Status: Unavailable ({ex.Message})");
            }
        });
    }

    private void BuildNotificationsSection()
    {
        int currentSec = SettingsService.Instance.LongTaskToastThresholdSeconds;
        int nearestSec = LongTaskChoices
            .OrderBy(c => Math.Abs(c.Seconds - currentSec))
            .First().Seconds;

        _longTaskSelect = SettingsUi.Select(
            LongTaskChoices,
            nearestSec,
            val =>
            {
                if (_loading) return;
                SettingsService.Instance.LongTaskToastThresholdSeconds = val;
            },
            "Notify when a task runs longer than");

        var longTaskRow = SettingsUi.Row(
            "Notify when a task runs longer than",
            "A Windows notification when it finishes",
            _longTaskSelect);

        var needApprovalRow = SettingsUi.Row(
            "Notify when a task needs approval",
            "A Windows notification as well as the card in the pod",
            SettingsUi.Switch(SettingsService.Instance.AntigravityApprovalToasts, on =>
            {
                if (_loading) return;
                SettingsService.Instance.AntigravityApprovalToasts = on;
            }, "Notify when a task needs approval"));

        var card = SettingsUi.Card(longTaskRow, needApprovalRow);
        _mainStack.Children.Add(SettingsUi.Section("NOTIFICATIONS", card));
    }

    private void BuildRecordsSection()
    {
        int days = SettingsService.Instance.DecisionLogRetentionDays;
        var logSwitch = SettingsUi.Switch(SettingsService.Instance.EnableDecisionLogging, on =>
        {
            if (_loading) return;
            SettingsService.Instance.EnableDecisionLogging = on;
        }, "Keep a log of approval decisions");

        var row = SettingsUi.Row(
            "Keep a log of approval decisions",
            $"Stored on this PC for {days} days",
            logSwitch);

        var card = SettingsUi.Card(row);
        var recSec = SettingsUi.Section("RECORDS", card); recSec.Tag = "records"; _mainStack.Children.Add(recSec);
    }

    private void BuildPreviewStatesSection()
    {
        if (!SettingsService.Instance.DeveloperMode) return;

        var items = new (string Label, Action Action)[]
        {
            ("Ready (collapsed)", () => PetStateManager.Instance.ShowReadyDemo(false)),
            ("Ready (expanded)", () => PetStateManager.Instance.ShowReadyDemo(true)),
            ("Working (collapsed)", () => PetStateManager.Instance.ShowWorkingCollapsedDemo()),
            ("Working (expanded)", () => PetStateManager.Instance.ShowWorkingExpandedDemo()),
            ("Approval", () => PetStateManager.Instance.ShowApprovalDemo()),
            ("Approval (truncated)", () => PetStateManager.Instance.ShowApprovalTruncatedDemo()),
            ("Done (collapsed)", () => PetStateManager.Instance.ShowDoneDemo(false)),
            ("Done (expanded)", () => PetStateManager.Instance.ShowDoneDemo(true)),
            ("Error (collapsed)", () => PetStateManager.Instance.ShowErrorDemo(false)),
            ("Error (expanded)", () => PetStateManager.Instance.ShowErrorDemo(true)),
            ("Quota reached (collapsed)", () => PetStateManager.Instance.ShowQuotaReachedDemo(false)),
            ("Quota reached (expanded)", () => PetStateManager.Instance.ShowQuotaReachedDemo(true))
        };

        _previewSection = SettingsUi.PreviewStates(items);

        var mw = Application.Current.MainWindow as MainWindow;
        bool isCycling = mw?.IsDemoCycling ?? false;

        _cycleSwitch = (CheckBox)SettingsUi.Switch(isCycling, on =>
        {
            var mainWin = Application.Current.MainWindow as MainWindow;
            if (on) mainWin?.StartDemoCycle();
            else mainWin?.StopDemoCycle();
        }, "Cycle all states");

        var cycleRow = SettingsUi.Row(
            "Cycle all states",
            "Loops through every visual state every few seconds",
            _cycleSwitch);

        var cycleCard = SettingsUi.Card(cycleRow);
        _previewSection.Children.Add(cycleCard);

        _mainStack.Children.Add(_previewSection);
    }

    private void OnSettingsReload()
    {
        if (_notInstalled) return;
        _loading = true;
        _enableSwitch.IsChecked = SettingsService.Instance.EnableAntigravity;

        SettingsUi.UpdateSelect(_feedStepsSelect, Math.Clamp(SettingsService.Instance.MaxVisibleFeedSteps, 1, 4));

        int currentSec = SettingsService.Instance.LongTaskToastThresholdSeconds;
        int nearestSec = LongTaskChoices
            .OrderBy(c => Math.Abs(c.Seconds - currentSec))
            .First().Seconds;
        SettingsUi.UpdateSelect(_longTaskSelect, nearestSec);

        var mw = Application.Current.MainWindow as MainWindow;
        if (_cycleSwitch != null)
        {
            _cycleSwitch.IsChecked = mw?.IsDemoCycling ?? false;
        }

        if (SettingsService.Instance.DeveloperMode && _previewSection == null)
        {
            BuildPreviewStatesSection();
        }
        else if (!SettingsService.Instance.DeveloperMode && _previewSection != null)
        {
            _mainStack.Children.Remove(_previewSection);
            _previewSection = null;
        }

        RefreshHookStatus();
        RefreshApprovalStatus();
        _loading = false;
    }

    public override void OnSettingsChanged(string? propertyName)
    {
        if (_notInstalled) return;
        if (propertyName is nameof(SettingsService.EnableAntigravity)
            or nameof(SettingsService.EnableNativeApprovals)
            or nameof(SettingsService.MaxVisibleFeedSteps)
            or nameof(SettingsService.AntigravityAnimatedGradient)
            or nameof(SettingsService.EnableDangerousCommandWarnings)
            or nameof(SettingsService.LongTaskToastThresholdSeconds)
            or nameof(SettingsService.EnableDecisionLogging)
            or nameof(SettingsService.DeveloperMode)
            or null or "")
        {
            OnSettingsReload();
        }
    }
}
