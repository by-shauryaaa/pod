using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Modules.CaptivePortal;

namespace AgyPet.Views;

public partial class SettingsWindow
{
    private readonly StackPanel _captivePortalPage = new() { Visibility = Visibility.Collapsed };
    private readonly CheckBox _captivePortalModuleSwitch = new(), _captivePortalEnable = new(), _captivePortalAutoOpen = new();
    private readonly TextBlock _captivePortalStatus = new() { TextWrapping = TextWrapping.Wrap },
        _captivePortalNote = new() { TextWrapping = TextWrapping.Wrap };
    private PropertyChangedEventHandler? _captivePortalSettingsHandler;
    private EventHandler? _captivePortalStatusHandler;
    private bool _captivePortalLoading;
    private static CaptivePortalModule? CaptivePortalModule => ModuleRegistry.Get(Modules.CaptivePortal.CaptivePortalModule.ModuleId) as CaptivePortalModule;

    private void InitializeCaptivePortalPage()
    {
        var moduleCard = DownloadsSetting("Wi-Fi sign-in", "Open browser sign-in page for captive portals", _captivePortalModuleSwitch,
            () => { if (!_captivePortalLoading) SettingsService.Instance.CaptivePortalEnabled = _captivePortalModuleSwitch.IsChecked == true; });
        var moduleGrid = (Grid)moduleCard.Child;
        moduleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var gear = DownloadsButton("⚙", () => NavigateTo("captiveportal"));
        gear.Width = 32; gear.Height = 30;
        gear.ToolTip = "Wi-Fi sign-in settings"; gear.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(gear, 2); moduleGrid.Children.Add(gear);

        // Insert before the last element (or near the top of modules list)
        PageModules.Children.Insert(PageModules.Children.Count - 1, moduleCard);
        ((Panel)PagePomodoroModule.Parent).Children.Add(_captivePortalPage);

        var back = DownloadsButton("← Back to Modules", () => NavigateTo("modules"));
        back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 0, 0, 12);
        _captivePortalPage.Children.Add(back);

        var heading = DownloadsLabel("Wi-Fi sign-in Module", true);
        heading.FontSize = 20; heading.Margin = new Thickness(0, 0, 0, 4);
        _captivePortalPage.Children.Add(heading);

        var brief = DownloadsLabel("Shows a card in the pod when your network requires a browser sign-in (captive portal) to access the internet. A single click opens the network's portal in your browser.");
        brief.Margin = new Thickness(0, 0, 0, 4);
        _captivePortalPage.Children.Add(brief);

        var aodHint = DownloadsLabel("Turn on the Wi-Fi mini in Settings → AOD.");
        aodHint.FontSize = 11;
        aodHint.Margin = new Thickness(0, 0, 0, 16);
        _captivePortalPage.Children.Add(aodHint);

        _captivePortalPage.Children.Add(DownloadsSetting("Enable Wi-Fi sign-in", "Show sign-in card when network authentication is required", _captivePortalEnable,
            () => { if (!_captivePortalLoading) SettingsService.Instance.CaptivePortalEnabled = _captivePortalEnable.IsChecked == true; }));

        _captivePortalPage.Children.Add(DownloadsSetting("Open the sign-in page automatically", "Open your default browser once when a captive portal is detected", _captivePortalAutoOpen,
            () => { if (!_captivePortalLoading) SettingsService.Instance.UpdateCaptivePortal(s => s.AutoOpen = _captivePortalAutoOpen.IsChecked == true); }));

        foreach (var text in new[] { _captivePortalStatus, _captivePortalNote })
        {
            text.FontSize = 11; text.Margin = new Thickness(0, 4, 0, 6);
            text.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
        }
        _captivePortalNote.Text = "Pod doesn't store or fill in your portal password. Let your browser save it.";

        var statusContent = new StackPanel();
        statusContent.Children.Add(DownloadsLabel("Network status", true));
        statusContent.Children.Add(_captivePortalStatus);
        statusContent.Children.Add(DownloadsButton("Open sign-in page", () => CaptivePortalModule?.OpenPortal(manual: true)));
        statusContent.Children.Add(_captivePortalNote);

        var statusCard = new Border { Child = statusContent };
        statusCard.SetResourceReference(StyleProperty, "SettingCardBorderStyle");
        _captivePortalPage.Children.Add(statusCard);

        _captivePortalSettingsHandler = (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.CaptivePortal) or nameof(SettingsService.CaptivePortalEnabled))
                Dispatcher.BeginInvoke(LoadCaptivePortalSettings);
        };
        SettingsService.Instance.PropertyChanged += _captivePortalSettingsHandler;

        if (CaptivePortalModule is { } module)
        {
            _captivePortalStatusHandler = (_, _) =>
            {
                if (_captivePortalPage.Visibility == Visibility.Visible)
                    Dispatcher.BeginInvoke(RefreshCaptivePortalStatus);
            };
            module.StatusChanged += _captivePortalStatusHandler;
        }

        var demosTitle = DownloadsLabel("Wi-Fi sign-in States", true);
        demosTitle.Margin = new Thickness(0, 16, 0, 6);
        PageDemo.Children.Add(demosTitle);

        var demos = new WrapPanel { Margin = new Thickness(-3) };
        foreach (var kind in Enum.GetValues<CaptivePortalDemoKind>())
        {
            var button = DownloadsButton(kind.ToString(), () => CaptivePortalModule?.ShowDemo(kind));
            button.Width = 158; button.Margin = new Thickness(3);
            demos.Children.Add(button);
        }
        PageDemo.Children.Add(demos);
    }

    private void LoadCaptivePortalSettings()
    {
        _captivePortalLoading = true;
        _captivePortalModuleSwitch.IsChecked = _captivePortalEnable.IsChecked = SettingsService.Instance.CaptivePortalEnabled;
        _captivePortalAutoOpen.IsChecked = SettingsService.Instance.CaptivePortal.AutoOpen;
        RefreshCaptivePortalStatus();
        _captivePortalLoading = false;
    }

    private void RefreshCaptivePortalStatus()
    {
        var module = CaptivePortalModule;
        if (module == null || !module.IsEnabled)
        {
            _captivePortalStatus.Text = "Disabled";
            return;
        }

        string net = module.NetworkName;
        switch (module.CurrentState)
        {
            case PortalState.SignInNeeded:
                _captivePortalStatus.Text = $"{net} needs you to sign in";
                break;
            case PortalState.SigningIn:
                _captivePortalStatus.Text = $"Signing in to {net}…";
                break;
            case PortalState.FindingPortal:
                _captivePortalStatus.Text = $"Checking {net}…";
                break;
            case PortalState.Connected:
            case PortalState.Online:
                _captivePortalStatus.Text = $"Online on {net}";
                break;
            default:
                _captivePortalStatus.Text = "Not connected";
                break;
        }
    }

    private void DisposeCaptivePortalPage()
    {
        if (_captivePortalSettingsHandler != null)
            SettingsService.Instance.PropertyChanged -= _captivePortalSettingsHandler;
        if (_captivePortalStatusHandler != null && CaptivePortalModule is { } module)
            module.StatusChanged -= _captivePortalStatusHandler;
    }
}
