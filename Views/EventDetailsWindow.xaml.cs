using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AgyPet.Modules.Calendar;
using AgyPet.Utils;

namespace AgyPet.Views;

// Read-only full details for one event: the local fallback for "More…" when Google gives no
// event page, and a keyboard-accessible way to Join. No editing controls.
public partial class EventDetailsWindow : Window
{
    private readonly Action? _join;

    public EventDetailsWindow(CalendarEvent e, string calendarName, TimeZoneInfo zone, CultureInfo culture, Action? join)
    {
        InitializeComponent();
        _join = join;
        ApplyTheme(ThemeHelper.IsDarkTheme());

        TitleText.Text = e.Title;
        WhenText.Text = e.IsAllDay
            ? $"{e.StartDate:D} · All day"
            : $"{TimeZoneInfo.ConvertTime(e.StartUtc, zone):D}\n{TimeFormatter.FormatRange(e, zone, culture)} · {TimeFormatter.ZoneText(e, zone)}";
        CalendarText.Text = calendarName;
        Set(LocationLabel, LocationText, e.Location);
        Set(MeetingLabel, MeetingText, e.Meeting?.Uri.AbsoluteUri);
        Set(AttendeesLabel, AttendeesText, e.AttendeeNames.Count == 0 ? null
            : string.Join("\n", e.AttendeeNames) + (e.AttendeeCount > e.AttendeeNames.Count ? $"\n+{e.AttendeeCount - e.AttendeeNames.Count} more" : ""));
        Set(DescriptionLabel, DescriptionText, e.Description);
        JoinButton.Visibility = join != null && e.Meeting != null ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void Set(TextBlock label, TextBox value, string? text)
    {
        var visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        label.Visibility = visibility;
        value.Visibility = visibility;
        value.Text = text ?? "";
    }

    private void ApplyTheme(bool dark)
    {
        if (!dark) return;
        Resources["DetailsBackground"] = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
        Resources["DetailsCard"] = new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B));
        Resources["DetailsBorder"] = new SolidColorBrush(Color.FromRgb(0x38, 0x38, 0x38));
        Resources["DetailsTextPrimary"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
        Resources["DetailsTextSecondary"] = new SolidColorBrush(Color.FromRgb(0xA6, 0xA6, 0xA6));
    }

    private void Join_Click(object sender, RoutedEventArgs e) => _join?.Invoke();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
