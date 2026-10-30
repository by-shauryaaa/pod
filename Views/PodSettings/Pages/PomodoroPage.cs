using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Pomodoro;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class PomodoroPage : SettingsPage
{
    public override string Id => "pomodoro";

    private readonly Action<string> _navigate;
    private readonly StackPanel _mainStack;
    private readonly CheckBox _enableSwitch;

    // Session controls
    private TextBlock _sessionStatusTb = null!;
    private System.Windows.Controls.Button _stopSessionBtn = null!;

    // Durations controls
    private TextBlock _lockNoteTb = null!;
    private ComboBox _focusSelect = null!;
    private ComboBox _breakSelect = null!;
    private ComboBox _repeatSelect = null!;

    // Preview states
    private StackPanel? _previewSection;

    private PropertyChangedEventHandler? _settingsHandler;
    private EventHandler? _statusHandler;
    private bool _loading;

    private static PomodoroModule? PomodoroModule => ModuleRegistry.Get(PomodoroModule.ModuleId) as PomodoroModule;

    public PomodoroPage(Action<string> navigate)
    {
        _navigate = navigate;

        var modInfo = new ModInfo(
            "pomodoro",
            "Pomodoro",
            "A focus timer with breaks.",
            ModColors.Pomodoro,
            SettingsIcons.Pomodoro);

        CheckBox enableSwitch = null!;
        enableSwitch = (CheckBox)SettingsUi.Switch(SettingsService.Instance.PomodoroEnabled, on =>
        {
            if (_loading) return;
            if (!on && PomodoroModule?.IsSessionActive == true)
            {
                var win = Window.GetWindow(this);
                if (MessageBox.Show(win, "Turning off Pomodoro ends the session in progress. Continue?", "Turn off Pomodoro",
                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    enableSwitch.IsChecked = true;
                    return;
                }
            }
            SettingsService.Instance.PomodoroEnabled = on;
        }, "Enable Pomodoro");
        _enableSwitch = enableSwitch;

        var (root, body) = SettingsUi.ModPage(modInfo, _enableSwitch);
        _mainStack = body;
        Content = root;

        BuildSessionSection();
        BuildDurationsSection();
        BuildBetweenSessionsSection();
        BuildMiniSection();
        BuildNotificationsSection();
        BuildPreviewStatesSection();

        RefreshPomodoroStatus();
    }

    private void BuildSessionSection()
    {
        _sessionStatusTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");

        _stopSessionBtn = SettingsUi.Button("Stop session", () =>
        {
            PomodoroModule?.StopSession();
            RefreshPomodoroStatus();
        });

        var row = SettingsUi.Row("Session", _sessionStatusTb, _stopSessionBtn);
        var card = SettingsUi.Card(row);
        var sessSec = SettingsUi.Section("SESSION", card); sessSec.Tag = "session"; _mainStack.Children.Add(sessSec);
    }

    private void BuildDurationsSection()
    {
        _lockNoteTb = SettingsUi.Note("Also adjustable from the expanded Pomodoro card.");

        var p = SettingsService.Instance.Pomodoro;

        var focusChoices = Enumerable.Range(PomodoroSettings.MinFocus, 5)
            .Concat(Enumerable.Range(2, 17).Select(i => i * 5))
            .Select(m => (m, $"{m} minutes"))
            .ToArray();

        var breakChoices = Enumerable.Range(PomodoroSettings.MinBreak, PomodoroSettings.MaxBreak)
            .Select(m => (m, m == 1 ? "1 minute" : $"{m} minutes"))
            .ToArray();

        var repeatChoices = Enumerable.Range(PomodoroSettings.MinRepeat, PomodoroSettings.MaxRepeat)
            .Select(n => (n, n == 1 ? "1 focus" : $"{n} focuses"))
            .ToArray();

        _focusSelect = SettingsUi.Select(focusChoices, p.FocusMinutes, val =>
        {
            if (_loading || PomodoroModule?.IsSessionActive == true) return;
            SettingsService.Instance.UpdatePomodoro(cfg => cfg.FocusMinutes = val);
        }, "Focus duration");

        _breakSelect = SettingsUi.Select(breakChoices, p.BreakMinutes, val =>
        {
            if (_loading || PomodoroModule?.IsSessionActive == true) return;
            SettingsService.Instance.UpdatePomodoro(cfg => cfg.BreakMinutes = val);
        }, "Break duration");

        _repeatSelect = SettingsUi.Select(repeatChoices, p.Repeat, val =>
        {
            if (_loading || PomodoroModule?.IsSessionActive == true) return;
            SettingsService.Instance.UpdatePomodoro(cfg => cfg.Repeat = val);
        }, "Repeat count");

        var focusRow = SettingsUi.Row("Focus", "How long each work period lasts", _focusSelect);
        var breakRow = SettingsUi.Row("Break", "Rest time between focuses", _breakSelect);
        var repeatRow = SettingsUi.Row("Repeat", "How many focus periods make up a full session", _repeatSelect);

        var card = SettingsUi.Card(focusRow, breakRow, repeatRow);
        var section = SettingsUi.Section("DURATIONS", _lockNoteTb, card); section.Tag = "durations";
        _mainStack.Children.Add(section);
    }

    private void BuildBetweenSessionsSection()
    {
        var p = SettingsService.Instance.Pomodoro;

        var autoStartRow = SettingsUi.Row(
            "Auto-start next focus after a break",
            "Starts the next timer automatically so you stay in flow",
            SettingsUi.Switch(p.AutoStartFocusAfterBreak, on =>
            {
                if (_loading) return;
                SettingsService.Instance.UpdatePomodoro(cfg => cfg.AutoStartFocusAfterBreak = on);
            }, "Auto-start next focus after a break"));

        var lastBreakRow = SettingsUi.Row(
            "Break after the last focus",
            "Gives you a final break when all focuses are complete",
            SettingsUi.Switch(p.BreakAfterLastFocus, on =>
            {
                if (_loading) return;
                SettingsService.Instance.UpdatePomodoro(cfg => cfg.BreakAfterLastFocus = on);
            }, "Break after the last focus"));

        var card = SettingsUi.Card(autoStartRow, lastBreakRow);
        var betSec = SettingsUi.Section("BETWEEN SESSIONS", card); betSec.Tag = "between"; _mainStack.Children.Add(betSec);
    }

    private void BuildMiniSection()
    {
        var miniRow = SettingsUi.MiniRow("pomodoro.focus");
        if (miniRow != null)
        {
            var card = SettingsUi.Card(miniRow);
            var pMiniSec = SettingsUi.Section("MINI", card); pMiniSec.Tag = "mini"; _mainStack.Children.Add(pMiniSec);
        }
    }

    private void BuildNotificationsSection()
    {
        var s = SettingsService.Instance;
        var toastNote = SettingsUi.CreateTextBlock(
            !s.EnableToasts || s.ToastDoNotDisturb
                ? "Notifications are off for agPod (General settings or Do not disturb)."
                : "A Windows notification when a focus or break ends",
            12,
            FontWeights.Medium,
            "Ps.TextSecondary");

        var toastSwitch = SettingsUi.Switch(s.Pomodoro.NotificationsEnabled, on =>
        {
            if (_loading) return;
            SettingsService.Instance.UpdatePomodoro(cfg => cfg.NotificationsEnabled = on);
        }, "Notifications");

        var row = SettingsUi.Row("Notifications", toastNote, toastSwitch);
        var card = SettingsUi.Card(row);
        _mainStack.Children.Add(SettingsUi.Section("NOTIFICATIONS", card));
    }

    private void BuildPreviewStatesSection()
    {
        if (!SettingsService.Instance.DeveloperMode) return;

        var items = Enum.GetValues<PomodoroDemoKind>()
            .Select(k => (k.ToString(), (Action)(() => PomodoroModule?.ShowDemo(k))))
            .ToArray();

        _previewSection = SettingsUi.PreviewStates(items);
        _mainStack.Children.Add(_previewSection);
    }

    private void RefreshPomodoroStatus()
    {
        var module = PomodoroModule;
        bool active = module?.IsSessionActive == true;

        _sessionStatusTb.Text = active ? module!.BuildViewModel(false).Status : "No session running";
        _stopSessionBtn.IsEnabled = active;

        _focusSelect.IsEnabled = !active;
        _breakSelect.IsEnabled = !active;
        _repeatSelect.IsEnabled = !active;

        _lockNoteTb.Text = active
            ? "Locked while a session is in progress. Changes apply to your next session."
            : "Also adjustable from the expanded Pomodoro card.";
    }

    public override void Load()
    {
        _settingsHandler = (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.Pomodoro) or nameof(SettingsService.PomodoroEnabled)
                or nameof(SettingsService.EnableToasts) or nameof(SettingsService.ToastDoNotDisturb)
                or nameof(SettingsService.DeveloperMode))
            {
                Dispatcher.BeginInvoke(OnSettingsReload);
            }
        };
        SettingsService.Instance.PropertyChanged += _settingsHandler;

        if (PomodoroModule is { } module)
        {
            _statusHandler = (_, _) => Dispatcher.BeginInvoke(RefreshPomodoroStatus);
            module.PresentationChanged += _statusHandler;
        }
    }

    private void OnSettingsReload()
    {
        _loading = true;
        _enableSwitch.IsChecked = SettingsService.Instance.PomodoroEnabled;

        SettingsUi.UpdateSelect(_focusSelect, SettingsService.Instance.Pomodoro.FocusMinutes);
        SettingsUi.UpdateSelect(_breakSelect, SettingsService.Instance.Pomodoro.BreakMinutes);
        SettingsUi.UpdateSelect(_repeatSelect, SettingsService.Instance.Pomodoro.Repeat);

        if (SettingsService.Instance.DeveloperMode && _previewSection == null)
        {
            BuildPreviewStatesSection();
        }
        else if (!SettingsService.Instance.DeveloperMode && _previewSection != null)
        {
            _mainStack.Children.Remove(_previewSection);
            _previewSection = null;
        }

        RefreshPomodoroStatus();
        _loading = false;
    }

    public override void OnSettingsChanged(string? propertyName)
    {
        if (propertyName is nameof(SettingsService.Pomodoro) or nameof(SettingsService.PomodoroEnabled)
            or nameof(SettingsService.DeveloperMode) or null or "")
        {
            OnSettingsReload();
        }
    }

    public override void Dispose()
    {
        if (_settingsHandler != null) SettingsService.Instance.PropertyChanged -= _settingsHandler;
        if (_statusHandler != null && PomodoroModule is { } module) module.PresentationChanged -= _statusHandler;
    }
}
