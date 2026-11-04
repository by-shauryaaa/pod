using System.Windows.Controls;
using AgyPet.Controls;

namespace AgyPet.Views.PodSettings.Pages;

// Calendar until it ships (after Google verification). Developer mode swaps in the full CalendarPage.
public sealed class CalendarSoonPage : SettingsPage
{
    public override string Id => "calendar";

    public CalendarSoonPage()
    {
        var modInfo = new ModInfo(
            "calendar",
            "Calendar",
            "Your Google Calendar events, with one-click Join. Coming in a later version, once Google approves agPod.",
            ModColors.Calendar,
            SettingsIcons.Calendar);

        var headerSwitch = (CheckBox)SettingsUi.Switch(false, _ => { }, "Enable Calendar");
        var (root, body) = SettingsUi.ModPage(modInfo, headerSwitch);
        SettingsUi.SoonHeader(root, headerSwitch);
        Content = root;

        var connectRow = SettingsUi.Soon(SettingsUi.Row("Connect Google account", "Sign in once; agPod only reads your events",
            SettingsUi.ButtonPrimary("Connect", () => { })));
        var miniRow = SettingsUi.Soon(SettingsUi.Row("Today's events on the AOD", "Your day at a glance, with Join for meetings",
            SettingsUi.Switch(false, _ => { }, "Today's events on the AOD")));

        var section = SettingsUi.Section("CALENDAR", SettingsUi.Card(connectRow, miniRow));
        section.Tag = "calendar";
        body.Children.Add(section);
        body.Children.Add(SettingsUi.Note("Turn on Developer mode in About & updates to try it early."));
    }
}
