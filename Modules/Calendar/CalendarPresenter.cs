using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls;

namespace AgyPet.Modules.Calendar;

public enum CardLayout
{
    Mini,
    Normal,
    Expanded
}

// Everything the calendar card displays. Built by CalendarPresenter; privacy redaction happens
// there, so the view never sees hidden fields.
public sealed class CalendarCardViewModel
{
    public CardLayout Layout { get; init; }
    public string InstanceKey { get; init; } = "";
    public Geometry Icon { get; init; } = MaterialSymbols.Today;
    public string PhaseText { get; init; } = "";
    public string ChipText { get; init; } = "";
    public Color ChipBackground { get; init; }
    public Color ChipForeground { get; init; }
    public bool ShowChip { get; init; }
    public string Title { get; init; } = "";
    public string HeaderTime { get; init; } = "";
    public string HeaderCalendar { get; init; } = "";
    public Color SwatchColor { get; init; }
    public bool ShowSwatch { get; init; }
    public string? Location { get; init; }
    public IReadOnlyList<string> AttendeeNames { get; init; } = Array.Empty<string>();
    public int AttendeeCount { get; init; }
    public string? MeetingText { get; init; }
    public string? ZoneText { get; init; }
    public string? Description { get; init; }
    public string? AlsoText { get; init; }
    public string? StatusText { get; init; }
    public bool ShowJoin { get; init; }
    public bool ShowMore { get; init; }
    public bool AllowTooltips { get; init; }

    public override string ToString() => $"CalendarCardViewModel({Layout})";
}

public sealed record PresenterInput(
    PhaseResult Result,
    DateTimeOffset NowUtc,
    TimeZoneInfo Zone,
    CultureInfo Culture,
    CardLayout Layout,
    bool Privacy,
    Func<CalendarEvent, CalendarSelection?> CalendarOf,
    string? StatusText = null);

public static class CalendarPresenter
{
    public static readonly Color DefaultChipColor = Color.FromRgb(0x9F, 0xEE, 0xFF);
    public static readonly Color PrivacyChipColor = Color.FromRgb(0xCC, 0xCC, 0xCC);
    public const string Busy = "Busy";

    public static CalendarCardViewModel? Build(PresenterInput input)
    {
        var primary = input.Result.Primary;
        if (primary == null) return null;
        var e = primary.Event;
        var calendar = input.CalendarOf(e);
        var chipColor = TimeFormatter.ParseColor(calendar?.ColorHex, DefaultChipColor);
        bool privacy = input.Privacy;
        bool hidden = privacy || e.DetailsHidden;

        int others = input.Result.Others.Count;
        string phase = TimeFormatter.PhaseText(primary, input.NowUtc, input.Zone, input.Culture);
        if (others > 0) phase += $" +{others}";

        var icon = primary.Phase switch
        {
            CalendarPhase.Upcoming => MaterialSymbols.EventUpcoming,
            CalendarPhase.Birthday => MaterialSymbols.Cake,
            _ => MaterialSymbols.Today
        };

        string title = privacy ? Busy : e.Title;
        if (primary.Phase == CalendarPhase.Birthday && !privacy && input.Result.BirthdaysShown.Count > 1)
            title = $"{e.Title} +{input.Result.BirthdaysShown.Count - 1}";

        string headerTime = primary.Phase switch
        {
            CalendarPhase.Birthday => "Birthday",
            CalendarPhase.AllDay => "All day",
            _ => TimeFormatter.FormatRange(e, input.Zone, input.Culture)
        };

        string? also = null;
        if (!privacy && others > 0)
        {
            also = string.Join("\n", input.Result.Others.Select(next =>
            {
                string when = next.Event.IsBirthday ? "Birthday" : next.Event.IsAllDay ? "All day"
                    : TimeFormatter.FormatTime(next.Event.StartUtc, input.Zone, input.Culture);
                return $"Also: {when} {next.Event.Title}";
            }));
        }

        bool trimmedContent = e.Description != null || e.AttendeeCount > 2;
        return new CalendarCardViewModel
        {
            Layout = input.Layout,
            InstanceKey = e.InstanceKey,
            Icon = icon,
            PhaseText = phase,
            ChipText = calendar?.Name ?? "",
            ChipBackground = chipColor,
            ChipForeground = TimeFormatter.ContrastingText(chipColor),
            ShowChip = !privacy && !string.IsNullOrEmpty(calendar?.Name),
            Title = title,
            HeaderTime = headerTime,
            HeaderCalendar = privacy ? Busy : calendar?.Name ?? "",
            SwatchColor = chipColor,
            ShowSwatch = !privacy && calendar != null,
            Location = hidden ? null : e.Location,
            AttendeeNames = hidden ? Array.Empty<string>() : e.AttendeeNames,
            AttendeeCount = hidden ? 0 : e.AttendeeCount,
            MeetingText = privacy ? null : e.Meeting?.DisplayText,
            ZoneText = e.IsAllDay ? null : TimeFormatter.ZoneText(e, input.Zone),
            Description = hidden ? null : e.Description,
            AlsoText = also,
            StatusText = input.StatusText,
            ShowJoin = e.Meeting != null,
            ShowMore = !privacy && (e.EventPage != null || trimmedContent),
            AllowTooltips = !privacy
        };
    }

    // Toast text for a reminder; privacy keeps it anonymous.
    public static (string Title, string Body) ReminderText(CalendarEvent e, DateTimeOffset nowUtc, CalendarSelection? calendar,
        TimeZoneInfo zone, CultureInfo culture, bool privacy)
    {
        var untilStart = e.StartUtc - nowUtc;
        string title = untilStart > TimeSpan.FromSeconds(59)
            ? $"Starting in {Math.Max(1, (long)Math.Ceiling(untilStart.TotalMinutes))} min · Pod"
            : "Starting now · Pod";
        string range = TimeFormatter.FormatRange(e, zone, culture);
        string body = privacy
            ? $"{Busy}\nStarts {TimeFormatter.FormatTime(e.StartUtc, zone, culture)}"
            : $"{e.Title}\n{(calendar?.Name is { Length: > 0 } name ? name + " · " : "")}{range}";
        return (title, body);
    }
}
