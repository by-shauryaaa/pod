using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Pomodoro;

namespace AgyPet.Views;

// Pomodoro module settings page: durations, behaviour between sessions, notifications, status.
public partial class SettingsWindow
{
    private bool _pomodoroLoading;
    private PropertyChangedEventHandler? _pomodoroSettingsHandler;
    private EventHandler? _pomodoroStatusHandler;

    private static PomodoroModule? PomodoroModule => ModuleRegistry.Get(Modules.Pomodoro.PomodoroModule.ModuleId) as PomodoroModule;

    private void InitializePomodoroPage()
    {
        var focus = Enumerable.Range(PomodoroSettings.MinFocus, 5).Concat(Enumerable.Range(2, 17).Select(i => i * 5)).ToArray();
        FillCombo(ComboPomodoroFocus, focus, m => $"{m} minutes");
        FillCombo(ComboPomodoroBreak, Enumerable.Range(PomodoroSettings.MinBreak, PomodoroSettings.MaxBreak).ToArray(), m => m == 1 ? "1 minute" : $"{m} minutes");
        FillCombo(ComboPomodoroRepeat, Enumerable.Range(PomodoroSettings.MinRepeat, PomodoroSettings.MaxRepeat).ToArray(), n => n == 1 ? "1 focus" : $"{n} focuses");

        _pomodoroSettingsHandler = (s, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.Pomodoro) or nameof(SettingsService.PomodoroEnabled)
                or nameof(SettingsService.EnableToasts) or nameof(SettingsService.ToastDoNotDisturb))
                Dispatcher.BeginInvoke(LoadPomodoroSettings);
        };
        SettingsService.Instance.PropertyChanged += _pomodoroSettingsHandler;
        if (PomodoroModule is { } module)
        {
            // Fires each second while a period runs; only the status line is refreshed.
            _pomodoroStatusHandler = (s, e) => Dispatcher.BeginInvoke(RefreshPomodoroStatus);
            module.PresentationChanged += _pomodoroStatusHandler;
        }
    }

    private void DisposePomodoroPage()
    {
        if (_pomodoroSettingsHandler != null) SettingsService.Instance.PropertyChanged -= _pomodoroSettingsHandler;
        if (_pomodoroStatusHandler != null && PomodoroModule is { } module) module.PresentationChanged -= _pomodoroStatusHandler;
    }

    private void LoadPomodoroSettings()
    {
        _pomodoroLoading = true;
        try
        {
            var settings = SettingsService.Instance;
            var p = settings.Pomodoro;
            SwitchModulePomodoro.IsChecked = p.Enabled;
            SwitchPomodoroDetail.IsChecked = p.Enabled;
            SelectCombo(ComboPomodoroFocus, p.FocusMinutes);
            SelectCombo(ComboPomodoroBreak, p.BreakMinutes);
            SelectCombo(ComboPomodoroRepeat, p.Repeat);
            SwitchPomodoroAutoStart.IsChecked = p.AutoStartFocusAfterBreak;
            SwitchPomodoroLastBreak.IsChecked = p.BreakAfterLastFocus;
            SwitchPomodoroToasts.IsChecked = p.NotificationsEnabled;
            TextPomodoroToastNote.Text = !settings.EnableToasts || settings.ToastDoNotDisturb
                ? "Notifications are off for agPod (General settings or Do not disturb)."
                : "A Windows notification when a focus or break ends";
            RefreshPomodoroStatus();
        }
        finally
        {
            _pomodoroLoading = false;
        }
    }

    private void RefreshPomodoroStatus()
    {
        var module = PomodoroModule;
        bool active = module?.IsSessionActive == true;
        TextPomodoroStatus.Text = active ? module!.BuildViewModel(false).Status : "No session running";
        BtnStopPomodoro.IsEnabled = active;
        // Durations are locked while a session runs, as in the card.
        ComboPomodoroFocus.IsEnabled = ComboPomodoroBreak.IsEnabled = ComboPomodoroRepeat.IsEnabled = !active;
        TextPomodoroLockNote.Text = active
            ? "Locked while a session is in progress. Changes apply to your next session."
            : "Also adjustable from the expanded Pomodoro card.";
    }

    private void SwitchModulePomodoro_Click(object sender, RoutedEventArgs e)
    {
        bool enable = (sender as CheckBox)?.IsChecked == true;
        if (!enable && PomodoroModule?.IsSessionActive == true
            && MessageBox.Show(this, "Turning off Pomodoro ends the session in progress. Continue?", "Turn off Pomodoro",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            enable = true;
        }
        SettingsService.Instance.PomodoroEnabled = enable;
        SwitchModulePomodoro.IsChecked = enable;
        SwitchPomodoroDetail.IsChecked = enable;
    }

    private void BtnOpenPomodoroModule_Click(object sender, RoutedEventArgs e) => NavigateTo("pomodoro");

    private void PomodoroCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_pomodoroLoading || _isInitializing || sender is not ComboBox { SelectedItem: ComboBoxItem { Tag: int value } } combo) return;
        if (PomodoroModule?.IsSessionActive == true) return;
        SettingsService.Instance.UpdatePomodoro(p =>
        {
            if (combo == ComboPomodoroFocus) p.FocusMinutes = value;
            else if (combo == ComboPomodoroBreak) p.BreakMinutes = value;
            else if (combo == ComboPomodoroRepeat) p.Repeat = value;
        });
    }

    private void PomodoroSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_pomodoroLoading) return;
        bool on = (sender as CheckBox)?.IsChecked == true;
        SettingsService.Instance.UpdatePomodoro(p =>
        {
            if (sender == SwitchPomodoroAutoStart) p.AutoStartFocusAfterBreak = on;
            else if (sender == SwitchPomodoroLastBreak) p.BreakAfterLastFocus = on;
            else if (sender == SwitchPomodoroToasts) p.NotificationsEnabled = on;
        });
    }

    private void BtnStopPomodoro_Click(object sender, RoutedEventArgs e) => PomodoroModule?.StopSession();

    private void DemoPomodoro_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<PomodoroDemoKind>(tag, out var kind))
            PomodoroModule?.ShowDemo(kind);
    }
}
