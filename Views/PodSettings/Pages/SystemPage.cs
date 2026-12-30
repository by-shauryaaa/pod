using System.Windows;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Modules.SystemMod;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class SystemPage : SettingsPage
{
    public override string Id => SystemModule.ModuleId;

    private static SettingsService Settings => SettingsService.Instance;
    private static SystemModule? Module => ModuleRegistry.Get(SystemModule.ModuleId) as SystemModule;

    private readonly StackPanel _mainStack;
    private readonly CheckBox _enableSwitch;
    private readonly List<(CheckBox Switch, Func<SystemModSettings, bool> IsOn)> _switches = new();
    private readonly CheckBox _openPage;
    private readonly TextBlock _networkStatus;
    private StackPanel? _previews;
    private bool _loading;

    public SystemPage()
    {
        _enableSwitch = SettingsUi.Switch(Settings.SystemModEnabled, on => { if (!_loading) Settings.SystemModEnabled = on; }, "Enable System");
        var (root, body) = SettingsUi.ModPage(new ModInfo(SystemModule.ModuleId, "System", "Quick pop-ups for what your PC just did.",
            ModColors.SystemMod, SettingsIcons.SystemMod), _enableSwitch);
        _mainStack = body;
        Content = root;

        Add("KEYS", "keys", SettingsUi.Card(
                Row("Caps Lock", "When it goes on or off", s => s.CapsLock, (s, on) => s.CapsLock = on),
                Row("Num Lock", "When it goes on or off", s => s.NumLock, (s, on) => s.NumLock = on)),
            SettingsUi.Note("For these two, Windows tells pod about every key press. pod checks whether it was Caps Lock or Num Lock and ignores the rest. Nothing is kept."));

        if (Native.BatteryStatus.HasBattery)
            Add("POWER", "power", SettingsUi.Card(
                Row("Plugged in or unplugged", "With the time until it\u2019s full, or the time left", s => s.Plugged, (s, on) => s.Plugged = on),
                Row("Battery low", "At 30%, and once more at 10%", s => s.BatteryLow, (s, on) => s.BatteryLow = on),
                Row("Battery saver", "When it turns on", s => s.BatterySaver, (s, on) => s.BatterySaver = on),
                Row("Fully charged", "When charging reaches 100%", s => s.FullyCharged, (s, on) => s.FullyCharged = on)));

        _networkStatus = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");
        _openPage = Toggle("Open the sign-in page automatically", s => s.OpenSignInPage, (s, on) => s.OpenSignInPage = on);
        Add("CONNECTION", "wifi", SettingsUi.Card(
                Row("Wi-Fi sign-in", "When a network needs you to sign in, with a button that opens its page", s => s.WifiSignIn, (s, on) => s.WifiSignIn = on),
                SettingsUi.Row("Open the sign-in page automatically", "Opens your browser once for each network, instead of asking", _openPage),
                Row("No internet", "When your connection drops", s => s.NoInternet, (s, on) => s.NoInternet = on),
                Row("Airplane mode", "When it goes on or off", s => s.AirplaneMode, (s, on) => s.AirplaneMode = on),
                SettingsUi.Row("Network status", _networkStatus, SettingsUi.Button("Open sign-in page", () => Module?.Wifi.OpenPortal()))),
            SettingsUi.Note("pod doesn\u2019t store or fill in a network\u2019s password. Let your browser save it."));

        Add("MIC AND CAMERA", "devices", SettingsUi.Card(
            Row("Microphone in use", "Which app just started listening", s => s.Microphone, (s, on) => s.Microphone = on),
            Row("Camera in use", "Which app just started watching", s => s.Camera, (s, on) => s.Camera = on)));

        Add("UPDATES", "updates", SettingsUi.Card(
            Row("Restart needed", "When Windows has an update that\u2019s waiting for a restart", s => s.UpdateRestart, (s, on) => s.UpdateRestart = on)));

        if (SettingsUi.MiniRow(CaptivePortalMiniId) is { } mini) Add("MINI", "mini", SettingsUi.Card(mini));

        Reload();
    }

    private const string CaptivePortalMiniId = Modules.CaptivePortal.WifiMini.Id;

    private void Add(string header, string anchor, params UIElement[] content)
    {
        var section = SettingsUi.Section(header, content);
        section.Tag = anchor;
        _mainStack.Children.Add(section);
    }

    private Border Row(string title, string description, Func<SystemModSettings, bool> isOn, Action<SystemModSettings, bool> set) =>
        SettingsUi.Row(title, description, Toggle(title, isOn, set));

    private CheckBox Toggle(string name, Func<SystemModSettings, bool> isOn, Action<SystemModSettings, bool> set)
    {
        var toggle = SettingsUi.Switch(isOn(Settings.SystemMod), on => { if (!_loading) Settings.UpdateSystemMod(s => set(s, on)); }, name);
        _switches.Add((toggle, isOn));
        return toggle;
    }

    private void Reload()
    {
        _loading = true;
        _enableSwitch.IsChecked = Settings.SystemModEnabled;
        foreach (var (toggle, isOn) in _switches) toggle.IsChecked = isOn(Settings.SystemMod);
        _openPage.IsEnabled = Settings.SystemMod.WifiSignIn;
        if (Settings.DeveloperMode && _previews == null) _mainStack.Children.Add(_previews = SettingsUi.PreviewStates(Previews()));
        else if (!Settings.DeveloperMode && _previews != null)
        {
            _mainStack.Children.Remove(_previews);
            _previews = null;
        }
        _loading = false;
        ShowStatus();
    }

    private static (string, Action)[] Previews() => Enum.GetValues<PopKind>()
        .Select(kind => (PreviewName(kind), (Action)(() => Module?.ShowDemo(kind))))
        .Append(("Sign in, open", () => Module?.ShowDemo(PopKind.SignIn, open: true)))
        .Append(("Stop", () => Module?.StopDemo())).ToArray();

    // "NoInternet" as "No internet"
    private static string PreviewName(PopKind kind)
    {
        string name = kind.ToString();
        return name[0] + string.Concat(name.Skip(1).Select(c => char.IsUpper(c) ? " " + char.ToLower(c) : c.ToString()));
    }

    private void ShowStatus() => _networkStatus.Text = Module?.Status ?? "Off";
    private void StatusChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(ShowStatus);

    public override void Load()
    {
        if (Module is { } module) module.StatusChanged += StatusChanged;
    }

    public override void OnSettingsChanged(string? propertyName)
    {
        if (propertyName is nameof(SettingsService.SystemMod) or nameof(SettingsService.SystemModEnabled) or nameof(SettingsService.DeveloperMode) or null or "") Reload();
    }

    public override void Dispose()
    {
        if (Module is { } module) module.StatusChanged -= StatusChanged;
    }
}
