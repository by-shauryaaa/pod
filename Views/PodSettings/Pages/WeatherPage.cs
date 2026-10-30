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
        headerSwitch.IsEnabled = false;
        headerSwitch.Opacity = 0.45;

        var (root, body) = SettingsUi.ModPage(modInfo, headerSwitch);
        Content = root;

        // Append "Soon" tag beside the title in the header band
        if (root.Children.Count > 0 && root.Children[0] is Border headerBand && headerBand.Child is Grid bandGrid)
        {
            var textStack = bandGrid.Children.OfType<StackPanel>().FirstOrDefault();
            if (textStack != null && textStack.Children.Count > 0 && textStack.Children[0] is TextBlock titleTb)
            {
                var titlePanel = new StackPanel { Orientation = Orientation.Horizontal };
                textStack.Children.RemoveAt(0);
                titlePanel.Children.Add(titleTb);

                var tagBorder = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(6, 2, 6, 2),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                tagBorder.SetResourceReference(Border.BackgroundProperty, "Ps.TagBg");
                var tagText = SettingsUi.CreateTextBlock("Soon", 11, FontWeights.SemiBold, "Ps.TagText");
                tagBorder.Child = tagText;

                titlePanel.Children.Add(tagBorder);
                textStack.Children.Insert(0, titlePanel);
            }
        }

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
