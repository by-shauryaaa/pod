using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;
using AgyPet.Config;

namespace AgyPet.Modules.Calendar;

public sealed record TodayEventRowModel(
    string InstanceKey,
    string Title,
    string TimeText,
    string CalendarName,
    Color SwatchColor,
    bool IsHighlighted,
    bool IsJoinable);

public sealed record TodayEventsModel(
    string Header,
    string Secondary,
    IReadOnlyList<TodayEventRowModel> Rows,
    string? HighlightedKey,
    bool Joinable,
    string Signature);

public static class TodayEventsRules
{
    public static TodayEventsModel Build(
        IEnumerable<CalendarEvent> events,
        DateTimeOffset now,
        TimeZoneInfo zone,
        CalendarSettings settings,
        Func<CalendarEvent, CalendarSelection?> calendarOf,
        bool privacy = false,
        CultureInfo? culture = null,
        bool isDemo = false)
    {
        culture ??= CultureInfo.CurrentCulture;
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var today = DateOnly.FromDateTime(local.DateTime);
        var todayStartLocal = today.ToDateTime(TimeOnly.MinValue);
        var tomorrowStartLocal = today.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var todayStartUtc = new DateTimeOffset(todayStartLocal, zone.GetUtcOffset(todayStartLocal)).ToUniversalTime();
        var todayEndUtc = new DateTimeOffset(tomorrowStartLocal, zone.GetUtcOffset(tomorrowStartLocal)).ToUniversalTime();

        var todayEvents = new List<CalendarEvent>();
        foreach (var e in events)
        {
            if (settings.HideDeclined && e.Self == SelfResponse.Declined) continue;
            if (!settings.ShowBirthdays && e.IsBirthday) continue;
            bool isToday = e.IsAllDay ? e.CoversDate(today) : (e.StartUtc < todayEndUtc && e.EndUtc > todayStartUtc);
            if (isToday) todayEvents.Add(e);
        }

        int Order(CalendarEvent e) => calendarOf(e)?.Order ?? int.MaxValue;
        todayEvents.Sort((a, b) =>
        {
            int catA = a.IsBirthday ? 0 : a.IsAllDay ? 1 : 2;
            int catB = b.IsBirthday ? 0 : b.IsAllDay ? 1 : 2;
            if (catA != catB) return catA.CompareTo(catB);
            if (catA < 2)
            {
                int ord = Order(a).CompareTo(Order(b));
                if (ord != 0) return ord;
                return string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
            }
            int startComp = a.StartUtc.CompareTo(b.StartUtc);
            if (startComp != 0) return startComp;
            int calOrd = Order(a).CompareTo(Order(b));
            if (calOrd != 0) return calOrd;
            return string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
        });

        TimeSpan lead = TimeSpan.FromMinutes(settings.AutoExpandLeadMinutes);
        CalendarEvent? highlighted = todayEvents.FirstOrDefault(e => !e.IsAllDay && now >= e.StartUtc - lead && now < e.EndUtc);
        bool joinable = highlighted != null && !privacy && highlighted.Meeting != null && now >= highlighted.StartUtc - lead && now < highlighted.EndUtc;

        string header;
        string secondary;
        if (isDemo)
        {
            header = "2 more events";
            secondary = "Wed 28";
        }
        else
        {
            secondary = local.ToString("ddd d", culture);
            int totalToday = todayEvents.Count;
            int endedCount = todayEvents.Count(e => !e.IsAllDay && e.EndUtc <= now);
            if (totalToday == 0)
            {
                header = "No events today";
            }
            else if (endedCount == 0)
            {
                header = totalToday == 1 ? "1 event today" : $"{totalToday} events today";
            }
            else
            {
                int remainingExcludingHighlighted = todayEvents.Count(e => (e.IsAllDay || e.EndUtc > now) && e != highlighted);
                if (remainingExcludingHighlighted == 0) header = "No more events";
                else if (remainingExcludingHighlighted == 1) header = "1 more event";
                else header = $"{remainingExcludingHighlighted} more events";
            }
        }

        var candidateEvents = isDemo
            ? todayEvents.Take(4)
            : todayEvents.Where(e => e.IsAllDay || e.EndUtc > now).Take(4);

        var rows = new List<TodayEventRowModel>();
        foreach (var e in candidateEvents)
        {
            bool isHigh = e == highlighted;
            bool isJoin = isHigh && joinable;
            bool hidden = privacy || e.DetailsHidden;
            string title = hidden ? CalendarPresenter.Busy : e.Title;
            string calName = privacy ? "Calendar" : (calendarOf(e)?.Name ?? "");
            Color swatch = TimeFormatter.ParseColor(calendarOf(e)?.ColorHex, CalendarPresenter.DefaultChipColor);
            string timeText = e.IsAllDay ? "All Day" : TimeFormatter.FormatRange(e, zone, culture, dropZeroMinutes: true);
            rows.Add(new TodayEventRowModel(e.InstanceKey, title, timeText, calName, swatch, isHigh, isJoin));
        }

        string signature = $"{header}|{secondary}|{highlighted?.InstanceKey}|{joinable}|{string.Join(";", rows.Select(r => $"{r.InstanceKey}:{r.Title}:{r.TimeText}:{r.IsHighlighted}:{r.IsJoinable}"))}";
        return new TodayEventsModel(header, secondary, rows, highlighted?.InstanceKey, joinable, signature);
    }
}
