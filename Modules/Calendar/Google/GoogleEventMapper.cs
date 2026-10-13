using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AgyPet.Modules.Calendar.Google;

public sealed record MapperContext(
    string AccountId,
    string CalendarId,
    string? CalendarTimeZone,
    bool HideDeclined,
    // freeBusyReader calendars expose times only.
    bool DetailsHidden,
    IReadOnlyList<int>? DefaultReminders = null);

// Maps Google Calendar API v3 event JSON to CalendarEvent, applying the module's filters.
public static class GoogleEventMapper
{
    // Google's contacts-birthday calendar (when it appears as its own calendar).
    public const string ContactsBirthdayCalendarId = "addressbook#contacts@group.v.calendar.google.com";
    public const int MaxDescription = 4096;
    public const int MaxAttendeeNames = 50;

    public static CalendarEvent? Map(JsonElement item, MapperContext ctx)
    {
        if (Str(item, "status") == "cancelled") return null;
        string eventType = Str(item, "eventType") ?? "default";
        if (eventType is "workingLocation" or "outOfOffice") return null;
        bool isBirthday = eventType == "birthday" || ctx.CalendarId == ContactsBirthdayCalendarId;

        string? id = Str(item, "id");
        if (string.IsNullOrEmpty(id)) return null;
        if (!item.TryGetProperty("start", out var start) || !item.TryGetProperty("end", out var end)) return null;

        // Attendees: self response; everyone else except rooms counts.
        var self = SelfResponse.None;
        var names = new List<string>();
        int count = 0;
        if (item.TryGetProperty("attendees", out var attendees) && attendees.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in attendees.EnumerateArray())
            {
                if (Bool(a, "resource")) continue;
                if (Bool(a, "self"))
                {
                    self = Str(a, "responseStatus") switch
                    {
                        "accepted" => SelfResponse.Accepted,
                        "tentative" => SelfResponse.Tentative,
                        "declined" => SelfResponse.Declined,
                        "needsAction" => SelfResponse.NeedsAction,
                        _ => SelfResponse.None
                    };
                    continue;
                }
                count++;
                if (names.Count < MaxAttendeeNames)
                {
                    string? name = EventText.Clean(Str(a, "displayName"), 80, singleLine: true);
                    if (name == null)
                    {
                        string? email = Str(a, "email");
                        int at = email?.IndexOf('@') ?? -1;
                        name = at > 0 ? EventText.Clean(email![..at], 80, singleLine: true) : null;
                    }
                    if (name != null) names.Add(name);
                }
            }
        }
        if (ctx.HideDeclined && self == SelfResponse.Declined && !isBirthday) return null;

        bool hidden = ctx.DetailsHidden || (Str(item, "summary") == null && Str(item, "visibility") is "private" or "confidential");
        string title = EventText.Clean(Str(item, "summary"), 300, singleLine: true)
            ?? (hidden ? "Busy" : "(No title)");

        // Meeting link (conference data first) is detected from raw text, before cleaning.
        var conferenceUris = new List<string?>();
        if (item.TryGetProperty("conferenceData", out var conf) && conf.TryGetProperty("entryPoints", out var eps) && eps.ValueKind == JsonValueKind.Array)
        {
            foreach (var ep in eps.EnumerateArray())
            {
                if (Str(ep, "entryPointType") == "video") conferenceUris.Add(Str(ep, "uri"));
            }
        }
        string? rawLocation = Str(item, "location");
        string? rawDescription = Str(item, "description");
        var meeting = hidden ? null : MeetingLinkDetector.Detect(conferenceUris, Str(item, "hangoutLink"), rawLocation, rawDescription);
        // The link has its own row, so the provider's join boilerplate is dropped from the description.
        bool dropBoilerplate = meeting != null;

        var ev = new CalendarEvent
        {
            InstanceKey = InstanceKeyFor(ctx.AccountId, ctx.CalendarId, id),
            AccountId = ctx.AccountId,
            CalendarId = ctx.CalendarId,
            Title = title,
            DetailsHidden = hidden,
            EventTimeZoneId = Str(start, "timeZone") ?? ctx.CalendarTimeZone,
            Location = hidden ? null : EventText.Clean(rawLocation, 300, singleLine: true),
            Description = hidden ? null : EventText.Clean(rawDescription, MaxDescription, dropConferenceBoilerplate: dropBoilerplate),
            AttendeeNames = hidden ? new List<string>() : names,
            AttendeeCount = hidden ? 0 : count,
            Meeting = meeting,
            EventPage = MeetingLinkDetector.ValidateEventPage(Str(item, "htmlLink")),
            Self = self,
            ReminderMinutes = hidden ? new List<int>() : ReminderMinutesFor(item, ctx),
            EventType = eventType,
            IsBirthday = isBirthday,
            IsAllDay = Str(start, "date") != null,
            StartDate = ParseDate(Str(start, "date")),
            EndDateExclusive = ParseDate(Str(end, "date")),
            StartUtc = ParseInstant(start) ?? DateTimeOffset.MinValue,
            EndUtc = ParseInstant(end) ?? DateTimeOffset.MinValue
        };

        if (ev.IsAllDay)
        {
            if (ev.StartDate == null) return null;
            // All-day dates are floating; keep instants for ordering only.
            var s = ev.StartDate.Value;
            var e = ev.EndDateExclusive ?? s.AddDays(1);
            return Copy(ev, s, e);
        }
        if (ev.StartUtc == DateTimeOffset.MinValue || ev.EndUtc == DateTimeOffset.MinValue) return null;
        return ev;
    }

    private static CalendarEvent Copy(CalendarEvent ev, DateOnly start, DateOnly endExclusive) => new()
    {
        InstanceKey = ev.InstanceKey,
        AccountId = ev.AccountId,
        CalendarId = ev.CalendarId,
        Title = ev.Title,
        DetailsHidden = ev.DetailsHidden,
        EventTimeZoneId = ev.EventTimeZoneId,
        Location = ev.Location,
        Description = ev.Description,
        AttendeeNames = ev.AttendeeNames,
        AttendeeCount = ev.AttendeeCount,
        Meeting = ev.Meeting,
        EventPage = ev.EventPage,
        Self = ev.Self,
        ReminderMinutes = ev.ReminderMinutes,
        EventType = ev.EventType,
        IsBirthday = ev.IsBirthday,
        IsAllDay = true,
        StartDate = start,
        EndDateExclusive = endExclusive <= start ? start.AddDays(1) : endExclusive,
        StartUtc = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
        EndUtc = new DateTimeOffset(endExclusive.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
    };

    // Notification reminders only (email reminders put nothing on screen). An event either
    // uses its calendar's defaults or lists its own overrides.
    public static List<int> ReminderMinutesFor(JsonElement item, MapperContext ctx)
    {
        IEnumerable<int> minutes = Array.Empty<int>();
        bool useDefault = true;
        if (item.TryGetProperty("reminders", out var reminders) && reminders.ValueKind == JsonValueKind.Object)
        {
            useDefault = Bool(reminders, "useDefault");
            if (!useDefault) minutes = PopupMinutes(reminders, "overrides");
        }
        if (useDefault) minutes = ctx.DefaultReminders ?? Array.Empty<int>();
        return minutes.Where(m => m >= 0).Distinct().OrderByDescending(m => m).ToList();
    }

    public static IEnumerable<int> PopupMinutes(JsonElement owner, string arrayName)
    {
        if (!owner.TryGetProperty(arrayName, out var list) || list.ValueKind != JsonValueKind.Array) yield break;
        foreach (var r in list.EnumerateArray())
        {
            if (Str(r, "method") == "popup" && r.TryGetProperty("minutes", out var m) && m.TryGetInt32(out int value)) yield return value;
        }
    }

    public static string InstanceKeyFor(string accountId, string calendarId, string eventId)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{accountId}\n{calendarId}\n{eventId}"));
        return Convert.ToHexString(bytes, 0, 16).ToLowerInvariant();
    }

    private static DateTimeOffset? ParseInstant(JsonElement time)
    {
        string? value = Str(time, "dateTime");
        if (value == null) return null;
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto)
            ? dto.ToUniversalTime()
            : null;
    }

    private static DateOnly? ParseDate(string? value) =>
        value != null && DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    internal static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    internal static bool Bool(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
