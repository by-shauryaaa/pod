using System;
using System.Collections.Generic;

namespace AgyPet.Modules.Calendar;

public enum SelfResponse
{
    None,
    Accepted,
    Tentative,
    NeedsAction,
    Declined
}

public enum MeetingProvider
{
    GoogleMeet,
    Zoom,
    Teams,
    Webex
}

// A validated, allowlisted https meeting link. DisplayText comes from the validated URI only.
public sealed class MeetingLink
{
    public Uri Uri { get; init; } = null!;
    public MeetingProvider Provider { get; init; }

    public string DisplayText
    {
        get
        {
            string path = Uri.AbsolutePath.TrimEnd('/');
            return Uri.IdnHost + path;
        }
    }

    public override string ToString() => $"MeetingLink({Provider})";
}

// One event instance, normalised from Google. Holds only what the pod displays; no emails.
// ToString is redacted so event content can never reach crash logs.
public sealed class CalendarEvent
{
    public string InstanceKey { get; init; } = "";
    public string AccountId { get; init; } = "";
    public string CalendarId { get; init; } = "";
    public string Title { get; init; } = "";
    public bool DetailsHidden { get; init; }

    public DateTimeOffset StartUtc { get; init; }
    public DateTimeOffset EndUtc { get; init; }
    public bool IsAllDay { get; init; }
    public DateOnly? StartDate { get; init; }
    public DateOnly? EndDateExclusive { get; init; }

    public string? EventTimeZoneId { get; init; }
    public string? Location { get; init; }
    public string? Description { get; init; }
    public List<string> AttendeeNames { get; init; } = new();
    public int AttendeeCount { get; init; }
    public MeetingLink? Meeting { get; init; }
    public Uri? EventPage { get; init; }
    public SelfResponse Self { get; init; }
    // Google Calendar notification ("popup") reminders, minutes before the start, largest first.
    public List<int> ReminderMinutes { get; init; } = new();
    public string EventType { get; init; } = "default";
    public bool IsBirthday { get; init; }

    public TimeSpan Duration => EndUtc - StartUtc;

    public bool CoversDate(DateOnly date) =>
        IsAllDay && StartDate is { } s && EndDateExclusive is { } e && s <= date && date < e;

    public override string ToString() => $"CalendarEvent({InstanceKey})";
}
