using System;
using System.Linq;
using System.Windows;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Modules.Welcome;
using AgyPet.Views.Setup;

namespace AgyPet;

// First launch: the pod says "hi." then "i'm agPod.", and the setup window opens to pick mods.
public partial class MainWindow
{
    private SetupWindow? _setupWindow;

    internal WelcomeModule? Welcome => ModuleRegistry.Modules.OfType<WelcomeModule>().FirstOrDefault();
    internal SetupWindow? Setup => _setupWindow;
    // Tests turn this off to drive the setup window themselves.
    internal static bool AutoStartFirstRun { get; set; } = true;

    private void StartFirstRunIfNeeded()
    {
        if (!AutoStartFirstRun || SettingsService.Instance.SetupDone || _demoTimer?.IsEnabled == true) return;
        StartFirstRun();
    }

    internal void StartFirstRun()
    {
        var welcome = Welcome;
        if (welcome == null) { OpenSetupWindow(); return; }
        SetupWindow.ApplyDefaults();
        welcome.Finished -= OnWelcomeFinished;
        welcome.Finished += OnWelcomeFinished;
        welcome.Greet();
    }

    private void OnWelcomeFinished(object? sender, EventArgs e)
    {
        if (sender is WelcomeModule w) w.Finished -= OnWelcomeFinished;
        Dispatcher.BeginInvoke(OpenSetupWindow);
    }

    internal void OpenSetupWindow()
    {
        if (_setupWindow != null) { _setupWindow.Activate(); return; }
        _setupWindow = new SetupWindow();
        _setupWindow.Closed += (_, _) =>
        {
            bool openSettings = _setupWindow?.OpenSettingsAfter == true;
            _setupWindow = null;
            SettingsService.Instance.SetupDone = true;
            if (openSettings) OpenSettingsWindow();
        };
        _setupWindow.Show();
        _setupWindow.Activate();
    }
}
