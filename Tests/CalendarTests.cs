using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Modules.Calendar;
using AgyPet.Modules.Calendar.Google;
using AgyPet.Security;
using AgyPet.Utils;

static class CalendarTests
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception("Calendar: " + message); }

    static readonly TimeZoneInfo Ist = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
    static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
    static readonly CultureInfo Us = new("en-US", false);
    static readonly CultureInfo Gb = new("en-GB", false);

    public static void Run()
    {
        PhaseEngineTests();
        BirthdayTests();
        DstTests();
        FormatterTests();
        LinkTests();
        TextTests();
        MapperTests();
        ClientTests();
        PresenterTests();
        StorageTests();
        AuthTests();
        SyncTests();
        TodayEventsTests();
        RunOnDispatcher(ModuleIntegrationTest);
        Console.WriteLine("Calendar phase engine, birthdays, DST, formatting, links, mapper, OAuth client, presenter, storage, sign-in, sync and module reminder/privacy/secret-hygiene tests passed.");
    }

    // ---------- Helpers ----------

    static CalendarEvent Timed(string key, DateTimeOffset start, TimeSpan duration, bool meeting = false, string title = "Event", SelfResponse self = SelfResponse.None, int[]? reminders = null)
    {
        MeetingLinkDetector.TryValidate("https://meet.google.com/abc-pqr-xyz", out var link);
        return new CalendarEvent
        {
            InstanceKey = key, AccountId = "a", CalendarId = "c", Title = title,
            StartUtc = start, EndUtc = start + duration, Meeting = meeting ? link : null, Self = self,
            ReminderMinutes = (reminders ?? Array.Empty<int>()).OrderByDescending(m => m).ToList()
        };
    }

    static CalendarEvent AllDay(string key, DateOnly date, bool birthday = false, string title = "All day") => new()
    {
        InstanceKey = key, AccountId = "a", CalendarId = "c", Title = title, IsAllDay = true, IsBirthday = birthday,
        StartDate = date, EndDateExclusive = date.AddDays(1),
        StartUtc = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
        EndUtc = new DateTimeOffset(date.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
    };

    static PhaseResult Eval(IReadOnlyList<CalendarEvent> events, DateTimeOffset now, PhaseOptions? options = null,
        BirthdayState? birthday = null, bool active = true, TimeZoneInfo? zone = null) =>
        PhaseEngine.Evaluate(new PhaseInput(events, now, zone ?? Ist, options ?? new PhaseOptions(), birthday ?? new BirthdayState(null, null, false), active));

    static DateTimeOffset IstTime(int hour, int minute) => new(2026, 10, 13, hour, minute, 0, TimeSpan.FromHours(5.5));

    // ---------- Phase engine ----------

    static void PhaseEngineTests()
    {
        var s = IstTime(17, 30);
        var whole = new PhaseOptions(ShowWholeDuration: true);

        // Default: a 2-hour event with a 10-minute reminder shows from the reminder, as it starts,
        // and in its last 5 minutes — not in between, and not after it ends.
        var e = Timed("e", s, TimeSpan.FromHours(2), reminders: new[] { 10 });
        var one = new[] { e };
        CalendarPhase? P(DateTimeOffset now, PhaseOptions? o = null) => Eval(one, now, o).Primary?.Phase;

        Check(P(s - TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1)) == null, "hidden before the earliest reminder");
        Check(P(s - TimeSpan.FromMinutes(10)) == CalendarPhase.Upcoming, "appears at its reminder");
        Check(P(s - TimeSpan.FromSeconds(61)) == CalendarPhase.Upcoming, "upcoming until 1 min before");
        Check(P(s - TimeSpan.FromSeconds(60)) == CalendarPhase.StartingNow, "starting now from 1 min before");
        Check(P(s + TimeSpan.FromSeconds(119)) == CalendarPhase.StartingNow, "starting now until 2 min after");
        Check(P(s + TimeSpan.FromMinutes(2)) == null, "hidden while in progress");
        Check(P(s + TimeSpan.FromMinutes(60)) == null, "hidden in the middle");
        Check(P(s + TimeSpan.FromMinutes(115) - TimeSpan.FromSeconds(1)) == null, "hidden until the last 5 minutes");
        Check(P(s + TimeSpan.FromMinutes(115)) == CalendarPhase.InProgress, "shows in the last 5 minutes");
        Check(TimeFormatter.PhaseText(new PhaseItem(e, CalendarPhase.InProgress), s + TimeSpan.FromMinutes(116), Ist, Us) == "Ends in 4 min", "ends-in text");
        Check(P(s + TimeSpan.FromHours(2)) == null, "gone at the end");
        Check(Eval(one, s + TimeSpan.FromMinutes(30)).NextChangeUtc <= s + TimeSpan.FromMinutes(115), "wakes for the last 5 minutes");

        // Earliest of several reminders wins; email-only or no reminders → nothing before "Starting now".
        var multi = Timed("multi", s, TimeSpan.FromHours(1), reminders: new[] { 30, 5 });
        Check(Eval(new[] { multi }, s - TimeSpan.FromMinutes(30)).Primary?.Phase == CalendarPhase.Upcoming, "earliest reminder decides");
        var none = Timed("none", s, TimeSpan.FromHours(1));
        Check(Eval(new[] { none }, s - TimeSpan.FromMinutes(5)).Primary == null, "no reminders: not shown before the start");
        Check(Eval(new[] { none }, s - TimeSpan.FromSeconds(30)).Primary?.Phase == CalendarPhase.StartingNow, "no reminders: starting now");
        Check(Eval(new[] { none }, s + TimeSpan.FromMinutes(57)).Primary?.Phase == CalendarPhase.InProgress, "no reminders: ending soon");
        var atStart = Timed("zero", s, TimeSpan.FromHours(1), reminders: new[] { 0 });
        Check(Eval(new[] { atStart }, s - TimeSpan.FromMinutes(2)).Primary == null, "'at time of event' reminder shows nothing before");
        var dayBefore = Timed("day", s, TimeSpan.FromHours(1), reminders: new[] { 1440 });
        Check(Eval(new[] { dayBefore }, s - TimeSpan.FromHours(3)).Primary == null && Eval(new[] { dayBefore }, s - TimeSpan.FromHours(2)).Primary != null, "pre-start display capped at 2 hours");
        Check(TimeFormatter.PhaseText(new PhaseItem(dayBefore, CalendarPhase.Upcoming), s - TimeSpan.FromMinutes(90), Ist, Us) == "at 5:30pm", "absolute time an hour or more ahead");

        // Short events stay continuous between "Starting now" and "Ends in".
        var shortEvent = Timed("short5", s, TimeSpan.FromMinutes(6));
        Check(Eval(new[] { shortEvent }, s + TimeSpan.FromMinutes(2)).Primary?.Phase == CalendarPhase.InProgress, "short event continuous");

        // Countdown boundary aligned to the start: at S−9:30 the next change is S−9:00.
        var r = Eval(one, s - TimeSpan.FromSeconds(570));
        Check(r.NextChangeUtc == s - TimeSpan.FromMinutes(9), $"countdown boundary (got {r.NextChangeUtc:O})");
        Check(Eval(one, s - TimeSpan.FromMinutes(20)).NextChangeUtc == s - TimeSpan.FromMinutes(15), "idle recheck within 5 minutes");
        Check(Eval(one, s - TimeSpan.FromMinutes(12)).NextChangeUtc == s - TimeSpan.FromMinutes(10), "wakes at the reminder");

        // Toggle on: whole duration, "just ended", and long events shrink to the Mini.
        Check(P(s + TimeSpan.FromMinutes(2), whole) == CalendarPhase.InProgress, "whole duration: in progress after 2 min");
        Check(P(s + TimeSpan.FromMinutes(60), whole) == CalendarPhase.InProgress, "whole duration: in the middle");
        var shortWhole = new[] { Timed("w", s, TimeSpan.FromMinutes(90)) };
        Check(Eval(shortWhole, s + TimeSpan.FromMinutes(90), whole).Primary?.Phase == CalendarPhase.JustEnded, "whole duration: just ended");
        Check(Eval(shortWhole, s + TimeSpan.FromMinutes(95), whole).Primary == null, "whole duration: gone 5 min after end");
        Check(Eval(shortWhole, s - TimeSpan.FromMinutes(5), whole).Primary == null, "whole duration still uses reminders before the start");
        var longEvent = Timed("long", s, TimeSpan.FromHours(6));
        Check(Eval(new[] { longEvent }, s + TimeSpan.FromMinutes(4), whole).Form == CalendarCardForm.Normal, "long event normal at first");
        var mini = Eval(new[] { longEvent }, s + TimeSpan.FromMinutes(5), whole);
        Check(mini.Form == CalendarCardForm.Mini && mini.Primary?.Phase == CalendarPhase.LongMini, "long event becomes Mini after 5 min");
        Check(Eval(new[] { longEvent }, s + TimeSpan.FromHours(6), whole).Primary == null, "long event gone at end, no just-ended");
        Check(Eval(new[] { longEvent }, s + TimeSpan.FromMinutes(5)).Primary == null, "default: no Mini, long event hidden mid-way");
        var shortSoon = Timed("short", s + TimeSpan.FromMinutes(70), TimeSpan.FromMinutes(30), reminders: new[] { 15 });
        var both = Eval(new[] { longEvent, shortSoon }, s + TimeSpan.FromMinutes(60), whole);
        Check(both.Primary?.Event.InstanceKey == "short" && both.Form == CalendarCardForm.Normal && both.Others.Count == 1, "short event supersedes Mini");

        // Ranking: starting now beats upcoming; just ended hides when something else is active.
        var a = Timed("a", s, TimeSpan.FromMinutes(30), reminders: new[] { 10 });
        var b = Timed("b", s + TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), reminders: new[] { 15 });
        var rank = Eval(new[] { b, a }, s);
        Check(rank.Primary?.Event.InstanceKey == "a" && rank.Others.Single().Event.InstanceKey == "b", "starting now ranks first");
        var ended = Timed("ended", s - TimeSpan.FromMinutes(31), TimeSpan.FromMinutes(30));
        var r2 = Eval(new[] { ended, b }, s, whole);
        Check(r2.Primary?.Event.InstanceKey == "b" && r2.Others.Count == 0, "just ended suppressed by an upcoming event");
        Check(Eval(new[] { ended }, s, whole).Primary?.Phase == CalendarPhase.JustEnded, "just ended alone");

        // Simultaneous starts: meeting link, then accepted, win the tie.
        var plain = Timed("plain", s, TimeSpan.FromMinutes(30), title: "A plain", reminders: new[] { 10 });
        var meet = Timed("meet", s, TimeSpan.FromMinutes(30), meeting: true, title: "Z meet", reminders: new[] { 10 });
        Check(Eval(new[] { plain, meet }, s - TimeSpan.FromMinutes(5)).Primary?.Event.InstanceKey == "meet", "meeting link wins a tie");

        // All-day: only when enabled and nothing timed is eligible.
        var allDay = AllDay("ad", DateOnly.FromDateTime(s.DateTime));
        Check(Eval(new[] { allDay }, s).Primary == null, "all-day hidden by default");
        Check(Eval(new[] { allDay }, s, new PhaseOptions(ShowAllDay: true)).Primary?.Phase == CalendarPhase.AllDay, "all-day shown when enabled");
        Check(Eval(new[] { allDay, a }, s, new PhaseOptions(ShowAllDay: true)).Primary?.Event.InstanceKey == "a"
            && Eval(new[] { allDay, a }, s, new PhaseOptions(ShowAllDay: true)).Others.Count == 0, "all-day yields to timed events");
        Check(Eval(Array.Empty<CalendarEvent>(), s).Form == CalendarCardForm.Hidden, "nothing → hidden");
    }

    static void BirthdayTests()
    {
        var today = new DateOnly(2026, 10, 13);
        var bday = new[] { AllDay("bd", today, birthday: true, title: "Alicia's birthday") };

        var early = Eval(bday, IstTime(7, 30));
        Check(early.Primary == null && !early.StartBirthdayDisplay && early.NextChangeUtc <= IstTime(8, 0), "birthday waits for 08:00");
        Check(Eval(bday, IstTime(7, 57)).NextChangeUtc == IstTime(8, 0), "re-evaluates exactly at 08:00");
        Check(Eval(bday, IstTime(8, 30)).StartBirthdayDisplay, "birthday starts at first activity after 08:00");
        Check(!Eval(bday, IstTime(8, 30), active: false).StartBirthdayDisplay, "birthday waits for an active user");
        Check(!Eval(bday, IstTime(12, 30)).StartBirthdayDisplay, "birthday skipped after noon");

        var shown = new BirthdayState(today, IstTime(8, 30), false);
        var during = Eval(bday, IstTime(8, 34), birthday: shown);
        Check(during.Primary?.Phase == CalendarPhase.Birthday && during.NextChangeUtc == IstTime(8, 35), "birthday shown for 5 minutes");
        Check(Eval(bday, IstTime(8, 36), birthday: shown).Primary == null, "birthday gone after 5 minutes");
        Check(Eval(bday, IstTime(8, 40), birthday: shown with { Hovered = true }).Primary?.Phase == CalendarPhase.Birthday, "hover keeps the birthday");
        Check(!Eval(bday, IstTime(10, 0), birthday: shown).StartBirthdayDisplay, "birthday once per day");
        Check(Eval(bday, IstTime(8, 30), new PhaseOptions(ShowBirthdays: false)).Primary == null, "birthdays can be turned off");

        var meeting = Timed("m", IstTime(8, 40), TimeSpan.FromMinutes(30), reminders: new[] { 15 });
        var busy = Eval(bday.Append(meeting).ToList(), IstTime(8, 30));
        Check(!busy.StartBirthdayDisplay && busy.Primary?.Event.InstanceKey == "m", "birthday waits for a timed event");
        Check(Eval(new[] { AllDay("bd2", today.AddDays(1), birthday: true) }, IstTime(8, 30)).Primary == null, "tomorrow's birthday not shown");
    }

    static void DstTests()
    {
        // New York spring-forward gap (02:30 doesn't exist) and fall-back overlap (01:30 twice).
        var gap = PhaseEngine.LocalToUtc(new DateOnly(2026, 3, 8), new TimeSpan(2, 30, 0), NewYork);
        Check(gap == new DateTimeOffset(2026, 3, 8, 7, 0, 0, TimeSpan.Zero) || gap == new DateTimeOffset(2026, 3, 8, 7, 15, 0, TimeSpan.Zero) || gap == new DateTimeOffset(2026, 3, 8, 7, 30, 0, TimeSpan.Zero), $"DST gap resolves forward (got {gap:O})");
        var overlap = PhaseEngine.LocalToUtc(new DateOnly(2026, 11, 1), new TimeSpan(1, 30, 0), NewYork);
        Check(overlap == new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero), $"DST overlap uses first occurrence (got {overlap:O})");

        // A 9:00 New York meeting stays 9:00 in New York across DST, so it moves in IST.
        var beforeDst = new DateTimeOffset(2026, 10, 30, 9, 0, 0, TimeSpan.FromHours(-4));
        var afterDst = new DateTimeOffset(2026, 11, 6, 9, 0, 0, TimeSpan.FromHours(-5));
        Check(TimeFormatter.FormatTime(beforeDst, Ist, Us) == "6:30pm" && TimeFormatter.FormatTime(afterDst, Ist, Us) == "7:30pm", "recurring NY meeting shifts in IST across DST");

        // Birthday window boundaries use local time in a DST zone.
        var nyMorning = PhaseEngine.LocalToUtc(new DateOnly(2026, 11, 1), PhaseEngine.BirthdayWindowStart, NewYork);
        Check(nyMorning == new DateTimeOffset(2026, 11, 1, 13, 0, 0, TimeSpan.Zero), "08:00 local on a fall-back day");
    }

    // ---------- Formatting ----------

    static void FormatterTests()
    {
        var start = new DateTimeOffset(2026, 10, 13, 17, 30, 0, TimeSpan.FromHours(5.5));
        var e = Timed("f", start, TimeSpan.FromMinutes(90));
        Check(TimeFormatter.FormatRange(e, Ist, Us) == "5:30pm - 7:00pm", "12-hour range in design style");
        Check(TimeFormatter.FormatRange(e, Ist, Gb) == "17:30 - 19:00", "24-hour range");
        var late = Timed("late", new DateTimeOffset(2026, 10, 13, 23, 30, 0, TimeSpan.FromHours(5.5)), TimeSpan.FromMinutes(90));
        Check(TimeFormatter.FormatRange(late, Ist, Us) == "11:30pm - 1:00am +1", "midnight crossing");
        var multi = Timed("multi", new DateTimeOffset(2026, 10, 12, 9, 0, 0, TimeSpan.FromHours(5.5)), TimeSpan.FromHours(56));
        Check(TimeFormatter.FormatRange(multi, Ist, Us) == "Mon 9:00am - Wed 5:00pm", "multi-day range");
        Check(TimeFormatter.FormatTime(new DateTimeOffset(2026, 10, 13, 0, 5, 0, TimeSpan.FromHours(5.5)), Ist, Us) == "12:05am", "midnight hour is 12");

        var item = new PhaseItem(e, CalendarPhase.Upcoming);
        Check(TimeFormatter.PhaseText(item, start - TimeSpan.FromMinutes(5), Ist, Us) == "in 5 min", "in 5 min");
        Check(TimeFormatter.PhaseText(item, start - TimeSpan.FromSeconds(270), Ist, Us) == "in 5 min", "rounds up to whole minutes");
        Check(TimeFormatter.PhaseText(item, start - TimeSpan.FromMinutes(75), Ist, Us) == "at 5:30pm", "absolute time an hour or more ahead");
        Check(TimeFormatter.PhaseText(new PhaseItem(e, CalendarPhase.InProgress), start + TimeSpan.FromMinutes(65), Ist, Us) == "Ends in 25 min", "ends in");
        Check(TimeFormatter.PhaseText(new PhaseItem(e, CalendarPhase.InProgress), start + TimeSpan.FromMinutes(10), Ist, Us) == "Until 7:00pm", "until");

        Check(TimeFormatter.FormatOffset(TimeSpan.FromHours(5.5)) == "GMT+5:30", "IST offset");
        Check(TimeFormatter.FormatOffset(TimeSpan.FromHours(-4)) == "GMT-4", "negative whole offset");
        Check(TimeFormatter.FormatOffset(new TimeSpan(5, 45, 0)) == "GMT+5:45", "Kathmandu offset");
        Check(TimeFormatter.FormatOffset(TimeSpan.Zero) == "GMT", "UTC offset");
        foreach (var (id, expect) in new[] { ("Asia/Kathmandu", "GMT+5:45"), ("Australia/Lord_Howe", "GMT+11"), ("Pacific/Chatham", "GMT+13:45"), ("Europe/London", "GMT+1"), ("UTC", "GMT") })
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(id);
            var ev = Timed("z", new DateTimeOffset(2026, 1, 15, 0, 0, 0, TimeSpan.Zero), TimeSpan.FromHours(1));
            string expected = id == "Europe/London" ? "GMT" : expect;
            Check(TimeFormatter.ZoneText(ev, zone) == expected, $"{id} January offset (got {TimeFormatter.ZoneText(ev, zone)})");
        }
        var nyEvent = new CalendarEvent { InstanceKey = "ny", StartUtc = new DateTimeOffset(2026, 10, 13, 13, 0, 0, TimeSpan.Zero), EndUtc = new DateTimeOffset(2026, 10, 13, 14, 0, 0, TimeSpan.Zero), EventTimeZoneId = "America/New_York" };
        Check(TimeFormatter.ZoneText(nyEvent, Ist) == "GMT+5:30 · event GMT-4", "event zone suffix when it differs");
        var unknown = new CalendarEvent { InstanceKey = "u", StartUtc = nyEvent.StartUtc, EndUtc = nyEvent.EndUtc, EventTimeZoneId = "Not/AZone" };
        Check(TimeFormatter.ZoneText(unknown, Ist) == "GMT+5:30", "unknown event zone is never guessed");

        Check(TimeFormatter.ContrastingText(System.Windows.Media.Color.FromRgb(0x6C, 0xEC, 0xFA)) == System.Windows.Media.Colors.Black, "black on light chip");
        Check(TimeFormatter.ContrastingText(System.Windows.Media.Color.FromRgb(0x3F, 0x51, 0xB5)) == System.Windows.Media.Colors.White, "white on dark chip");

        double Measure(string t) => t.Length * 5.0;
        var names = new List<string> { "Alicia Keys", "Josh Williams" };
        Check(AttendeeFormatter.Format(names, 9, 200, Measure) == "Alicia Keys, Josh Williams, +7", "two names and count");
        Check(AttendeeFormatter.Format(names, 9, 100, Measure) == "Alicia Keys, +8", "one name when two don't fit");
        string tiny = AttendeeFormatter.Format(names, 9, 40, Measure);
        Check(tiny.EndsWith(", +8") && tiny.Contains('…'), $"count never truncated (got {tiny})");
        Check(AttendeeFormatter.Format(new List<string> { "Solo" }, 1, 200, Measure) == "Solo", "single guest");
    }

    // ---------- Links and text ----------

    static void LinkTests()
    {
        bool Ok(string url) => MeetingLinkDetector.TryValidate(url, out _);
        Check(Ok("https://meet.google.com/abc-pqr-xyz"), "Meet accepted");
        Check(Ok("https://us02web.zoom.us/j/123?pwd=x"), "Zoom subdomain accepted");
        Check(Ok("https://teams.microsoft.com/l/meetup-join/x"), "Teams accepted");
        Check(Ok("https://teams.live.com/meet/1"), "Teams consumer accepted");
        Check(Ok("https://company.webex.com/meet/x"), "Webex accepted");
        Check(!Ok("https://evilzoom.us/j/1"), "dot boundary enforced");
        Check(!Ok("https://zoom.us.evil.example/j/1"), "suffix spoof rejected");
        Check(!Ok("https://user:pw@zoom.us/j/2"), "user-info rejected");
        Check(!Ok("javascript:alert(1)") && !Ok("file:///C:/x") && !Ok("ftp://zoom.us/x"), "non-http schemes rejected");
        Check(!Ok("https://example.com/meet"), "other hosts rejected");
        Check(!Ok("https://meet.google.com/" + new string('a', 2100)), "over-long links rejected");
        MeetingLinkDetector.TryValidate("http://meet.google.com/abc", out var upgraded);
        Check(upgraded.Uri.Scheme == "https", "http upgraded to https");
        MeetingLinkDetector.TryValidate("https://nam02.safelinks.protection.outlook.com/?url=https%3A%2F%2Fteams.microsoft.com%2Fl%2Fx&data=1", out var unwrapped);
        Check(unwrapped?.Uri.Host == "teams.microsoft.com", "Safe Links unwrapped to an allowlisted host");
        Check(!Ok("https://nam02.safelinks.protection.outlook.com/?url=https%3A%2F%2Fevil.example%2F"), "Safe Links to other hosts rejected");
        Check(MeetingLinkDetector.Detect(new string?[] { "tel:+1" }, null, "Room 5", "see https://zoom.us/j/9 now") is { Provider: MeetingProvider.Zoom }, "description URL found");
        Check(MeetingLinkDetector.ValidateEventPage("https://www.google.com/calendar/event?eid=x") != null, "Google event page accepted");
        Check(MeetingLinkDetector.ValidateEventPage("https://evil.example/calendar") == null, "other event pages rejected");
        Check(MeetingLinkDetector.ValidateEventPage("http://calendar.google.com/x") == null, "event page must be https");
    }

    static void TextTests()
    {
        Check(EventText.Clean("<p>Hello&nbsp;<b>world</b></p><br>Line 2", 100) == "Hello world\nLine 2", "HTML to text");
        Check(EventText.Clean("Bad\u202Etxt.exe", 100) == "Badtxt.exe", "bidi overrides removed");
        Check(EventText.Clean("a\u0007b", 100) == "a b", "control characters removed");
        Check(EventText.Clean("one\ntwo", 100, singleLine: true) == "one two", "single line");
        Check(EventText.Clean(new string('x', 50), 10)!.Length == 11, "length capped with ellipsis");
        Check(EventText.Clean("   ", 10) == null, "blank is null");
        Check(EventText.Clean("Agenda\n-::~:~::~ join here ~::~:~::-", 200, dropConferenceBoilerplate: true) == "Agenda", "Meet boilerplate dropped");
    }

    // ---------- Mapper ----------

    static void MapperTests()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText("Tests/Fixtures/Calendar/events.json"));
        var ctx = new MapperContext("acc", "primary", "Asia/Kolkata", HideDeclined: true, DetailsHidden: false, DefaultReminders: new[] { 10 });
        var mapped = doc.RootElement.GetProperty("items").EnumerateArray().Select(i => GoogleEventMapper.Map(i, ctx)).Where(e => e != null).ToList();
        CalendarEvent? Find(string title) => mapped.FirstOrDefault(e => e!.Title.StartsWith(title));

        var meet = Find("Weekly Design Meet-Up")!;
        Check(meet.Meeting?.Provider == MeetingProvider.GoogleMeet && meet.Meeting.DisplayText == "meet.google.com/abc-pqr-xyz", "Meet link from conference data");
        Check(meet.AttendeeCount == 2 && meet.AttendeeNames.SequenceEqual(new[] { "Alicia Keys", "josh.williams" }), "self and rooms excluded, email local-part fallback");
        Check(meet.Self == SelfResponse.Accepted, "self response");
        Check(meet.Description == "Agenda first.", $"conference boilerplate dropped (got {meet.Description})");
        Check(meet.EventPage != null, "event page kept");
        Check(meet.StartUtc == new DateTimeOffset(2026, 10, 13, 3, 30, 0, TimeSpan.Zero) && meet.EventTimeZoneId == "Asia/Kolkata", "RFC 3339 instant and zone");

        Check(meet.ReminderMinutes.SequenceEqual(new[] { 10 }), "calendar default reminders used");
        var teams = Find("Vendor sync")!;
        Check(teams.ReminderMinutes.SequenceEqual(new[] { 15, 5 }), "own popup reminders, email ignored, largest first");
        Check(Find("Zoom call")!.ReminderMinutes.Count == 0, "no reminders when the event turns them off");
        Check(teams.Title == "Vendor synctxt.exe", "bidi override stripped from title");
        Check(teams.Meeting?.Provider == MeetingProvider.Teams, "Teams link through Safe Links in HTML");
        Check(teams.Description == "Hello", $"Teams boilerplate dropped (got {teams.Description})");
        Check(Find("Phishy")!.Meeting == null, "spoofed links never joinable");
        Check(Find("Zoom call")!.Meeting?.Uri.Host == "us02web.zoom.us", "Zoom link from location");

        Check(Find("Gone") == null, "cancelled dropped");
        Check(Find("Declined") == null, "declined dropped");
        Check(Find("Home") == null && Find("Out of office") == null, "working location and out-of-office dropped");
        Check(Find("Focus time") != null, "focus time kept");
        var bday = Find("Alicia's birthday")!;
        Check(bday.IsBirthday && bday.IsAllDay && bday.CoversDate(new DateOnly(2026, 10, 13)), "birthday kept as all-day");
        var fest = Find("Fest week")!;
        Check(fest.IsAllDay && fest.CoversDate(new DateOnly(2026, 10, 14)) && !fest.CoversDate(new DateOnly(2026, 10, 15)), "all-day exclusive end");
        var priv = Find("Busy")!;
        Check(priv.DetailsHidden && priv.Description == null, "private event shows Busy");

        var showDeclined = GoogleEventMapper.Map(doc.RootElement.GetProperty("items")[4], ctx with { HideDeclined = false });
        Check(showDeclined?.Self == SelfResponse.Declined, "declined kept when the setting is off");
        var freeBusy = GoogleEventMapper.Map(doc.RootElement.GetProperty("items")[0], ctx with { DetailsHidden = true });
        Check(freeBusy!.Title == "Weekly Design Meet-Up" && freeBusy.Meeting == null && freeBusy.AttendeeCount == 0, "free/busy calendars hide details");
        Check(meet.ToString() == $"CalendarEvent({meet.InstanceKey})" && !meet.ToString().Contains("Design"), "ToString is redacted");
        Check(GoogleEventMapper.InstanceKeyFor("a", "c", "e") == GoogleEventMapper.InstanceKeyFor("a", "c", "e")
            && GoogleEventMapper.InstanceKeyFor("a", "c", "e") != GoogleEventMapper.InstanceKeyFor("a", "c", "f"), "stable instance keys");
    }

    static void ClientTests()
    {
        Check(OAuthClientStore.Validate("123-abc.apps.googleusercontent.com", "GOCSPX-x") == null, "valid client");
        Check(OAuthClientStore.Validate("123-abc", "x") != null, "client ID suffix required");
        Check(OAuthClientStore.Validate("123-abc.apps.googleusercontent.com", "") != null, "secret required");
        Check(OAuthClientStore.TryParseJson("""{"installed":{"client_id":"1-a.apps.googleusercontent.com","client_secret":"S"}}""", out var c, out _) && c!.ClientId.StartsWith("1-a"), "installed JSON imported");
        Check(!OAuthClientStore.TryParseJson("""{"web":{"client_id":"1-a.apps.googleusercontent.com","client_secret":"S"}}""", out _, out var webError) && webError.Contains("Desktop app"), "web client rejected with guidance");
        Check(!OAuthClientStore.TryParseJson("not json", out _, out _), "garbage rejected");
        var store = new MemorySecretStore();
        OAuthClientStore.Save(store, new OAuthClient { ClientId = "1-a.apps.googleusercontent.com", ClientSecret = "S" });
        Check(OAuthClientStore.Load(store)?.ClientSecret == "S", "client round-trips through the secret store");
        Check(new OAuthClient { ClientId = "x", ClientSecret = "SECRET" }.ToString() == "OAuthClient(redacted)", "client ToString redacted");
    }

    // ---------- Presenter / privacy ----------

    static void PresenterTests()
    {
        var s = IstTime(17, 30);
        MeetingLinkDetector.TryValidate("https://meet.google.com/abc-pqr-xyz", out var link);
        var e = new CalendarEvent
        {
            InstanceKey = "p", AccountId = "a", CalendarId = "c", Title = "Weekly Design Meet-Up", StartUtc = s, EndUtc = s + TimeSpan.FromHours(1),
            Location = "Lab 204", Description = "Goal", AttendeeNames = new() { "Alicia Keys" }, AttendeeCount = 3, Meeting = link,
            EventPage = new Uri("https://calendar.google.com/x")
        };
        var calendar = new CalendarSelection { AccountId = "a", CalendarId = "c", Name = "Design Club", ColorHex = "#D084E7" };
        var other = Timed("o", s + TimeSpan.FromMinutes(5), TimeSpan.FromHours(1), title: "Database Systems Lab");
        var result = new PhaseResult(new PhaseItem(e, CalendarPhase.Upcoming), new[] { new PhaseItem(other, CalendarPhase.Upcoming) },
            CalendarCardForm.Normal, s, false, Array.Empty<CalendarEvent>());
        CalendarCardViewModel Build(bool privacy) => CalendarPresenter.Build(new PresenterInput(result, s - TimeSpan.FromMinutes(5), Ist, Us,
            CardLayout.Expanded, privacy, _ => calendar))!;

        var open = Build(false);
        Check(open.PhaseText == "in 5 min +1" && open.ChipText == "Design Club" && open.ShowChip, "phase, overlap count and chip");
        Check(open.HeaderTime == "5:30pm - 6:30pm" && open.ZoneText == "GMT+5:30", "header time and zone");
        Check(open.AlsoText == "Also: 5:35pm Database Systems Lab" && open.ShowJoin && open.ShowMore, "also row and actions");
        Check(open.MeetingText == "meet.google.com/abc-pqr-xyz" && open.Location == "Lab 204", "detail rows");

        var third = Timed("third", s + TimeSpan.FromMinutes(7), TimeSpan.FromHours(1), title: "Third event");
        var multiple = result with { Others = new[] { new PhaseItem(other, CalendarPhase.Upcoming), new PhaseItem(third, CalendarPhase.Upcoming) } };
        var expandedMultiple = CalendarPresenter.Build(new PresenterInput(multiple, s - TimeSpan.FromMinutes(5), Ist, Us,
            CardLayout.Expanded, false, _ => calendar))!;
        Check(expandedMultiple.PhaseText == "in 5 min +2" && expandedMultiple.AlsoText == "Also: 5:35pm Database Systems Lab\nAlso: 5:37pm Third event",
            "expanded overlap text includes every event counted by the normal card");

        var busy = Build(true);
        Check(busy.Title == "Busy" && busy.HeaderCalendar == "Busy" && !busy.ShowChip && !busy.ShowSwatch, "privacy hides title and calendar");
        Check(busy.Location == null && busy.Description == null && busy.MeetingText == null && busy.AttendeeCount == 0 && busy.AlsoText == null, "privacy hides details");
        Check(busy.ShowJoin && !busy.ShowMore && !busy.AllowTooltips, "privacy keeps Join, hides More and tooltips");
        Check(busy.HeaderTime == "5:30pm - 6:30pm" && busy.ZoneText == "GMT+5:30", "privacy keeps time and zone");

        var (title, body) = CalendarPresenter.ReminderText(e, s - TimeSpan.FromMinutes(5), calendar, Ist, Us, privacy: false);
        Check(title == "Starting in 5 min · Pod" && body == "Weekly Design Meet-Up\nDesign Club · 5:30pm - 6:30pm", "reminder text");
        var (_, privateBody) = CalendarPresenter.ReminderText(e, s - TimeSpan.FromMinutes(5), calendar, Ist, Us, privacy: true);
        Check(privateBody == "Busy\nStarts 5:30pm" && !privateBody.Contains("Design"), "private reminder is anonymous");
    }

    // ---------- Storage ----------

    static void StorageTests()
    {
        string dir = Path.Combine(Path.GetTempPath(), "agpod-cal-" + Guid.NewGuid().ToString("N"));
        try
        {
            var cache = new CalendarCache(dir);
            var now = IstTime(9, 0);
            var data = new CalendarCacheData();
            data.EventsByCalendar["a\nc"] = new() { Timed("keep", now + TimeSpan.FromHours(1), TimeSpan.FromHours(1), title: "PLAINTEXT-MARKER"), Timed("old", now - TimeSpan.FromDays(3), TimeSpan.FromHours(1)) };
            data.FiredKeys["toast:keep"] = now + TimeSpan.FromDays(1);
            data.FiredKeys["toast:old"] = now - TimeSpan.FromMinutes(1);
            cache.Save(data, now);
            byte[] raw = File.ReadAllBytes(Path.Combine(dir, "cache.bin"));
            Check(!Encoding.UTF8.GetString(raw).Contains("PLAINTEXT-MARKER") && !Encoding.Unicode.GetString(raw).Contains("PLAINTEXT-MARKER"), "cache is encrypted on disk");
            var loaded = cache.Load();
            Check(loaded.AllEvents.Select(e => e.InstanceKey).SequenceEqual(new[] { "keep" }), "past events purged, upcoming kept");
            Check(loaded.FiredKeys.ContainsKey("toast:keep") && !loaded.FiredKeys.ContainsKey("toast:old"), "expired keys purged");
            Check(loaded.AllEvents.Single().Title == "PLAINTEXT-MARKER", "round-trip keeps fields");
            File.WriteAllBytes(Path.Combine(dir, "cache.bin"), new byte[] { 1, 2, 3 });
            Check(!cache.Load().AllEvents.Any(), "corrupt cache discarded");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        // Real Windows Credential Manager round trip with a throwaway target.
        var store = CredentialManagerStore.Instance;
        string target = "agPod/test/" + Guid.NewGuid().ToString("N");
        try
        {
            store.Write(target, "secret-value");
            Check(store.Read(target) == "secret-value", "Credential Manager round trip");
            Check(store.List("agPod/test/").Contains(target), "Credential Manager enumerate");
        }
        finally
        {
            store.Delete(target);
        }
        Check(store.Read(target) == null, "Credential Manager delete");
    }

    // ---------- Fake Google ----------

    sealed class FakeGoogle : HttpMessageHandler
    {
        public readonly List<(string Url, string Body, string? Auth)> Requests = new();
        public Func<HttpRequestMessage, string, (HttpStatusCode, string)> Route = (_, _) => (HttpStatusCode.NotFound, "{}");

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            string body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancel);
            Requests.Add((request.RequestUri!.ToString(), body, request.Headers.Authorization?.ToString()));
            var (status, json) = Route(request, body);
            return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    static Dictionary<string, string> Form(string body) => body.Split('&', StringSplitOptions.RemoveEmptyEntries)
        .Select(p => p.Split('=', 2)).ToDictionary(p => Uri.UnescapeDataString(p[0].Replace('+', ' ')), p => Uri.UnescapeDataString(p.Length > 1 ? p[1].Replace('+', ' ') : ""));

    static Dictionary<string, string> Query(Uri uri) => Form(uri.Query.TrimStart('?'));

    static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    static readonly OAuthClient TestClient = new() { ClientId = "1-test.apps.googleusercontent.com", ClientSecret = "CLIENT-SECRET" };
    const string BothScopes = GoogleAuthService.CalendarListScope + " " + GoogleAuthService.EventsScope;

    // ---------- Sign-in ----------

    static void AuthTests()
    {
        // Full loopback flow: a decoy request is ignored, the real redirect completes, PKCE verified.
        string? challenge = null;
        var google = new FakeGoogle();
        google.Route = (req, body) =>
        {
            var form = Form(body);
            if (form["grant_type"] == "authorization_code")
            {
                bool pkce = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"]))) == challenge;
                return pkce && form["code"] == "CODE123" && form["client_secret"] == "CLIENT-SECRET"
                    ? (HttpStatusCode.OK, $$"""{"access_token":"AT","expires_in":3600,"refresh_token":"RT","scope":"{{BothScopes}}"}""")
                    : (HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""");
            }
            return form["refresh_token"] == "dead"
                ? (HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""")
                : form["client_id"] == "bad" ? (HttpStatusCode.Unauthorized, """{"error":"invalid_client"}""")
                : (HttpStatusCode.OK, """{"access_token":"AT2","expires_in":3600}""");
        };
        var auth = new GoogleAuthService(new HttpClient(google));

        AuthResult SignIn(Func<Dictionary<string, string>, string> redirectQuery)
        {
            return auth.SignInAsync(TestClient, uri =>
            {
                var q = Query(uri);
                challenge = q["code_challenge"];
                Check(q["code_challenge_method"] == "S256" && q["access_type"] == "offline" && q["scope"] == BothScopes, "authorization request");
                Check(q["redirect_uri"].StartsWith("http://127.0.0.1:"), "loopback redirect");
                _ = Task.Run(async () =>
                {
                    using var browser = new HttpClient();
                    var decoy = await browser.GetAsync(q["redirect_uri"] + "/?state=wrong&code=EVIL");
                    Check(decoy.StatusCode == HttpStatusCode.NotFound, "wrong state ignored");
                    await browser.GetAsync(q["redirect_uri"] + "/favicon.ico");
                    await browser.GetAsync(q["redirect_uri"] + "/?" + redirectQuery(q));
                });
            }, CancellationToken.None).GetAwaiter().GetResult();
        }

        var ok = SignIn(q => "state=" + Uri.EscapeDataString(q["state"]) + "&code=CODE123");
        Check(ok.Success && ok.Tokens!.RefreshToken == "RT" && ok.Tokens.AccessToken == "AT", "sign-in exchanges code with PKCE");
        Check(ok.Tokens!.ToString() == "TokenSet(redacted)", "token ToString redacted");
        Check(SignIn(q => "state=" + Uri.EscapeDataString(q["state"]) + "&error=access_denied").Error == AuthError.AccessDenied, "access denied mapped");
        Check(SignIn(q => "state=" + Uri.EscapeDataString(q["state"]) + "&error=admin_policy_enforced").Error == AuthError.BlockedByAdmin, "admin block mapped");

        Check(!GoogleAuthService.HasRequiredScopes(GoogleAuthService.EventsScope), "missing calendar-list scope detected");
        Check(GoogleAuthService.HasRequiredScopes(GoogleAuthService.CalendarReadonlyScope), "calendar.readonly accepted");

        Check(auth.RefreshAsync(TestClient, "good", CancellationToken.None).Result is { Success: true, Tokens.RefreshToken: "good" }, "refresh keeps the refresh token");
        Check(auth.RefreshAsync(TestClient, "dead", CancellationToken.None).Result.Error == AuthError.ReconnectNeeded, "invalid_grant → reconnect");
        Check(auth.RefreshAsync(new OAuthClient { ClientId = "bad", ClientSecret = "x" }, "good", CancellationToken.None).Result.Error == AuthError.InvalidClient, "invalid_client mapped");

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        Check(auth.SignInAsync(TestClient, _ => { }, cts.Token).GetAwaiter().GetResult().Error == AuthError.Cancelled, "sign-in cancellable");
    }

    // ---------- Sync service ----------

    static string CalendarListJson(string primaryName = "Personal") => $$"""
        {"items":[
          {"id":"me@example.com","summary":"{{primaryName}}","backgroundColor":"#D084E7","primary":true,"accessRole":"owner","timeZone":"Asia/Kolkata"},
          {"id":"classes@group.calendar.google.com","summary":"Classes","summaryOverride":"My Classes","backgroundColor":"#6CECFA","accessRole":"reader"},
          {"id":"boss@example.com","summary":"Boss","backgroundColor":"#3F51B5","accessRole":"freeBusyReader"}
        ]}
        """;

    static void SyncTests()
    {
        var merged = CalendarSyncService.MergeSelections(Array.Empty<CalendarSelection>(), "acc",
            JsonSerializer.Deserialize<JsonElement>(CalendarListJson()).GetProperty("items").EnumerateArray()
                .Select(i => new GoogleCalendarInfo { Id = i.GetProperty("id").GetString()!, Name = i.TryGetProperty("summaryOverride", out var o) ? o.GetString()! : i.GetProperty("summary").GetString()!, IsPrimary = i.TryGetProperty("primary", out _), AccessRole = i.GetProperty("accessRole").GetString()! }).ToList());
        Check(merged.Count(s => s.Enabled) == 1 && merged.Single(s => s.Enabled).IsPrimary, "only the primary calendar is on after connecting");
        Check(merged.Single(s => s.CalendarId.StartsWith("boss")).FreeBusyOnly, "free/busy calendars flagged");
        var again = CalendarSyncService.MergeSelections(merged.Select(s => { if (!s.IsPrimary) s.Enabled = true; return s; }), "acc",
            new List<GoogleCalendarInfo> { new() { Id = "me@example.com", Name = "Renamed in Google", ColorHex = "#000000", IsPrimary = true } });
        Check(again.Single(s => s.IsPrimary).Name == "Renamed in Google", "names follow Google");
        Check(again.Where(s => !s.IsPrimary).All(s => !s.IsAvailable && !s.Enabled), "removed calendars become unavailable");

        var google = new FakeGoogle();
        int eventCalls = 0;
        google.Route = (req, body) =>
        {
            string url = req.RequestUri!.ToString();
            if (url.StartsWith(GoogleAuthService.TokenEndpoint)) return (HttpStatusCode.OK, """{"access_token":"ACCESS","expires_in":3600}""");
            Check(req.Headers.Authorization?.ToString() == "Bearer ACCESS", "bearer token sent to the API");
            Check(req.Method == HttpMethod.Get, "API calls are read-only GETs");
            if (url.Contains("/users/me/calendarList")) return (HttpStatusCode.OK, CalendarListJson());
            if (url.Contains("/calendars/gone%40example.com/events")) return (HttpStatusCode.NotFound, """{"error":{"errors":[{"reason":"notFound"}]}}""");
            if (url.Contains("/events"))
            {
                eventCalls++;
                Check(url.Contains("singleEvents=true") && url.Contains("timeMin=") && url.Contains("timeMax="), "windowed single-event query");
                return (HttpStatusCode.OK, File.ReadAllText("Tests/Fixtures/Calendar/events.json"));
            }
            return (HttpStatusCode.NotFound, "{}");
        };
        var secrets = new MemorySecretStore();
        OAuthClientStore.Save(secrets, TestClient);
        secrets.Write(CalendarSyncService.TokenTarget("acc"), "RT");
        var sync = new CalendarSyncService(secrets, new HttpClient(google), () => IstTime(9, 0));
        var accounts = new List<CalendarAccountConfig> { new() { Id = "acc", Label = "me@example.com" }, new() { Id = "nobody", Label = "x" } };
        var selections = new List<CalendarSelection>
        {
            new() { AccountId = "acc", CalendarId = "me@example.com", Enabled = true, IsPrimary = true },
            new() { AccountId = "acc", CalendarId = "gone@example.com", Enabled = true }
        };
        var result = sync.SyncAsync(accounts, selections, refreshCalendarLists: false, hideDeclined: true, CancellationToken.None).GetAwaiter().GetResult();
        Check(result.Events.TryGetValue(CalendarCacheData.CalendarKey("acc", "me@example.com"), out var events) && events.Count > 5, "events fetched for enabled calendars");
        Check(result.AccountStatus["nobody"] == CalendarAccountStatus.ReconnectNeeded, "account without a token needs reconnecting");
        Check(result.Selections!.Single(s => s.CalendarId == "gone@example.com") is { IsAvailable: false, Enabled: false }, "deleted calendar disabled");
        Check(eventCalls == 1, "one events request per enabled calendar");
        var none = new CalendarSyncService(new MemorySecretStore(), new HttpClient(google), () => IstTime(9, 0))
            .SyncAsync(accounts, selections, false, true, CancellationToken.None).GetAwaiter().GetResult();
        Check(none.Problem == SyncProblem.NotConfigured, "no client → not configured");

        google.Route = (req, _) => req.RequestUri!.ToString().StartsWith(GoogleAuthService.TokenEndpoint)
            ? (HttpStatusCode.OK, """{"access_token":"ACCESS","expires_in":3600}""")
            : (HttpStatusCode.Forbidden, """{"error":{"errors":[{"reason":"rateLimitExceeded"}]}}""");
        var limited = new CalendarSyncService(secrets, new HttpClient(google), () => IstTime(9, 0))
            .SyncAsync(accounts.Take(1).ToList(), selections.Take(1).ToList(), false, true, CancellationToken.None).GetAwaiter().GetResult();
        Check(limited.Problem == SyncProblem.RateLimited, "rate limiting detected");
    }

    static void TodayEventsTests()
    {
        var baseOffset = TimeSpan.FromHours(-4); // EDT
        var startOfDay = new DateTimeOffset(2026, 10, 28, 0, 0, 0, baseOffset);
        var settings = new CalendarSettings
        {
            AutoExpandLeadMinutes = 5,
            ShowBirthdays = true,
            ShowAllDay = true,
            HideDeclined = false
        };

        var cal1 = new CalendarSelection { AccountId = "a1", CalendarId = "c1", Name = "Classes", ColorHex = "#6CECFA", Order = 1, Enabled = true };
        var cal2 = new CalendarSelection { AccountId = "a1", CalendarId = "c2", Name = "Work", ColorHex = "#BC77D1", Order = 2, Enabled = true };
        CalendarSelection? CalOf(CalendarEvent e) => e.CalendarId == "c1" ? cal1 : cal2;

        MeetingLinkDetector.TryValidate("https://meet.google.com/xyz-abcd-efg", out var meet);

        CalendarEvent Ev(string key, DateTimeOffset start, TimeSpan dur, bool isMeet = false, bool isAllDay = false, bool isBday = false, SelfResponse self = SelfResponse.None, string calId = "c1", string title = "Event") =>
            new()
            {
                InstanceKey = key,
                Title = title,
                CalendarId = calId,
                AccountId = "a1",
                StartUtc = start.ToUniversalTime(),
                EndUtc = (start + dur).ToUniversalTime(),
                IsAllDay = isAllDay,
                IsBirthday = isBday,
                StartDate = isAllDay ? DateOnly.FromDateTime(start.DateTime) : null,
                EndDateExclusive = isAllDay ? DateOnly.FromDateTime(start.DateTime).AddDays(1) : null,
                Meeting = isMeet ? meet : null,
                Self = self
            };

        // 1. Header: before anything ended -> "4 events today"
        var e1 = Ev("e1", startOfDay.AddHours(9), TimeSpan.FromHours(1), title: "E1");
        var e2 = Ev("e2", startOfDay.AddHours(11), TimeSpan.FromHours(1), title: "E2");
        var e3 = Ev("e3", startOfDay.AddHours(13), TimeSpan.FromHours(1), title: "E3");
        var e4 = Ev("e4", startOfDay.AddHours(15), TimeSpan.FromHours(1), title: "E4");
        var t0 = startOfDay.AddHours(8); // 8:00 AM
        var m0 = TodayEventsRules.Build(new[] { e1, e2, e3, e4 }, t0, NewYork, settings, CalOf, culture: Us);
        Check(m0.Header == "4 events today", "before anything ended: 4 events today");
        Check(m0.Secondary == "Wed 28", "secondary text is Wed 28");

        // Singular: 1 event today
        var m1 = TodayEventsRules.Build(new[] { e1 }, t0, NewYork, settings, CalOf, culture: Us);
        Check(m1.Header == "1 event today", "singular: 1 event today");

        // 2. One ended, one in progress -> "N more events" (excluding highlighted)
        var tInProgress = startOfDay.AddHours(11).AddMinutes(30); // 11:30 AM (e1 ended at 10:00, e2 in progress 11:00-12:00)
        var mInProg = TodayEventsRules.Build(new[] { e1, e2, e3, e4 }, tInProgress, NewYork, settings, CalOf, culture: Us);
        Check(mInProg.Header == "2 more events", "one ended, one in progress: 2 more events");
        Check(mInProg.HighlightedKey == "e2", "in progress event is highlighted");

        // Singular more: one remaining excluding highlighted
        var mSingularMore = TodayEventsRules.Build(new[] { e1, e2, e3 }, tInProgress, NewYork, settings, CalOf, culture: Us);
        Check(mSingularMore.Header == "1 more event", "singular: 1 more event");

        // 3. After last ended -> "No more events"
        var tAfterLast = startOfDay.AddHours(17);
        var mEnded = TodayEventsRules.Build(new[] { e1, e2, e3, e4 }, tAfterLast, NewYork, settings, CalOf, culture: Us);
        Check(mEnded.Header == "No more events", "after last ended: No more events");
        Check(mEnded.Rows.Count == 0, "no rows when all ended");

        // 4. Empty day -> "No events today"
        var mEmpty = TodayEventsRules.Build(Array.Empty<CalendarEvent>(), t0, NewYork, settings, CalOf, culture: Us);
        Check(mEmpty.Header == "No events today", "empty day: No events today");

        // 5. Inclusion: crossing midnight
        var crossMidnight = Ev("cross", startOfDay.AddHours(-1), TimeSpan.FromHours(3), title: "Cross");
        var mCross = TodayEventsRules.Build(new[] { crossMidnight }, startOfDay.AddMinutes(30), NewYork, settings, CalOf, culture: Us);
        Check(mCross.Rows.Count == 1 && mCross.Rows[0].InstanceKey == "cross", "timed event crossing midnight counts on both days");

        // 6. Inclusion: all-day with ShowAllDay off
        var allDay = Ev("allday", startOfDay, TimeSpan.FromDays(1), isAllDay: true, title: "AllDay");
        settings.ShowAllDay = false;
        var mAllDay = TodayEventsRules.Build(new[] { allDay }, t0, NewYork, settings, CalOf, culture: Us);
        Check(mAllDay.Rows.Count == 1 && mAllDay.Rows[0].TimeText == "All Day", "all-day events included even with ShowAllDay off");
        settings.ShowAllDay = true;

        // 7. Inclusion: declined events hidden with HideDeclined
        var declined = Ev("dec", startOfDay.AddHours(9), TimeSpan.FromHours(1), self: SelfResponse.Declined);
        settings.HideDeclined = true;
        var mDec = TodayEventsRules.Build(new[] { declined }, t0, NewYork, settings, CalOf, culture: Us);
        Check(mDec.Rows.Count == 0, "declined events hidden with HideDeclined");
        settings.HideDeclined = false;

        // 8. Inclusion: birthdays hidden with ShowBirthdays off
        var bday = Ev("bday", startOfDay, TimeSpan.FromDays(1), isAllDay: true, isBday: true, title: "Birthday");
        settings.ShowBirthdays = false;
        var mBday = TodayEventsRules.Build(new[] { bday }, t0, NewYork, settings, CalOf, culture: Us);
        Check(mBday.Rows.Count == 0, "birthdays hidden with ShowBirthdays off");
        settings.ShowBirthdays = true;

        // 9. Order: birthdays -> all-day -> timed by start; at most 4 rows
        var timed1 = Ev("t1", startOfDay.AddHours(9), TimeSpan.FromHours(1), title: "T1");
        var timed2 = Ev("t2", startOfDay.AddHours(14), TimeSpan.FromHours(1), title: "T2");
        var timed3 = Ev("t3", startOfDay.AddHours(16), TimeSpan.FromHours(1), title: "T3");
        var timed4 = Ev("t4", startOfDay.AddHours(18), TimeSpan.FromHours(1), title: "T4");
        var mOrder = TodayEventsRules.Build(new[] { timed2, allDay, timed1, bday, timed3, timed4 }, t0, NewYork, settings, CalOf, culture: Us);
        Check(mOrder.Rows.Count == 4, "at most 4 rows");
        Check(mOrder.Rows[0].InstanceKey == "bday", "order 0: birthday");
        Check(mOrder.Rows[1].InstanceKey == "allday", "order 1: all-day");
        Check(mOrder.Rows[2].InstanceKey == "t1", "order 2: timed by start (9am)");
        Check(mOrder.Rows[3].InstanceKey == "t2", "order 3: timed by start (2pm)");

        // 10. Highlight: in-progress wins, otherwise starting within lead time, none when further
        var tLead = startOfDay.AddHours(8).AddMinutes(56); // 8:56 AM, t1 starts at 9:00 AM (4 min away, lead is 5 min)
        var mLead = TodayEventsRules.Build(new[] { timed1 }, tLead, NewYork, settings, CalOf, culture: Us);
        Check(mLead.HighlightedKey == "t1", "starts within lead time is highlighted");

        var tFar = startOfDay.AddHours(8).AddMinutes(50); // 8:50 AM (10 min away)
        var mFar = TodayEventsRules.Build(new[] { timed1 }, tFar, NewYork, settings, CalOf, culture: Us);
        Check(mFar.HighlightedKey == null, "none highlighted when next event is further away");

        // 11. Joinable: exactly at start - lead, false at end, false without meeting
        var meetEv = Ev("meet", startOfDay.AddHours(9), TimeSpan.FromHours(1), isMeet: true, title: "Meet");
        var tExactLead = startOfDay.AddHours(8).AddMinutes(55); // exactly 5 min before 9:00
        var mExact = TodayEventsRules.Build(new[] { meetEv }, tExactLead, NewYork, settings, CalOf, culture: Us);
        Check(mExact.Joinable && mExact.Rows[0].IsJoinable, "joinable exactly at start - lead");

        var tEnd = startOfDay.AddHours(10); // exact end
        var mEnd = TodayEventsRules.Build(new[] { meetEv }, tEnd, NewYork, settings, CalOf, culture: Us);
        Check(!mEnd.Joinable, "not joinable at end");

        var noMeetEv = Ev("nomeet", startOfDay.AddHours(9), TimeSpan.FromHours(1), isMeet: false);
        var mNoMeet = TodayEventsRules.Build(new[] { noMeetEv }, tExactLead, NewYork, settings, CalOf, culture: Us);
        Check(!mNoMeet.Joinable, "not joinable without meeting link");

        // 12. Privacy
        var mPriv = TodayEventsRules.Build(new[] { meetEv }, tExactLead, NewYork, settings, CalOf, privacy: true, culture: Us);
        Check(mPriv.Rows[0].Title == CalendarPresenter.Busy, "privacy title is Busy");
        Check(mPriv.Rows[0].CalendarName == "Calendar", "privacy calendar name is Calendar");
        Check(!mPriv.Joinable && !mPriv.Rows[0].IsJoinable, "privacy hides Join now");

        // 13. Signature unchanged between identical minutes
        var sig1 = mExact.Signature;
        var sig2 = TodayEventsRules.Build(new[] { meetEv }, tExactLead, NewYork, settings, CalOf, culture: Us).Signature;
        Check(sig1 == sig2, "signature unchanged between identical minutes");
    }

    // ---------- Module integration (reminders, auto-expand, restart, privacy, cancel, hygiene) ----------

    sealed class FakeActivity : IUserActivity { public bool Active = true; public bool IsActive() => Active; }

    static void RunOnDispatcher(Func<Task> test)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var frame = new DispatcherFrame();
        Exception? error = null;
        dispatcher.BeginInvoke(async () =>
        {
            try { await test(); }
            catch (Exception ex) { error = ex; }
            finally { frame.Continue = false; }
        });
        Dispatcher.PushFrame(frame);
        SynchronizationContext.SetSynchronizationContext(previous);
        if (error != null) throw new Exception("Calendar module test failed: " + error.Message, error);
    }

    static async Task WaitUntil(Func<bool> condition, string what)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.Elapsed > TimeSpan.FromSeconds(10)) throw new Exception("Calendar: timed out waiting for " + what);
            await Task.Delay(20);
        }
    }

    static async Task ModuleIntegrationTest()
    {
        string cacheDir = Path.Combine(Path.GetTempPath(), "agpod-cal-module-" + Guid.NewGuid().ToString("N"));
        var now = IstTime(9, 0);
        var start = now + TimeSpan.FromMinutes(15);
        bool cancelled = false;
        var google = new FakeGoogle();
        google.Route = (req, body) =>
        {
            string url = req.RequestUri!.ToString();
            if (url.StartsWith(GoogleAuthService.TokenEndpoint)) return (HttpStatusCode.OK, """{"access_token":"SENTINEL-ACCESS-7","expires_in":3600}""");
            if (url.StartsWith(GoogleAuthService.RevokeEndpoint)) return (HttpStatusCode.OK, "{}");
            if (url.Contains("/users/me/calendarList")) return (HttpStatusCode.OK, CalendarListJson());
            if (url.Contains("/events"))
            {
                string status = cancelled ? "cancelled" : "confirmed";
                return (HttpStatusCode.OK, $$$"""
                    {"items":[{"id":"m1","status":"{{{status}}}","summary":"SENTINEL-TITLE-42","description":"SENTINEL-DESC",
                      "htmlLink":"https://www.google.com/calendar/event?eid=m1",
                      "reminders":{"useDefault":false,"overrides":[{"method":"popup","minutes":10},{"method":"email","minutes":30}]},
                      "start":{"dateTime":"{{{start:O}}}"},"end":{"dateTime":"{{{(start + TimeSpan.FromHours(1)):O}}}"},
                      "conferenceData":{"entryPoints":[{"entryPointType":"video","uri":"https://meet.google.com/abc-pqr-xyz"}]}}]}
                    """);
            }
            return (HttpStatusCode.NotFound, "{}");
        };
        var secrets = new MemorySecretStore();
        OAuthClientStore.Save(secrets, TestClient);
        secrets.Write(CalendarSyncService.TokenTarget("acc"), "SENTINEL-REFRESH-9");
        var reminders = new List<(string Key, string Title, string Body, bool Join)>();
        var removed = new List<string>();
        var opened = new List<Uri>();
        var services = new CalendarServices
        {
            Secrets = secrets,
            Http = new HttpClient(google),
            Now = () => now,
            Zone = () => Ist,
            Culture = () => Us,
            Activity = () => new FakeActivity(),
            CacheDirectory = cacheDir,
            OpenUri = uri => opened.Add(uri),
            ShowReminder = (key, title, body, join, _) => reminders.Add((key, title, body, join)),
            RemoveReminder = key => removed.Add(key),
            ShowDetails = (_, _, _) => { },
            UseSystemEvents = false
        };

        var settings = SettingsService.Instance;
        settings.DeveloperMode = true; // Calendar is "Coming soon" unless Developer mode is on.
        settings.UpdateCalendar(c =>
        {
            c.Enabled = true;
            c.Accounts = new() { new CalendarAccountConfig { Id = "acc", Label = "me@example.com" } };
            c.Calendars = new() { new CalendarSelection { AccountId = "acc", CalendarId = "me@example.com", Enabled = true, IsPrimary = true, Name = "Personal", ColorHex = "#D084E7" } };
            c.GoogleClientConfigured = true;
            c.PrivacyMode = false;
            c.PrivacyHotkey = "";
        });

        var module = new CalendarModule(services);
        try
        {
            module.Start();
            await WaitUntil(() => module.LastSyncUtc != null && !module.IsSyncing, "first sync");
            Check(module.CurrentResult?.Primary == null && module.Presentation.Visibility == AgyPet.Modules.CardVisibility.Hidden, "hidden before the event's reminder");
            Check(reminders.Count == 0, "no reminder yet");

            var notificationBeforeAccess = module.Presentation;
            var phaseBeforeAccess = module.CurrentResult;
            var accessModel = module.BuildAccessModel(false);
            Check(accessModel?.Title == "SENTINEL-TITLE-42" && accessModel.Layout == AgyPet.Modules.Calendar.CardLayout.Normal,
                "manual access shows a future event outside its reminder window");
            Check(module.Presentation == notificationBeforeAccess && ReferenceEquals(module.CurrentResult, phaseBeforeAccess)
                && reminders.Count == 0, "manual access does not activate the notification or fire a reminder");
            settings.UpdateCalendar(c => c.PrivacyMode = true);
            var privateAccess = module.BuildAccessModel(true)!;
            Check(privateAccess.Title == "Busy" && privateAccess.Description == null && privateAccess.MeetingText == null
                && !privateAccess.ShowMore && !privateAccess.AllowTooltips && privateAccess.ShowJoin,
                "manual future event is redacted in privacy mode while preserving explicit Join");
            settings.UpdateCalendar(c => c.PrivacyMode = false);

            // Two minutes before the reminder: refresh first, so a cancellation is caught before toasting.
            int requestsBefore = google.Requests.Count;
            now = start - TimeSpan.FromMinutes(11);
            module.Evaluate();
            await WaitUntil(() => !module.IsSyncing && google.Requests.Count > requestsBefore, "pre-reminder refresh");

            now = start - TimeSpan.FromMinutes(10);
            module.Evaluate();
            var result = module.CurrentResult!;
            Check(result.Primary?.Phase == CalendarPhase.Upcoming && result.Primary.Event.Title == "SENTINEL-TITLE-42", "card appears at the event's reminder");
            Check(reminders.Count == 1 && reminders[0].Title == "Starting in 10 min · Pod" && reminders[0].Join, "toast at the Google reminder with Join");
            Check(reminders[0].Body.StartsWith("SENTINEL-TITLE-42\nPersonal · "), "toast body");
            Check(module.Presentation.Visibility == AgyPet.Modules.CardVisibility.Normal, "normal card before the auto-expand lead");

            now = start - TimeSpan.FromMinutes(5);
            module.Evaluate();
            Check(module.Presentation.Visibility == AgyPet.Modules.CardVisibility.Expanded, "meeting auto-expands at its lead time");
            Check(reminders.Count == 1, "reminder fires once; email reminders don't toast");

            module.SetHovered(true);
            module.SetHovered(false);
            Check(module.Presentation.Visibility == AgyPet.Modules.CardVisibility.Normal, "auto-expand ends after the pointer enters and leaves");

            // Restart: persisted keys prevent a repeat reminder.
            module.Stop();
            module = new CalendarModule(services);
            module.Start();
            Check(module.CurrentResult?.Primary != null, "cached event shown after restart");
            Check(reminders.Count == 1, "no repeat reminder after restart");
            await WaitUntil(() => !module.IsSyncing, "restart sync");

            module.Join(module.CurrentResult!.Primary!.Event.InstanceKey);
            Check(opened.Count == 1 && opened[0].AbsoluteUri == "https://meet.google.com/abc-pqr-xyz", "Join opens the validated meeting link");
            module.More(module.CurrentResult!.Primary!.Event.InstanceKey);
            Check(opened.Count == 2 && opened[1].Host == "www.google.com", "More opens the Google event page");

            settings.UpdateCalendar(c => c.PrivacyMode = true);
            module.More(module.CurrentResult!.Primary!.Event.InstanceKey);
            Check(opened.Count == 2, "More is disabled in privacy mode");
            settings.UpdateCalendar(c => c.PrivacyMode = false);

            // Cancellation: the card disappears and the delivered toast is withdrawn.
            string key = module.CurrentResult!.Primary!.Event.InstanceKey;
            cancelled = true;
            await module.SyncNowAsync();
            Check(module.CurrentResult?.Primary == null && module.Presentation.Visibility == AgyPet.Modules.CardVisibility.Hidden, "cancelled event disappears");
            Check(removed.Contains(key), "cancelled event's toast withdrawn");
            Check(module.BuildAccessModel(true) == null && module.AccessStatus == "No upcoming events",
                "cancelled event does not survive in manual access");

            // Secrets and event text never reach config.json or the cache in plain text.
            string config = File.ReadAllText(PetConfig.GetConfigPath());
            Check(!config.Contains("SENTINEL"), "config.json has no tokens or event text");
            foreach (var file in Directory.GetFiles(cacheDir))
            {
                byte[] raw = File.ReadAllBytes(file);
                Check(!Encoding.UTF8.GetString(raw).Contains("SENTINEL") && !Encoding.Unicode.GetString(raw).Contains("SENTINEL"), "cache has no plain-text secrets or event text");
            }
            Check(google.Requests.All(r => !r.Url.Contains("SENTINEL")), "tokens never sent in URLs");

            await module.DisconnectAccountAsync("acc");
            Check(secrets.Read(CalendarSyncService.TokenTarget("acc")) == null, "disconnect deletes the refresh token");
            Check(google.Requests.Any(r => r.Url.StartsWith(GoogleAuthService.RevokeEndpoint) && r.Body.Contains("SENTINEL-REFRESH-9")), "disconnect revokes access");
            Check(settings.Calendar.Accounts.Count == 0 && settings.Calendar.Calendars.Count == 0, "disconnect removes the account");
        }
        finally
        {
            module.Stop();
            settings.UpdateCalendar(c => { c.Enabled = false; c.Accounts = new(); c.Calendars = new(); c.GoogleClientConfigured = false; });
            settings.DeveloperMode = false;
            if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, true);
        }
    }
}
