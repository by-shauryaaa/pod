# Calendar module implementation plan

Date: 2026-10-10
Status: Planning only; calendar functionality is not implemented by this document.

## Purpose and scope

Add Calendar as a Pod module alongside Antigravity. Users connect their Google Calendar account, and Pod displays event reminders and event-start notices. Calendar is normally temporary rather than a permanently visible card.

This document records the user's decisions from the calendar discussion, identifies unresolved product details, and proposes an implementation sequence. Suggestions from earlier assistant responses are not automatically treated as approved requirements.

The work should use the application's existing framework and Pod presentation system. Do not redesign or change the information and behaviour of the Antigravity module as part of calendar implementation. ICS was discussed to understand calendar data; ICS import/subscriptions are not part of the agreed initial scope.

## Agreed appearance schedule

### Timed events

1. Resolve the event's configured reminders, including calendar defaults when applicable.
2. Show the event at each reminder time. The collapsed timing label reads `In X min`.
3. Show the event at its start time with `Starting now`, regardless of whether it has reminders.
4. Show `Starting now` for two minutes, then hide the event by default.
5. Add a Calendar settings option to show an event throughout its duration. With this enabled, show `Starting now` for the initial two minutes, then `Ongoing` until the event ends.
6. Never keep a card visible beyond the event's end solely to complete its two-minute start interval. This is a proposed boundary rule for short events, to confirm before implementation.

Multiple reminders must be supported. There must not be an additional hard-coded five-minute reminder unless it is actually configured for that event.

Example: `DBS Lab`, 10:50 AM–12:30 PM, with a reminder ten minutes before:

| Time | Default display | Entire-duration option enabled |
| --- | --- | --- |
| 10:40 AM | `In 10 min` / `DBS Lab` | Same reminder appearance |
| 10:50 AM | `Starting now` / `DBS Lab` | `Starting now` / `DBS Lab` |
| 10:52 AM | Event card hidden | `Ongoing` / `DBS Lab` |
| 12:30 PM | Event card hidden | Event card hidden |

With an additional thirty-minute reminder, another appearance occurs at 10:20 AM. The lifetime of a pre-event reminder appearance has not yet been specified.

### All-day events

The requested direction is to show an all-day reminder once for about two minutes when the user turns on their PC that day. Treat all-day events as dates, not midnight meetings.

Proposed implementation: show eligible all-day events during the first Pod session of the local day and persist a shown marker so restarts do not repeat them. Confirm what happens if Pod starts long after login, if several all-day events exist, and for multi-day events.

## Event content and actions

### Collapsed card

- Calendar icon.
- Timing: `In X min`, `Starting now`, or `Ongoing` as appropriate.
- Calendar name with its colour treatment, following the mockup.
- Event summary/title in the main bold line.
- Start–end time belongs in the expanded view, rather than replacing the collapsed timing label.

### Expanded card

Show these fields when available:

- Start–end time.
- Calendar name and colour.
- Summary.
- Description.
- Location.
- Organizer.
- Attendees.
- Conference/joining information.

Reminder settings are used for scheduling, never displayed as a list.

Follow the supplied mockups: compact light card, black Pod shell behind it, calendar icon, colour indicator, detail rows with icons, and a description box when needed. Keep the established Pod expansion behaviour: the content card expands downward while the shell stays anchored. Exact Calendar dimensions, font sizes, colours, line limits, and gaps still need a Figma specification; do not invent measured values from screenshots.

Omit absent content and avoid blank reserved rows. Use the existing Pod typography direction, Geist and Geist Mono, subject to the final Calendar Figma specification.

### Actions

- Clicking the card background opens the event's Google Calendar page.
- If `conferenceData` is populated, the requested UI includes `Ignore` and `Join` buttons.
- `Join` opens the conference joining destination.
- If attachments or `htmlLink` exist, show `More...` at the bottom. It opens the event's Google Calendar page, not an attachment picker.
- Buttons must handle their own clicks without also invoking the background action.

Implementation must validate that populated conference data has a usable join target. Confirm the layout for conference metadata without a usable joining link. Also confirm the fallback when attachments exist but the event has no usable `htmlLink`; do not create a non-working action.

`Ignore` has not been explicitly defined by the user. Proposed meaning: dismiss only the current Pod appearance, without declining the Google invitation or suppressing later reminders/start notices. Confirm before implementing its effect.

## Design variants and sample copy

### Upcoming — collapsed

```text
In 10 min   Classes
DBS Lab
```

### Starting — collapsed

```text
Starting now   Design Club
Weekly Design Meet-Up
```

### Ongoing — collapsed

```text
Ongoing   Classes
DBS Lab
```

### Expanded physical event

```text
10:50 AM–12:30 PM
Classes
DBS Lab
Lab 204 · Engineering Block
Organizer: Alicia Keys
Josh Williams, Maya Chen, +7
Bring your laptop. Complete the database exercise.
More...
```

### Expanded meeting

```text
9:00 AM–10:00 AM
Design Club
Final Poster Launch
Organizer: Alicia Keys
Josh Williams, Maya Chen, +7
meet.google.com/abc-pqr-xyz
Review the final poster before publishing.
More...
Ignore    Join
```

### All-day — proposed wording

```text
Today   Personal
Mom's birthday
```

Also prepare empty-description/location variants, a long title, many attendees, an attachment-bearing event, and multiple simultaneous events. These are content/layout cases, not extra scheduling triggers.

The mockup includes a timezone row such as `GMT+5:30`; whether this always appears, and whether times are shown in the event or user's timezone, needs confirmation. Organizer presentation, attendee truncation, and automatic meeting expansion also need final design decisions.

## Data model and Google integration

Use Google Calendar account connection for the initial module. Proposed implementation uses desktop OAuth and read-only calendar access; event editing, RSVP changes, and calendar creation are outside the requested scope.

Keep source data separate from Pod display state:

- Account/calendar: account identity, calendar ID/name/colour, timezone, default reminders.
- Event occurrence: calendar/event identity, recurrence identity, summary, description, location, start/end or all-day dates, organizer, attendees, conference data, attachments, `htmlLink`, status, update metadata, and resolved reminder offsets.
- Pod appearance: occurrence identity, trigger kind, scheduled time, visibility interval, dismissal/shown state.

Google events use `start.dateTime`/`end.dateTime` for timed events and `start.date`/`end.date` for all-day events. The end is exclusive. Recurring events must be expanded into occurrences and respect moved/cancelled exceptions. Calendar defaults apply when `reminders.useDefault` is true; otherwise use event overrides, including an empty reminder list.

Google supports reminder methods `popup` and `email`. Whether Pod mirrors both methods or only popup reminders is unresolved. If multiple methods share the same offset, the proposed UI behaviour is one Pod appearance for that occurrence and time.

Do not derive identity from titles. A recurring series has many occurrences, and different calendars can contain copies of the same meeting. Resolve occurrence identity and cross-calendar deduplication deliberately.

## Integration with the current app

Read-only inspection found the following existing extension points:

- `Modules/ModuleRegistry.cs`: `IModule` and the current Antigravity module registration.
- `Config/SettingsService.cs`: settings bindings and change notifications.
- `Config/PetConfig.cs`: persisted configuration with unknown-key preservation and temporary-file replacement.

Proposed work:

1. Register Calendar as a separate module with enable/disable and its own settings page.
2. Add connect/disconnect account controls and connection status. Decide calendar-selection behaviour before implementing it.
3. Add `Show events for their entire duration`, default off. This is the explicitly requested Calendar setting.
4. Store credentials separately from ordinary settings using an appropriate Windows-protected credential store.
5. Implement event fetching/normalization separately from scheduling and rendering.
6. Add a clock-driven scheduler for reminder/start/end deadlines; do not depend on Google delivering reminder notifications to Pod.
7. Integrate Calendar cards with the existing Pod host. Define arbitration between modules before implementing interruption behaviour.
8. Disabling Calendar should stop its work and clear its cards without disabling Antigravity.

No package, service, polling interval, additional UI settings, or OAuth deployment arrangement is selected by this plan.

## Scheduling and reliability requirements

- Recompute pending appearances when events move, reminders change, or events are cancelled.
- Persist enough appearance history to avoid duplicates after restart.
- Use timezone-aware timestamps for deadlines and date-based handling for all-day events.
- Schedule against the current occurrence, including recurrence exceptions and daylight-saving transitions.
- Separate dismissal of one appearance from hiding a whole event, if the latter is later offered.
- Handle sleep/wake and clock changes without showing stale `Starting now` labels.
- Keep network work off the UI thread and preserve existing module behaviour.
- Convert descriptions containing HTML to safe display content rather than rendering arbitrary HTML.

## Decisions still needed

Before implementation, settle:

1. Pre-event reminder display duration, live countdown behaviour, and hover effects on expiry.
2. Whether email reminders also produce Pod appearances.
3. The exact effect of `Ignore` and whether a whole-event hide action exists.
4. Whether meetings automatically expand or expand only on hover.
5. Presentation/priority for simultaneous calendar events and conflicts with Antigravity. Giving Antigravity approvals priority is an earlier assistant proposal, not a confirmed user decision.
6. Catch-up policy when the PC was asleep or Pod was not running at a scheduled trigger.
7. All-day/multi-day reminder rules and treatment of Google special event types.
8. Whether declined invitations should be excluded; cancelled events should not produce future scheduled notices.
9. Account/calendar selection, timezone presentation, missing-link fallback, and final Figma measurements.

Ending-soon notifications, completion cards, ICS import, event editing, and extra hard-coded reminders are not agreed features.

## Implementation sequence

1. Finalize unresolved behaviour and the Calendar Figma specification.
2. Add module/settings registration and protected Google account connection.
3. Fetch calendars/events and normalize occurrences, defaults, and optional fields.
4. Implement scheduling and persistent appearance history independently of the UI.
5. Build collapsed/expanded Calendar presentation and event/join actions.
6. Integrate module arbitration, enable/disable, and lifecycle cleanup.
7. Validate locally with fixtures, then with a connected test calendar. Package only when separately requested.

## Acceptance checks

- The DBS Lab example appears at 10:40 and 10:50; the default start card clears at 10:52.
- With entire-duration display enabled, it changes to `Ongoing` at 10:52 and clears at 12:30.
- An event without reminders still produces a start notice.
- Several configured reminders produce the correct separate appearances.
- Calendar-default reminders work; explicitly empty overrides do not create pre-event reminders.
- Updated/cancelled/moved recurring occurrences do not leave old scheduled notices.
- Optional description/location/people fields do not leave empty gaps.
- Join opens the correct destination; More and background clicks open the correct event without duplicate navigation.
- Restart, sleep/wake, all-day dates, timezone changes, and simultaneous events follow the finalized policies.
- Calendar disable/disconnect clears its display and does not change Antigravity state.

## Reference sources

- [Google Calendar event resource](https://developers.google.com/workspace/calendar/api/v3/reference/events)
- [Google reminder behaviour](https://developers.google.com/workspace/calendar/api/concepts/reminders)
- [Calendars and events](https://developers.google.com/workspace/calendar/api/concepts/events-calendars)
- [CalendarList metadata/default reminders](https://developers.google.com/workspace/calendar/api/v3/reference/calendarList)
- [iCalendar specification, RFC 5545](https://www.rfc-editor.org/rfc/rfc5545.html)

These describe source data. Pod's appearance durations, labels, and interactions are product decisions recorded above.
