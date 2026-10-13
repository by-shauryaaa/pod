using System;
using System.Collections.Generic;
using System.Linq;

namespace AgyPet.Modules.Calendar;

// Ranked lowest-first: the card shows the best-ranked eligible item.
public enum CalendarPhase
{
    StartingNow = 0,
    Upcoming = 1,
    InProgress = 2,
    JustEnded = 3,
    Birthday = 4,
    AllDay = 5,
    LongMini = 6
}

public enum CalendarCardForm
{
    Hidden,
    Normal,
    Mini
}

public sealed record PhaseOptions(
    bool ShowAllDay = false,
    bool ShowBirthdays = true,
    // Off (default): an event shows from its earliest reminder (if it has one), as it starts
    // and in its last 5 minutes. On: it stays for its whole duration (long events shrink to
    // the Mini) and briefly after it ends.
    bool ShowWholeDuration = false);

// Once-a-morning birthday display state, persisted by the module.
public sealed record BirthdayState(DateOnly? ShownDate, DateTimeOffset? DisplayStartedUtc, bool Hovered);

public sealed record PhaseInput(
    IReadOnlyList<CalendarEvent> Events,
    DateTimeOffset NowUtc,
    TimeZoneInfo Zone,
    PhaseOptions Options,
    BirthdayState Birthday,
    bool UserActive,
    Func<CalendarEvent, int>? CalendarOrder = null);

public sealed record PhaseItem(CalendarEvent Event, CalendarPhase Phase);

public sealed record PhaseResult(
    PhaseItem? Primary,
    IReadOnlyList<PhaseItem> Others,
    CalendarCardForm Form,
    DateTimeOffset NextChangeUtc,
    // True when a pending birthday should start its 5-minute morning display now.
    bool StartBirthdayDisplay,
    IReadOnlyList<CalendarEvent> BirthdaysShown);

// Pure: decides what the calendar card shows at an instant and when that can next change.
public static class PhaseEngine
{
    public static readonly TimeSpan StartingNowBefore = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan StartingNowAfter = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan JustEndedFor = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan EndingSoonFor = TimeSpan.FromMinutes(5);
    // A "1 day before" reminder still notifies, but the card appears at most this early.
    public static readonly TimeSpan MaxPreStartDisplay = TimeSpan.FromHours(2);
    public static readonly TimeSpan LongEventThreshold = TimeSpan.FromHours(4);
    public static readonly TimeSpan LongEventNormalFor = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan BirthdayDisplayFor = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan BirthdayWindowStart = TimeSpan.FromHours(8);
    public static readonly TimeSpan BirthdayWindowEnd = TimeSpan.FromHours(12);
    private static readonly TimeSpan IdleRecheck = TimeSpan.FromMinutes(5);

    public static bool IsLong(CalendarEvent e) => !e.IsAllDay && e.Duration >= LongEventThreshold;

    // How long before the start the card appears: the event's earliest notification reminder,
    // capped; events without reminders don't appear before "Starting now".
    public static TimeSpan? PreStartWindow(CalendarEvent e)
    {
        int minutes = e.ReminderMinutes.Where(m => m > 0).DefaultIfEmpty(0).Max();
        if (minutes <= 0) return null;
        var window = TimeSpan.FromMinutes(minutes);
        return window > MaxPreStartDisplay ? MaxPreStartDisplay : window;
    }

    // When the card first becomes visible for an event.
    public static DateTimeOffset VisibleFrom(CalendarEvent e) =>
        e.StartUtc - (PreStartWindow(e) ?? StartingNowBefore);

    public static PhaseResult Evaluate(PhaseInput input)
    {
        var now = input.NowUtc;
        var changes = new List<DateTimeOffset>();
        var candidates = new List<PhaseItem>();

        foreach (var e in input.Events)
        {
            if (e.IsAllDay || e.IsBirthday) continue;
            var phase = TimedPhase(e, now, input.Options.ShowWholeDuration, changes);
            if (phase is { } p) candidates.Add(new PhaseItem(e, p));
        }

        bool anyActiveTimed = candidates.Any(c => c.Phase is CalendarPhase.StartingNow or CalendarPhase.Upcoming or CalendarPhase.InProgress);
        // "Just ended" only shows when nothing else timed is eligible.
        if (anyActiveTimed) candidates.RemoveAll(c => c.Phase == CalendarPhase.JustEnded);
        bool normalTimed = candidates.Any(c => c.Phase <= CalendarPhase.JustEnded);
        bool anyTimed = candidates.Count > 0;

        var localNow = TimeZoneInfo.ConvertTime(now, input.Zone);
        var today = DateOnly.FromDateTime(localNow.DateTime);
        changes.Add(LocalToUtc(today.AddDays(1), TimeSpan.Zero, input.Zone));

        // Birthdays: once per local day, first moment the user is active between 08:00 and 12:00.
        bool startBirthday = false;
        var birthdays = new List<CalendarEvent>();
        if (input.Options.ShowBirthdays)
        {
            birthdays = input.Events.Where(e => e.IsBirthday && e.CoversDate(today)).ToList();
            if (birthdays.Count > 0)
            {
                var b = input.Birthday;
                bool shownToday = b.ShownDate == today;
                if (shownToday && b.DisplayStartedUtc is { } started)
                {
                    var ends = started + BirthdayDisplayFor;
                    if (now < ends || b.Hovered)
                    {
                        foreach (var e in birthdays) candidates.Add(new PhaseItem(e, CalendarPhase.Birthday));
                        if (now < ends) changes.Add(ends);
                    }
                }
                else if (!shownToday)
                {
                    var windowStart = LocalToUtc(today, BirthdayWindowStart, input.Zone);
                    var windowEnd = LocalToUtc(today, BirthdayWindowEnd, input.Zone);
                    if (now < windowStart) changes.Add(windowStart);
                    else if (now < windowEnd)
                    {
                        changes.Add(windowEnd);
                        // Waits for timed events that occupy the normal card; rechecks activity each minute.
                        if (input.UserActive && !normalTimed) startBirthday = true;
                        else changes.Add(now + TimeSpan.FromMinutes(1));
                    }
                }
            }
        }

        // All-day events (optional) only when no timed event is eligible.
        if (input.Options.ShowAllDay && !anyTimed)
        {
            foreach (var e in input.Events.Where(e => e.IsAllDay && !e.IsBirthday && e.CoversDate(today)))
                candidates.Add(new PhaseItem(e, CalendarPhase.AllDay));
        }

        var ordered = Order(candidates, input.CalendarOrder);
        var primary = ordered.FirstOrDefault();
        var others = ordered.Skip(1).ToList();
        var form = primary == null ? CalendarCardForm.Hidden
            : primary.Phase == CalendarPhase.LongMini ? CalendarCardForm.Mini
            : CalendarCardForm.Normal;

        // Countdown text changes on minute boundaries aligned to the event, not the clock.
        if (primary is { Phase: CalendarPhase.Upcoming }) changes.Add(NextMinuteBoundary(primary.Event.StartUtc, now));
        if (primary is { Phase: CalendarPhase.InProgress }) changes.Add(NextMinuteBoundary(primary.Event.EndUtc, now));

        var next = changes.Where(c => c > now).DefaultIfEmpty(now + IdleRecheck).Min();
        if (next > now + IdleRecheck) next = now + IdleRecheck;

        return new PhaseResult(primary, others, form, next, startBirthday,
            candidates.Where(c => c.Phase == CalendarPhase.Birthday).Select(c => c.Event).ToList());
    }

    private static CalendarPhase? TimedPhase(CalendarEvent e, DateTimeOffset now, bool wholeDuration, List<DateTimeOffset> changes)
    {
        var s = e.StartUtc;
        var end = e.EndUtc < s ? s : e.EndUtc;
        var visibleFrom = VisibleFrom(e);
        if (!wholeDuration) return KeyMomentPhase(s, end, now, visibleFrom, changes);

        bool isLong = IsLong(e);
        var startingFrom = s - StartingNowBefore;
        var startingUntil = s + StartingNowAfter;
        var justEndedFrom = end > startingUntil ? end : startingUntil;
        var justEndedUntil = end + JustEndedFor;

        changes.Add(visibleFrom);
        changes.Add(startingFrom);
        changes.Add(startingUntil);
        changes.Add(end);
        if (isLong) changes.Add(s + LongEventNormalFor);
        else changes.Add(justEndedUntil);

        if (now < visibleFrom) return null;
        if (now < startingFrom) return CalendarPhase.Upcoming;
        if (now < startingUntil) return CalendarPhase.StartingNow;
        if (isLong)
        {
            if (now >= end) return null;
            return now < s + LongEventNormalFor ? CalendarPhase.InProgress : CalendarPhase.LongMini;
        }
        if (now < end) return CalendarPhase.InProgress;
        if (now >= justEndedFrom && now < justEndedUntil) return CalendarPhase.JustEnded;
        return null;
    }

    // Default: from the earliest reminder (if any), as it starts, and in its last 5 minutes.
    // Nothing shows in between or after the end; short events stay continuous.
    private static CalendarPhase? KeyMomentPhase(DateTimeOffset s, DateTimeOffset end, DateTimeOffset now, DateTimeOffset visibleFrom, List<DateTimeOffset> changes)
    {
        var startingFrom = s - StartingNowBefore;
        var startingUntil = s + StartingNowAfter;
        var endingFrom = end - EndingSoonFor;
        if (endingFrom < startingUntil) endingFrom = startingUntil;

        changes.Add(visibleFrom);
        changes.Add(startingFrom);
        changes.Add(startingUntil);
        changes.Add(endingFrom);
        changes.Add(end);

        if (now < visibleFrom) return null;
        if (now < startingFrom) return CalendarPhase.Upcoming;
        if (now < startingUntil) return CalendarPhase.StartingNow;
        if (now < endingFrom) return null;
        if (now < end) return CalendarPhase.InProgress;
        return null;
    }

    private static List<PhaseItem> Order(List<PhaseItem> items, Func<CalendarEvent, int>? calendarOrder)
    {
        return items
            .OrderBy(i => (int)i.Phase)
            .ThenBy(i => i.Phase switch
            {
                CalendarPhase.InProgress => -i.Event.StartUtc.UtcTicks, // Latest start first.
                CalendarPhase.JustEnded => -i.Event.EndUtc.UtcTicks,
                _ => i.Event.StartUtc.UtcTicks
            })
            .ThenBy(i => i.Event.Meeting == null ? 1 : 0)
            .ThenBy(i => i.Event.Self is SelfResponse.Accepted or SelfResponse.None ? 0 : 1)
            .ThenBy(i => calendarOrder?.Invoke(i.Event) ?? 0)
            .ThenBy(i => i.Event.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(i => i.Event.InstanceKey, StringComparer.Ordinal)
            .ToList();
    }

    // Instant at which ⌈(target − now) / 1 min⌉ next decreases.
    public static DateTimeOffset NextMinuteBoundary(DateTimeOffset target, DateTimeOffset now)
    {
        double remaining = (target - now).TotalSeconds;
        if (remaining <= 0) return now + TimeSpan.FromMinutes(1);
        long minutes = (long)Math.Ceiling(remaining / 60.0);
        return target - TimeSpan.FromMinutes(minutes - 1);
    }

    // Local wall-clock time on a date → UTC, resolving DST gaps forward and overlaps to the first instant.
    public static DateTimeOffset LocalToUtc(DateOnly date, TimeSpan timeOfDay, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue).Add(timeOfDay);
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local))
        {
            // Spring-forward gap: move forward by the gap length.
            var probe = local;
            while (zone.IsInvalidTime(probe)) probe = probe.AddMinutes(15);
            local = probe;
        }
        TimeSpan offset = zone.IsAmbiguousTime(local)
            ? zone.GetAmbiguousTimeOffsets(local).Max()
            : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
}
