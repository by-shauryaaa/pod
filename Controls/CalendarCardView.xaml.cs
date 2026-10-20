using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using AgyPet.Modules.Calendar;

namespace AgyPet.Controls;

// Calendar card content in the shared pod layout (Medium width). All text comes pre-redacted
// from CalendarPresenter; this view only lays it out and measures text that must fit.
public partial class CalendarCardView : UserControl
{
    private const double RowTextWidth = 118.0;   // 134 body − 12 icon − 4 gap
    private const double ButtonPadding = 20.0;

    public string InstanceKey { get; private set; } = "";
    public event EventHandler<string>? JoinRequested;
    public event EventHandler<string>? MoreRequested;

    public CalendarCardView()
    {
        InitializeComponent();
    }

    public void Apply(CalendarCardViewModel? vm)
    {
        if (vm == null)
        {
            InstanceKey = "";
            JoinButton.Visibility = Visibility.Collapsed;
            MoreButton.Visibility = Visibility.Collapsed;
            MiniLayout.Visibility = Visibility.Collapsed;
            NormalLayout.Visibility = Visibility.Collapsed;
            ExpandedLayout.Visibility = Visibility.Collapsed;
            return;
        }

        InstanceKey = vm.InstanceKey;
        MiniLayout.Visibility = vm.Layout == CardLayout.Mini ? Visibility.Visible : Visibility.Collapsed;
        NormalLayout.Visibility = vm.Layout == CardLayout.Normal ? Visibility.Visible : Visibility.Collapsed;
        ExpandedLayout.Visibility = vm.Layout == CardLayout.Expanded ? Visibility.Visible : Visibility.Collapsed;
        MiniIcon.Data = vm.Icon;
        NormalIcon.Data = vm.Icon;
        ExpandedIcon.Data = vm.Icon;

        // Normal
        NormalPhase.Text = vm.PhaseText;
        NormalChip.Visibility = vm.ShowChip ? Visibility.Visible : Visibility.Collapsed;
        NormalChip.Background = new SolidColorBrush(vm.ChipBackground);
        NormalChipText.Text = vm.ChipText;
        NormalChipText.Foreground = new SolidColorBrush(vm.ChipForeground);
        NormalTitle.Text = vm.Title;

        // Expanded
        HeaderTime.Text = vm.HeaderTime;
        HeaderCalendar.Text = vm.HeaderCalendar;
        HeaderSwatch.Visibility = vm.ShowSwatch ? Visibility.Visible : Visibility.Collapsed;
        HeaderSwatch.Background = new SolidColorBrush(vm.SwatchColor);
        ExpandedTitle.Text = vm.Title;

        SetRow(LocationRow, LocationText, vm.Location);
        string? attendees = vm.AttendeeCount > 0 && vm.AttendeeNames.Count > 0
            ? AttendeeFormatter.Format(vm.AttendeeNames, vm.AttendeeCount, RowTextWidth, MeasureBody)
            : vm.AttendeeCount > 0 ? $"{vm.AttendeeCount} guests" : null;
        SetRow(AttendeesRow, AttendeesText, attendees);
        SetRow(MeetingRow, MeetingText, vm.MeetingText);
        SetRow(ZoneRow, ZoneText, vm.ZoneText);
        DescriptionBox.Visibility = string.IsNullOrEmpty(vm.Description) ? Visibility.Collapsed : Visibility.Visible;
        DescriptionText.Text = vm.Description ?? "";
        SetText(AlsoText, vm.AlsoText);
        AdditionalEventsScroll.Visibility = string.IsNullOrEmpty(vm.AlsoText) ? Visibility.Collapsed : Visibility.Visible;
        SetText(StatusText, vm.StatusText);

        // Actions: equal halves when both are present, full width when alone.
        MoreButton.Visibility = vm.ShowMore ? Visibility.Visible : Visibility.Collapsed;
        JoinButton.Visibility = vm.ShowJoin ? Visibility.Visible : Visibility.Collapsed;
        ActionsRow.Visibility = vm.ShowMore || vm.ShowJoin ? Visibility.Visible : Visibility.Collapsed;
        bool both = vm.ShowMore && vm.ShowJoin;
        MoreColumn.Width = vm.ShowMore ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        JoinColumn.Width = vm.ShowJoin ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        ActionGapColumn.Width = both ? PodVisualSpec.ButtonGapColumn : new GridLength(0);
        double joinWidth = both
            ? (PodVisualSpec.GetNormalCardWidth(NormalPodSize.Medium) - 16 - PodVisualSpec.ButtonGap) / 2
            : PodVisualSpec.GetNormalCardWidth(NormalPodSize.Medium) - 16;
        JoinLabel.Text = MeasureLabel("Join Now") + ButtonPadding <= joinWidth ? "Join Now" : "Join";

        // Tooltips reveal full text, except in privacy mode.
        foreach (var tb in new[] { NormalTitle, ExpandedTitle, NormalChipText, HeaderCalendar, LocationText, AttendeesText, MeetingText, ZoneText })
        {
            ToolTipService.SetIsEnabled(tb, vm.AllowTooltips);
            if (tb != NormalTitle && tb != ExpandedTitle) tb.ToolTip = vm.AllowTooltips && !string.IsNullOrEmpty(tb.Text) ? tb.Text : null;
        }
        NormalTitle.ToolTip = vm.AllowTooltips ? vm.Title : null;
        ExpandedTitle.ToolTip = vm.AllowTooltips ? vm.Title : null;
        AutomationProperties.SetName(JoinButton, vm.AllowTooltips ? $"Join {vm.Title} in browser" : "Join meeting in browser");
    }

    private static void SetRow(FrameworkElement row, TextBlock text, string? value)
    {
        row.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        text.Text = value ?? "";
    }

    private static void SetText(TextBlock text, string? value)
    {
        text.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        text.Text = value ?? "";
    }

    private double MeasureBody(string text) => Measure(text, LocationText);

    private double MeasureLabel(string text) => Measure(text, JoinLabel);

    private double Measure(string text, TextBlock like)
    {
        var typeface = new Typeface(like.FontFamily, like.FontStyle, like.FontWeight, like.FontStretch);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, like.FontSize, Brushes.Black, dpi);
        return formatted.WidthIncludingTrailingWhitespace;
    }

    private void Join_Click(object sender, RoutedEventArgs e) => JoinRequested?.Invoke(this, InstanceKey);

    private void More_Click(object sender, RoutedEventArgs e) => MoreRequested?.Invoke(this, InstanceKey);
}
