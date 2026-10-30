using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Media;

namespace AgyPet.Modules.Calendar;

// Pure text formatting for the calendar card. Times follow the system 12/24-hour preference,
// rendered in the design's style: "5:30pm" or "17:30".
public static class TimeFormatter
{
    public static bool Is24Hour(CultureInfo culture) => culture.DateTimeFormat.ShortTimePattern.Contains('H');

    public static string FormatTime(DateTimeOffset instant, TimeZoneInfo zone, CultureInfo culture, bool dropZeroMinutes = false)
    {
        var local = TimeZoneInfo.ConvertTime(instant, zone).DateTime;
        if (Is24Hour(culture)) return local.ToString("HH:mm", CultureInfo.InvariantCulture);

        string am = culture.DateTimeFormat.AMDesignator;
        string pm = culture.DateTimeFormat.PMDesignator;
        if (string.IsNullOrWhiteSpace(am) || string.IsNullOrWhiteSpace(pm)) { am = "am"; pm = "pm"; }
        string designator = (local.Hour < 12 ? am : pm).Replace(".", "").Replace(" ", "").ToLower(culture);
        int hour = local.Hour % 12 == 0 ? 12 : local.Hour % 12;
        if (dropZeroMinutes && local.Minute == 0) return $"{hour}{designator}";
        return $"{hour}:{local.Minute:00}{designator}";
    }

    public static string FormatRange(CalendarEvent e, TimeZoneInfo zone, CultureInfo culture, bool dropZeroMinutes = false)
    {
        if (e.IsAllDay) return "All day";
        var start = TimeZoneInfo.ConvertTime(e.StartUtc, zone);
        var end = TimeZoneInfo.ConvertTime(e.EndUtc, zone);
        string a = FormatTime(e.StartUtc, zone, culture, dropZeroMinutes);
        string b = FormatTime(e.EndUtc, zone, culture, dropZeroMinutes);
        int days = (end.Date - start.Date).Days;
        if (days == 0) return $"{a} - {b}";
        if (days == 1 && e.Duration < TimeSpan.FromHours(24)) return $"{a} - {b} +1";
        string dayA = culture.DateTimeFormat.GetAbbreviatedDayName(start.DayOfWeek);
        string dayB = culture.DateTimeFormat.GetAbbreviatedDayName(end.DayOfWeek);
        return $"{dayA} {a} - {dayB} {b}";
    }

    public static string PhaseText(PhaseItem item, DateTimeOffset now, TimeZoneInfo zone, CultureInfo culture)
    {
        var e = item.Event;
        switch (item.Phase)
        {
            case CalendarPhase.Upcoming:
                var untilStart = e.StartUtc - now;
                if (untilStart >= TimeSpan.FromMinutes(60)) return $"at {FormatTime(e.StartUtc, zone, culture)}";
                return $"in {CeilMinutes(untilStart)} min";
            case CalendarPhase.StartingNow:
                return "Starting now";
            case CalendarPhase.InProgress:
            case CalendarPhase.LongMini:
                var left = e.EndUtc - now;
                if (left < TimeSpan.FromMinutes(60)) return $"Ends in {CeilMinutes(left)} min";
                return $"Until {FormatTime(e.EndUtc, zone, culture)}";
            case CalendarPhase.JustEnded:
                return "Just ended";
            case CalendarPhase.Birthday:
                return "Today";
            case CalendarPhase.AllDay:
                return "All day";
            default:
                return "";
        }
    }

    private static long CeilMinutes(TimeSpan span) => Math.Max(1, (long)Math.Ceiling(span.TotalSeconds / 60.0));

    // "GMT+5:30", "GMT-4", "GMT+5:45", "GMT".
    public static string FormatOffset(TimeSpan offset)
    {
        if (offset == TimeSpan.Zero) return "GMT";
        string sign = offset < TimeSpan.Zero ? "-" : "+";
        var abs = offset.Duration();
        return abs.Minutes == 0 ? $"GMT{sign}{abs.Hours}" : $"GMT{sign}{abs.Hours}:{abs.Minutes:00}";
    }

    // Local offset at the event's start; adds the event's own offset when it differs.
    public static string ZoneText(CalendarEvent e, TimeZoneInfo zone)
    {
        var instant = e.StartUtc;
        string local = FormatOffset(zone.GetUtcOffset(instant));
        if (string.IsNullOrEmpty(e.EventTimeZoneId)) return local;
        try
        {
            var eventZone = TimeZoneInfo.FindSystemTimeZoneById(e.EventTimeZoneId);
            var eventOffset = eventZone.GetUtcOffset(instant);
            if (eventOffset != zone.GetUtcOffset(instant)) return $"{local} · event {FormatOffset(eventOffset)}";
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            // Unknown zone: show the local offset only, never a guess.
        }
        return local;
    }

    public static Color ParseColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        try
        {
            if (ColorConverter.ConvertFromString(hex) is Color c) return Color.FromRgb(c.R, c.G, c.B);
        }
        catch (FormatException) { }
        return fallback;
    }

    // Black or white text, whichever contrasts more with the background (WCAG luminance).
    public static Color ContrastingText(Color background)
    {
        double L(byte channel)
        {
            double c = channel / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        double lum = 0.2126 * L(background.R) + 0.7152 * L(background.G) + 0.0722 * L(background.B);
        double withBlack = (lum + 0.05) / 0.05;
        double withWhite = 1.05 / (lum + 0.05);
        return withBlack >= withWhite ? Colors.Black : Colors.White;
    }
}

// Formats "Alicia Keys, Josh Williams, +7" to fit a width without ever truncating the count.
public static class AttendeeFormatter
{
    public static string Format(IReadOnlyList<string> names, int totalCount, double maxWidth, Func<string, double> measure)
    {
        if (names.Count == 0 || totalCount <= 0) return "";
        int shown = Math.Min(2, names.Count);
        for (; shown >= 1; shown--)
        {
            string text = Compose(names, shown, totalCount);
            if (measure(text) <= maxWidth) return text;
        }

        // Even one name is too wide: trim the name, keep the count.
        int rest = totalCount - 1;
        string suffix = rest > 0 ? $", +{rest}" : "";
        string name = names[0];
        while (name.Length > 1 && measure(name + "…" + suffix) > maxWidth) name = name[..^1];
        return name + "…" + suffix;
    }

    private static string Compose(IReadOnlyList<string> names, int shown, int total)
    {
        string text = string.Join(", ", names.GetRange(0, shown));
        int rest = total - shown;
        return rest > 0 ? $"{text}, +{rest}" : text;
    }
}

internal static class ListExtensions
{
    public static List<string> GetRange(this IReadOnlyList<string> list, int index, int count)
    {
        var result = new List<string>(count);
        for (int i = index; i < index + count && i < list.Count; i++) result.Add(list[i]);
        return result;
    }
}
