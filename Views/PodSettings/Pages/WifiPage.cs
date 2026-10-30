using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.CaptivePortal;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class WifiPage : SettingsPage
{
    public override string Id => "captiveportal";

    private readonly Action<string> _navigate;
    private readonly StackPanel _mainStack;
    private readonly CheckBox _enableSwitch;

    // Network status
    private TextBlock _networkStatusTb = null!;

    // Preview states
    private StackPanel? _previewSection;

    private PropertyChangedEventHandler? _settingsHandler;
    private EventHandler? _statusHandler;
    private bool _loading;

    private static CaptivePortalModule? CaptivePortalModule => ModuleRegistry.Get(CaptivePortalModule.ModuleId) as CaptivePortalModule;

    public WifiPage(Action<string> navigate)
    {
        _navigate = navigate;

        var modInfo = new ModInfo(
            "captiveportal",
            "Wi-Fi sign-in",
            "A card when your network needs a browser sign-in.",
            ModColors.Wifi,
            SettingsIcons.Wifi);

        _enableSwitch = (CheckBox)SettingsUi.Switch(SettingsService.Instance.CaptivePortalEnabled, on =>
        {
            if (_loading) return;
            SettingsService.Instance.CaptivePortalEnabled = on;
            RefreshNetworkStatus();
        }, "Enable Wi-Fi sign-in");

        var (root, body) = SettingsUi.ModPage(modInfo, _enableSwitch);
        _mainStack = body;
        Content = root;

        BuildCardSection();
        BuildNetworkSection();
        BuildMiniSection();
        BuildPrivacySection();
        BuildPreviewStatesSection();

        RefreshNetworkStatus();
    }

    private void BuildCardSection()
    {
        var cp = SettingsService.Instance.CaptivePortal;

        var autoOpenRow = SettingsUi.Row(
            "Open the sign-in page automatically",
            "Open your browser once when a sign-in page is detected",
            SettingsUi.Switch(cp.AutoOpen, on =>
            {
                if (_loading) return;
                SettingsService.Instance.UpdateCaptivePortal(s => s.AutoOpen = on);
            }, "Open the sign-in page automatically"));

        var card = SettingsUi.Card(autoOpenRow);
        var detSec = SettingsUi.Section("CARD", card); detSec.Tag = "detection"; _mainStack.Children.Add(detSec);
    }

    private void BuildNetworkSection()
    {
        _networkStatusTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");

        var openBtn = SettingsUi.Button("Open sign-in page", () => CaptivePortalModule?.OpenPortal(manual: true));

        var statusRow = SettingsUi.Row("Network status", _networkStatusTb, openBtn);

        var card = SettingsUi.Card(statusRow);
        var netSec = SettingsUi.Section("NETWORK", card); netSec.Tag = "network"; _mainStack.Children.Add(netSec);
    }

    private void BuildMiniSection()
    {
        var miniRow = SettingsUi.MiniRow("captiveportal.wifi");
        if (miniRow != null)
        {
            var card = SettingsUi.Card(miniRow);
            var wMiniSec = SettingsUi.Section("MINI", card); wMiniSec.Tag = "mini"; _mainStack.Children.Add(wMiniSec);
        }
    }

    private void BuildPrivacySection()
    {
        var note = SettingsUi.Note("agPod doesn't store or fill in your portal password. Let your browser save it.");
        var card = SettingsUi.Card(SettingsUi.Row("Privacy", note));
        _mainStack.Children.Add(SettingsUi.Section("PRIVACY", card));
    }

    private void BuildPreviewStatesSection()
    {
        if (!SettingsService.Instance.DeveloperMode) return;

        var items = Enum.GetValues<CaptivePortalDemoKind>()
            .Select(k => (k.ToString(), (Action)(() => CaptivePortalModule?.ShowDemo(k))))
            .ToArray();

        _previewSection = SettingsUi.PreviewStates(items);
        _mainStack.Children.Add(_previewSection);
    }

    private void RefreshNetworkStatus()
    {
        var module = CaptivePortalModule;
        if (module == null || !module.IsEnabled)
        {
            _networkStatusTb.Text = "Disabled";
            return;
        }

        string net = module.NetworkName;
        switch (module.CurrentState)
        {
            case PortalState.SignInNeeded:
                _networkStatusTb.Text = $"{net} needs you to sign in";
                break;
            case PortalState.SigningIn:
                _networkStatusTb.Text = $"Signing in to {net}…";
                break;
            case PortalState.FindingPortal:
                _networkStatusTb.Text = $"Checking {net}…";
                break;
            case PortalState.Connected:
            case PortalState.Online:
                _networkStatusTb.Text = $"Online on {net}";
                break;
            default:
                _networkStatusTb.Text = "Not connected";
                break;
        }
    }

    public override void Load()
    {
        _settingsHandler = (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.CaptivePortal) or nameof(SettingsService.CaptivePortalEnabled)
                or nameof(SettingsService.DeveloperMode))
            {
                Dispatcher.BeginInvoke(OnSettingsReload);
            }
        };
        SettingsService.Instance.PropertyChanged += _settingsHandler;

        if (CaptivePortalModule is { } module)
        {
            _statusHandler = (_, _) => Dispatcher.BeginInvoke(RefreshNetworkStatus);
            module.StatusChanged += _statusHandler;
        }
    }

    private void OnSettingsReload()
    {
        _loading = true;
        _enableSwitch.IsChecked = SettingsService.Instance.CaptivePortalEnabled;

        if (SettingsService.Instance.DeveloperMode && _previewSection == null)
        {
            BuildPreviewStatesSection();
        }
        else if (!SettingsService.Instance.DeveloperMode && _previewSection != null)
        {
            _mainStack.Children.Remove(_previewSection);
            _previewSection = null;
        }

        RefreshNetworkStatus();
        _loading = false;
    }

    public override void OnSettingsChanged(string? propertyName)
    {
        if (propertyName is nameof(SettingsService.CaptivePortal) or nameof(SettingsService.CaptivePortalEnabled)
            or nameof(SettingsService.DeveloperMode) or null or "")
        {
            OnSettingsReload();
        }
    }

    public override void Dispose()
    {
        if (_settingsHandler != null) SettingsService.Instance.PropertyChanged -= _settingsHandler;
        if (_statusHandler != null && CaptivePortalModule is { } module) module.StatusChanged -= _statusHandler;
    }
}
