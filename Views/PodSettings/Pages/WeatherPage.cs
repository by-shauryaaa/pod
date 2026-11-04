using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using AgyPet.Controls;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class WeatherPage : SettingsPage
{
    public override string Id => "weather";

    private readonly Action<string> _navigate;

    public WeatherPage(Action<string> navigate)
    {
        _navigate = navigate;

        var modInfo = new ModInfo(
            "weather",
            "Weather",
            "Current conditions for a city you choose. Coming in a later version.",
            ModColors.Weather,
            SettingsIcons.Weather);

        var headerSwitch = (CheckBox)SettingsUi.Switch(false, _ => { }, "Enable Weather");
        var (root, body) = SettingsUi.ModPage(modInfo, headerSwitch);
        SettingsUi.SoonHeader(root, headerSwitch);
        Content = root;

        // City row (Soon)
        var cityTb = new TextBox
        {
            Width = 200,
            Height = 32,
            VerticalAlignment = VerticalAlignment.Center,
            Text = "Type a city"
        };
        cityTb.SetResourceReference(TextBox.StyleProperty, "PsTextBox");
        AutomationProperties.SetName(cityTb, "City");
        var cityRow = SettingsUi.Soon(SettingsUi.Row("City", "Choose the location to display weather for", cityTb));

        // Units row (Soon)
        var unitsSegmented = SettingsUi.Segmented(
            new[] { ("windows", "Follow Windows"), ("c", "°C"), ("f", "°F") },
            "windows",
            _ => { },
            "Units");
        var unitsRow = SettingsUi.Soon(SettingsUi.Row("Units", "Temperature scale", unitsSegmented));

        // Show on AOD (Soon)
        var aodSwitch = SettingsUi.Switch(false, _ => { }, "Show on AOD");
        var aodRow = SettingsUi.Soon(SettingsUi.Row("Show on AOD", "Display weather mini in the always-on display", aodSwitch));

        var card = SettingsUi.Card(cityRow, unitsRow, aodRow);
        var weaSec = SettingsUi.Section("WEATHER", card); weaSec.Tag = "weather"; body.Children.Add(weaSec);
    }
}
