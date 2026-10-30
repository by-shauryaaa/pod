# Calendar UI design implementation plan

13 October 2026, Asia/Calcutta. UI-only planning, based on repo commit `0c2a295` and the live [Calendar Figma page](https://www.figma.com/design/GTSaKhVhfxYjiBsqa5yL9Q/pod?node-id=80-611). Exact measurements and asset manifest: [calendar-design-spec.md](calendar-design-spec.md).

No application code, Figma edits, new frames, data-layer architecture, sync algorithm, parsing rules, security implementation, performance plan or automated test plan are delivered here. The last section records observable requirements for the engineer responsible for those areas.

## Authority and approval notation

**REQUIRED** = supplied in the current request. **EXISTING** = observed repo behaviour/token. **MEASURED** = literal Figma value in the companion spec. **PROPOSED [Dxx — APPROVAL REQUIRED]** = recommended design choice needing the user's approval before implementation. Every new design decision belongs to an explicit D group below; this document does not imply approval. Recommendations are concrete so they can be reviewed together.

Current requirements replace contradictory decisions in [calendar-module-implementation-plan.md](calendar-module-implementation-plan.md). In particular: read-only ICS first, Google/Microsoft later; default 15-minute visibility window; show in-progress events; default 5-minute meeting auto-expand; Antigravity priority; Join opens browser; More has a local fallback. Do not inherit the old document's Google-first/provider-reminder behaviour.

## 1. Reuse map and UI implementation sequence

| Existing file / entry point | Reuse | Extend or create in the later UI implementation |
|---|---|---|
| [Controls/PodVisualSpec.cs](../Controls/PodVisualSpec.cs) | Shell inset, black shell, neutral fill, compact/expanded radii, standard width | Calendar presentation tokens and content height; do not encode Calendar as `PetState.Ready` |
| [Controls/PillContentView.xaml](../Controls/PillContentView.xaml), [PillContentView.xaml.cs](../Controls/PillContentView.xaml.cs) | Icon/text column geometry, font roles, trimming idiom, display snapshot pattern | Separate Calendar content view with header, identity, optional rows, description, action row and overlap list; preserve Antigravity-specific content/actions |
| [MainWindow.xaml](../MainWindow.xaml), [MainWindow.xaml.cs](../MainWindow.xaml.cs) | Topmost placement, shell/card separation, fixed top anchor, drag affordance, rounded-shape hit testing, two-layer morph, existing delays | Host Calendar presentation; fit content below shell; UI arbitration, focus-hold state and module-specific background actions |
| [App.xaml](../App.xaml) | Geist resources; primary and secondary pill geometry | Calendar secondary fill, tracking, accessible focus/hover/disabled states; do not globally change Antigravity styles |
| [Modules/ModuleRegistry.cs](../Modules/ModuleRegistry.cs) | `IModule`: id, name, description, enable state and `HasSettings`; registry order | Calendar entry second after Antigravity. This registry currently lists modules only; it does not host or arbitrate their cards |
| [Views/SettingsWindow.xaml](../Views/SettingsWindow.xaml), [SettingsWindow.xaml.cs](../Views/SettingsWindow.xaml.cs) | Settings shell, Modules card with switch/gear, Back to Modules, shared card/toggle/button styles, navigation and theme resources | Calendar page and inline Add/Edit Calendar page using the same navigation pattern; both switches reflect the same Calendar enable state |
| [Config/SettingsService.cs](../Config/SettingsService.cs), [PetConfig.cs](../Config/PetConfig.cs) | Observable settings UI pattern | Bind new UI controls to later-provided settings. Persistence design belongs to technical plan |
| [Utils/ThemeHelper.cs](../Utils/ThemeHelper.cs), `ApplySettingsTheme` in SettingsWindow.xaml.cs | System/Light/Dark selection and actual Settings palette | Explicit Calendar theme policy D16; existing menu theme does not recolour card literals |
| [Utils/TrayIconManager.cs](../Utils/TrayIconManager.cs) | Tray/context entry to Settings | Explicit keyboard-accessible Calendar entry D06; tray availability is configurable |
| [Notifications/ToastNotificationService.cs](../Notifications/ToastNotificationService.cs) | Native Windows toast presentation pattern | Calendar-specific copy/actions/privacy. Current toasts are gated by Antigravity enable and activate Antigravity; those assumptions cannot serve Calendar |
| [docs/pod-updated-dimensions-and-typography.md](pod-updated-dimensions-and-typography.md) | Latest Antigravity geometry/typography reference | Compare modules; exact Calendar source remains the companion spec |

**PROPOSED [D01–D18 — APPROVAL REQUIRED] UI sequence:** approve the design decisions; define Calendar tokens and shared display components; compose compact/expanded/overlap/privacy states; add host interaction and accessibility behaviour; compose Settings/Add/Edit states; add toast presentation; perform the manual design QA in Section 9. This is a UI work sequence, not a technical dependency or test plan. New component names here describe roles, not mandatory classes or file paths.

## 2. State-by-state UI specification

### 2.1 Pod geometry

**PROPOSED [D01 — APPROVAL REQUIRED]:** normalize Calendar to the current pod width. Shell 246 × 46, black, radius 10; card 240 × 40 compact, radius 8, at (3,3). Expanded card stays 240 wide with corners 8/8/16/16. Shell height always remains 46. Compact padding 5/8/5/8, expanded 5/8/8/8; header icon 22, gap 6. Compact text starts at (36,5), width 196; first line is 13 high, title starts at y=19 in card (5 + 14), height 16. These deliberately deviate from Figma's 200-wide card and Now's 39-high/4-gap layout.

At the default position the shell stays top-centred on the selected monitor; card grows downward without moving its top or horizontal centre. The existing host places content 8 below the monitor work-area top and card 3 below shell top. Retain existing drag and position settings. The expanded visible footprint is width 246 and height `max(46, 3 + cardHeight)`; transparent window margins are not part of card dimensions. The foreground card remains the complete visible surface below the shell, with no new shadow or outer border.

The current `UiScale` setting defaults to 0.6 but the inspected host does not apply it to its card dimensions. Do not multiply this design by 0.6 merely because that legacy value exists. OS DPI determines physical size. D01 uses DIPs, not physical pixel coordinates.

### 2.2 Calendar identity

**REQUIRED:** each source has a name and colour; user choice overrides its calendar colour; choose black or white label text for contrast.

**PROPOSED [D02 — APPROVAL REQUIRED]:** keep Figma's compact filled chip and expanded swatch+plain-label forms, but use the same source colour in both. Initial picker colour #6CECFA; sample Design Club #D084E7 is preferred to its darker expanded purple. These are selectable presets, not phase colours. Compute contrast against both black and white and choose the higher ratio; verify at least 4.5:1 for 10 px text. Expanded plain label remains black on the neutral card. Swatch 8 × 8, radius 2, 1 px outline; use black or white outline whichever is more visible against the swatch. Colour never conveys source identity alone.

Compact chip height 13, radius 4, padding 2 horizontal, maximum width 88. Phase has first claim on the 196 px text row, then 4 gap, then chip, then an overlap badge when present. The chip yields width first. With overlap reserve 40 for badge and 4 gap; chip gets the remainder, capped at 88. If fewer than 20 px remain for it, omit the compact chip and preserve its full identity in expansion and accessible name. Do not trim the phase. Expanded label has available width 184 after 8 swatch + 4 gap; trim its label at one line.

### 2.3 Phase copy and time formatting

**REQUIRED:** card is eligible only within look-ahead (default 15 min) or during an event; absent eligible events, other modules/idle own the pod.

**PROPOSED [D03 — APPROVAL REQUIRED] phase policy:**

| Phase / boundary | Compact first line | Icon | Expanded header |
|---|---|---|---|
| Upcoming, positive time until start within window | Formatted countdown/absolute start below | `event_upcoming` | Time range, then calendar identity |
| Starting now, start ≤ current time < min(start + 2 min, end) | `Starting now` | `today` | Time range, then calendar identity |
| In progress, after the starting interval and before end | `In progress` | `today` | Time range, then calendar identity |
| At/after end | No persistent Calendar card | Transition-only ended treatment D12 | No new reminder or Join action |

Short events can finish while still Starting now. No seconds counter. For a future event less than two hours away, round remaining minutes upward: `in 1 min`, `in 5 min`, `in 1 h`, `in 1 h 20 min`; omit zero minute component. Just before start remains `in 1 min`, never `in 0 min`. From two hours onward use `today 9:00 am`, `tomorrow 9:00 am`, or `14 Oct 9:00 am` for later dates. These longer formats are relevant when the user expands the configurable look-ahead beyond 15 minutes. Today/tomorrow are judged in the display timezone, not the calendar's original date.

**REQUIRED:** use the system 12/24-hour setting. **PROPOSED [D03 — APPROVAL REQUIRED]:** system 12-hour examples `5:30 pm - 7:00 pm`; system 24-hour `17:30 - 19:00`. Preserve system locale's meridiem labels and date ordering. If system format cannot be obtained, literal Figma fallback `5:30pm - 7:00pm` (lowercase, no space before am/pm). Relative words/units here are English baseline copy. Absolute upcoming fallback is `tomorrow 9:00am`.

Display start/end in the user's current system timezone. Row text shows the actual offset applicable to displayed start, e.g. `GMT+5:30`, `GMT+0:00`, `GMT-4:00`; if offsets differ across an event show `GMT-4:00 → GMT-5:00`. Accessible time label includes the full timezone name when supplied. Never silently assume GMT+5:30 for all events.

For crossing midnight, show a date on both endpoints: `13 Oct 11:30 pm - 14 Oct 1:00 am`. Expanded time block may wrap to two 13 px lines in its 196 px width, increasing header from 26 to 39. Do not ellipsize an endpoint. Include year only across years or when needed for clarity. Relative countdown still uses actual time until start. Full accessible date/time always includes year and zone.

### 2.4 Content and truncation

**PROPOSED [D04 — APPROVAL REQUIRED]:** title fallback `Untitled event`. Compact title one 16 px line within width 196 with ending ellipsis. Expanded title max two 16 px lines within width 224, ending ellipsis on the second. The short measured titles stay one line. Plain title tooltip after 500 ms gives full title when trimmed; never expose it in privacy mode. Full title is always in the accessible name outside privacy mode.

Expanded header: 224 wide at (8,5); icon at (0,2) in a normal 26-high header; stack at (28,0), width 196. Title follows with gap 4. Then present rows in this order: location, attendees, meeting link, timezone, description, overlap list, actions. This order merges the two measured expanded variants and allows both a location and a meeting link. Do not interpret the meeting example's missing location/description as a ban on them.

**REQUIRED:** hide a location, attendee, meeting link or description row when it has no displayable data, including its adjacent gap. No `Not provided`, empty box, reserved blank row or placeholder attendee. **PROPOSED [D04 — APPROVAL REQUIRED]:** always show timezone for timed events when the display zone is known; omit it for all-day events. All row icons 12 × 12, x=0/y=0.5 within a normal 13-high row; text x=16, available width 208. Rows one line, ending ellipsis, no wrapping; tooltips reveal complete location/label outside privacy. The link display omits scheme, retains meaningful host/path, ellipsizes at the end, and never invents a link.

Attendee summary initially shows up to two display names followed by `, +N` for remaining attendees: `Alicia Keys, Josh Williams, +7`. If it does not fit, shorten to first name plus `, +N`; preserve the count as a right-aligned suffix, then ellipsize the name portion. In local full details, list every attendee as one wrapping name per row; do not assume email addresses should be exposed as display names when a name exists.

Description: width 224, radius 8, black-at-20% fill, 4 padding; content width 216, Geist Medium 10/−2%. Preview max five measured 13 px lines; ending ellipsis. Content is visually plain text. When shortened and no source-event URL exists, offer More to reveal full description/attendees. Never make the entire description area a browser link.

**Content height formula [D04]:** normal expanded baseline is 59 = top 5 + header 26 + gap 4 + title 16 + bottom 8. Add 13 for a second time line, 16 for a second title line. Each visible metadata row contributes 17 (gap 4 + height 13). Description contributes `4 + 8 + 13L`, where L is preview lines 1–5. Actions contribute 25 (gap 4 + height 21). Overlap list contributes its defined height plus 4. If font fallback/accessibility metrics are larger, measure actual content rather than clipping to these nominal values.

Examples at proposed width 240: no metadata/actions 59; timezone-only 76; three rows + two-line description 148; three rows + actions 135; location + attendees + link + timezone + two-line description + actions 190. The familiar 148/135 example heights survive only with those exact line counts. Removing a row removes 17; removing two-line description removes 38; removing actions removes 25. Do not force every hover card to 148 or every meeting to 135.
 
**PROPOSED [D04 — APPROVAL REQUIRED]:** expanded card maximum height is `min(420, available work-area height below card top minus 8)` DIPs. At the cap, preserve header/title and action footer, scroll only the body. Local full-details mode uses the same cap, complete title/description and attendee list; no arbitrary text-length cutoff in that view. Scroll gutter 8 within the 224-wide body reduces text width as needed. At very small work areas, open full details through the Settings-sized accessible detail surface D06 rather than placing buttons offscreen.

### 2.5 Special event status

**PROPOSED [D11 — APPROVAL REQUIRED]:** cancelled events do not appear, remind or join. Tentative events remain eligible and show title prefix `Tentative · ` (same title role), plus accessible `Tentative event`; no additional fixed-height badge. Do not display RSVP/edit controls. Unknown availability is not automatically called Tentative. Status removal must not leave a dead Join control in a hovered card.

All-day events are hidden by default as required. If enabled, show only events whose local all-day date span includes today, after eligible timed events. Compact phase `All day`; expanded time label `All day · 13 Oct` or `All day · 13–15 Oct` using the user-visible inclusive date span supplied by the technical layer. No countdown, timezone, lead toast or automatic expansion. Optional metadata remains available on hover; if a safe meeting link exists, a manual Join action can be offered. Multi-day events remain one item.

## 3. Interaction, focus and accessibility

### 3.1 Hover and reminder expansion

**EXISTING / REQUIRED:** pointer entry waits 180 ms before expand; exit waits 300 ms before collapse. Re-enter cancels collapse. Crossing from shell into the visible lower card counts as remaining inside. Dragging does not trigger collapse. Antigravity approval retains its existing forced expansion.

**REQUIRED:** default meeting lead time 5 min, configurable; automatic expansion only for meeting-link events; physical events expand on hover. The reminder queues behind an active Antigravity approval/error.

**PROPOSED [D08 — APPROVAL REQUIRED]:** automatically open the currently selected eligible meeting once at its lead threshold, hold for 10 seconds without stealing focus, then collapse unless pointer/focus is inside. Pointer presence and keyboard focus use the same hold rules as manual expansion. No repeated auto-open every countdown minute. If the event first becomes known within the lead window, offer its one reminder then while it is upcoming; if discovered already in progress, show the phase but do not replay a late lead reminder. Disabled auto-expand leaves the toast available. Lead 0 means at-start reminder. The settings UI requires lead time ≤ look-ahead.

Escape collapses and dismisses the current auto-expand hold; it does not hide the event for the remainder of its duration. Leaving after keyboard focus exits starts the 300 ms close delay. Auto-expand only reveals the compact-preview details, never the full description fallback. It does not open browsers or synthesize Join clicks.

### 3.2 Join, More and card background

**REQUIRED Join:** visible when the event has an actionable http/https meeting link; click opens that link in the default browser. No embedded browser and no event mutation. Provider name is informative; never let a logo imply a different navigation policy.

**PROPOSED [D05 — APPROVAL REQUIRED]:** button copy `Join`; tooltip `Join meeting in your browser`; accessible label `Join {event title} in browser` (privacy: `Join meeting in browser`). Repeated click gives normal pressed feedback; do not relabel as `Joined` because browser launch is not evidence of attendance. When launch reports failure, keep the card expanded and show a 13 px inline status `Couldn't open the meeting link. Try again.`; it adds one row/gap, not a modal. Unsafe/unavailable link supplied as non-actionable hides the clickable link and Join; if that source advertised a meeting, show non-clickable `Meeting link unavailable` in a metadata row. Validation mechanics belong to the technical engineer.

**REQUIRED More:** open the source's own event URL when available; otherwise reveal the full description and attendee list locally. **PROPOSED [D05 — APPROVAL REQUIRED]:** visible copy `More…` using one ellipsis. Browser variant tooltip/accessibility `Open event in browser`; local variant `Show full event details`. For non-actionable source URL, use local fallback; do not open an arbitrary attachment. Local fallback stays at the same width, shows full content with scrolling as needed, and changes label to `Less`; activation of Less restores preview. Show More whenever there is an actionable source URL or content omitted by preview. If neither exists, hide it; Join alone fills width 224. More alone also fills width 224. With both, each is 110 × 21, gap 4.

**PROPOSED [D05 — APPROVAL REQUIRED]:** Calendar background click expands preview and never opens Antigravity or a URL. Blank background remains draggable using the existing >4 px movement threshold; the non-drag release performs expansion. Buttons, links, scroll regions and overlap items consume their own interaction, without initiating drag. Expanded background click does not collapse; hover exit/Escape do. Clicking a meeting link row performs the same action as Join, with the same accessibility label. A calendar chip is an identity label, not a filter control.

### 3.3 Keyboard and screen reader

**PROPOSED [D06 — APPROVAL REQUIRED]:** ordinary hover/reminders keep the pod non-activating, matching the repo. Add `Focus Calendar` to the pod/tray context menu and `Open Calendar details` to Calendar Settings, creating an explicit focus route even when the tray is hidden. It opens/focuses the eligible Calendar detail view only when Calendar owns the card; when Antigravity blocks it, open a separate read-only details surface with the same content and actions, never cover its approval buttons. Details surface outer window 740 × 560, minimum 640 × 480, existing Settings typography/palette, main padding 24/20; title `Calendar details`, no editing controls. If there is no eligible event, it displays the D12 no-events content. This is a proposed textual design, not a new Figma frame.

When explicitly focused, Enter/Space on the compact Calendar group expands immediately (no hover delay). Tab/Shift+Tab traverse visible interactive controls in reading order: overlap entries, More, Join; the clickable link text is not an additional duplicate tab stop. Arrow Up/Down moves within overlap list; Enter selects an event. Escape first returns from local full details/list to preview, then collapses/releases explicit pod focus; Escape closes the separate details surface. Focus inside holds expansion and freezes event selection; return focus to the initiating menu/Settings control where it still exists. Do not consume the user's typing while the pod is unfocused.

Name the root group `Calendar: {phase}, {title}, {calendar}, {time range}`. Read location/attendee/timezone/description as labelled content, not an undifferentiated string. Decorative icons have no separate announcement. Overlap control: `Show {N} other events`. Source switch: `Enable {calendar name}`; module gear: `Calendar module settings`; colour button: `Calendar colour, {colour name or hex}`. Privacy root becomes `Calendar: {phase}, Busy`; no hidden text remains in tooltips/accessibility names.

Only announce a new event/phase or reminder once through a polite status; never announce every minute tick. Antigravity alert retains precedence. Native toast announcement remains OS-owned. Keyboard focus ring: 2 px #0067C0 around the focused control, inset 2 with radius matching the control; on a black primary button use 2 px white inset ring plus blue outer outline. D16 defines dark values. Current styles set null focus visuals, so they require extension. Preserve the measured 21-high pill appearance, but keyboard access and explicit focus are mandatory acceptance criteria; touch-specific enlargement remains an open question D18.

### 3.4 Privacy

**REQUIRED:** setting and hotkey replace titles/details with `Busy`.

**PROPOSED [D07 — APPROVAL REQUIRED]:** default off; suggested hotkey Ctrl+Alt+B, user changeable. Setting and hotkey change the same visible state. Compact retains non-sensitive phase/countdown, uses anonymous chip `Calendar` with neutral #CCCCCC fill/black text, and title `Busy`. Expanded replaces precise time range with phase text, second header line `Calendar`, title `Busy`; hides location, attendees, timezone, description, URL, source name/colour, tentative prefix, overlap titles and More. Meeting Join remains available without identifying label/tooltip. Privacy expanded card is 240 × 59 without actions, 240 × 84 with Join alone. Normal 26-high anonymous header retained.

Overlap count can remain; private overlap items show `Busy` and their phase, never precise times/calendar colours. Privacy change applies immediately to all visible views, tooltips, accessible names and pending/new toast content; do not cross-fade sensitive old text. If an already delivered OS toast cannot be redacted, the UI must not claim it was changed. Feedback via setting state and `Privacy mode on` / `Privacy mode off` polite status, without creating another interrupting card. Hotkey conflict copy `This shortcut is already in use. Choose another shortcut.`; previous working shortcut remains until a replacement is accepted.

## 4. Animation specification

**EXISTING:** morph 300 ms; cubic ease-out `1 − (1 − t)^3`; interpolate card height/width, shell width, radii and colour. Shell top/height remain fixed. Active content fades linearly from 1 to 0 over first 120 ms; incoming begins at 75 ms and reaches full opacity at 300 ms. Current host disables layer hit testing during morph.

**PROPOSED [D09 — APPROVAL REQUIRED]:** reuse this 300 ms treatment for Calendar compact/expanded transitions, content-height changes, and switches between modules/events. Keep Calendar width constant during its own expansion; idle-to-Calendar width grows around the fixed centre. Phase-only changes cross-fade just the phase/icon on the same timing, without moving title or chip; countdown ticks replace text directly and never morph the card each minute. Suppress interaction with disappearing controls; preserve focus on an equivalent surviving control after the transition, or the Calendar root if none survives.

No bouncing, pulsing Join, blinking status, countdown animation or sliding the pod's top edge. Overlap selection uses the same content fade/height treatment. Primary button hover/press colours change immediately using existing Allow style #2A2A2A/#444444; secondary hover #B0B0B0, pressed #A3A3A3; disabled opacity 0.45, matching existing pill convention (must remain recognisable as disabled). More's base fill is black at 20%, not the existing white Deny fill.

Reduced motion follows the OS preference: geometry/content changes settle immediately, no fade/slide, same 180/300 ms pointer intent delays and 10-second reminder hold. Privacy activation is immediate even when reduced motion is off. Antigravity preemption takes effect immediately for interaction, with only the permitted visual transition afterward; an old Join must never remain clickable over a new approval.

## 5. Arbitration and overlapping-event UI

### 5.1 Yielding to Antigravity

**REQUIRED:** Antigravity is first and always has priority; Calendar is second, registered the same way. Never interrupt an active approval or error. Calendar reminders queue behind it.

**PROPOSED [D10 — APPROVAL REQUIRED]:** interpret always-priority as every non-idle Antigravity state owning the host: approval, quota, error, working, and success presentation. Ready/idle releases it to eligible Calendar content, including Ready's previous-task summary. Preserve Antigravity's internal order (repo: approval > quota > error > working > done > ready), its buttons, notices and approval queue badge. Calendar does not insert a badge into or change the size of an Antigravity card. A blocked Calendar is discoverable through its Settings/details entry; no cross-module carousel.

When lead reminder becomes due behind Antigravity, show no Calendar card or focus action. Queue both auto-expansion and its toast under D14. When Antigravity releases, choose from still-eligible events, render current phase, and present one queued reminder at a time. Additional still-eligible queued reminders may follow after the preceding 10-second reminder hold finishes, provided Antigravity remains idle and the user is not interacting; there is no simultaneous burst or forced switch of the selected event. Never replay `Starting now` if already in progress or show a past countdown. Drop ended/cancelled/disabled-source reminders. A release after the event ends does not display a backlog of missed meetings. Long-running Antigravity can prevent Calendar appearing at all; this is the strict-priority consequence requiring approval.

If Antigravity becomes active while Calendar is focused/hovered, preempt the host; keep explicit full-details surface separate if open. Restore eligible Calendar afterward, respecting manually dismissed auto-expand. Do not reuse approval queue state/labels for Calendar.

### 5.2 Overlap selection and list

**PROPOSED [D13 — APPROVAL REQUIRED]:** one primary event, additional eligible events shown as `+1 more`, `+2 more`. Eligibility is the look-ahead/in-progress set, not every event elsewhere that day. Prefer in-progress events ordered by earliest start; then upcoming by earliest start; then enabled all-day events. Tie-break display by source list order, then title. Stable selected event while pointer or focus is inside; expired selected event gets transition-only ended feedback, then next eligible selection. User selection from list holds until the event ends or the interaction closes, after which normal ordering resumes.

Compact badge: height 13, width 40, radius 4, black-at-20% fill, Geist Medium 10/−2%, black text, gap 4 after chip. If count text cannot fit, compact copy `+N` while accessible name retains `N other events`. Expanded badge is a focusable text affordance after title, not a replacement for phase or source identity. Preview hover includes the other-event list below metadata/description and above actions.

List width 224; each item 224 × 40 with 4 gap, padding 4 on all sides, radius 4; first line 13 px phase/time + calendar swatch/label, second title 16 px, 3 px line gap. Primary selected item uses black-at-10% fill; others transparent, hover black-at-10%. Items are selectable and have full accessible names. Show first three other events, remaining in the same scroll region; 1/2/3-item list height 40/84/128, plus preceding 4. Selecting another item updates details and Join target; no browser opens from row selection. A list is not an approval queue. With no metadata, one extra event plus badge line and list yields card height 120 = base 59 + badge line/gap 17 + list/gap 44.

If an upcoming non-primary meeting reaches lead time while an in-progress event is primary, keep primary stable; its toast can target the upcoming event, and list shows that event. Do not secretly rebind the primary Join to the toast's event. Auto-expand may reveal the list once but does not change user selection. This qualification to primary-only auto-expand is part of D13.

## 6. Missing states: proposed textual designs

Everything in this section is **PROPOSED — APPROVAL REQUIRED** under the indicated D group, and has no corresponding measured Calendar frame. All sizes are DIPs under D01. Shared tokens: neutral #EDEDED surface, black text, 22/12 icons, 4 section gap, 8 side padding, 5 top/8 bottom, 8/8/16/16 expanded radii; use content-height formula rather than independent hardcoded heights.

| State / approval group | Concrete visual definition and nominal size |
|---|---|
| No eligible events — D12 | Host displays other module/idle, never an empty Calendar card. In explicit Calendar details only: a 240 × 76 neutral preview, header `Calendar` with calendar icon, title `No upcoming events`, one 13 px helper row `Nothing in the next 15 min` (use configured window). Settings empty source state is separate |
| All-day enabled — D11 | 240 × 40 compact with `All day`, chip and title. Expanded 240 × 59 with date header/identity/title when no optional rows; formula adds content. Hover only, no timezone/reminder |
| Two eligible overlapping events — D13 | 240 × 40 compact with `+1 more`; expanded example 240 × 120 with no metadata, 13 px badge line and one 40 px other-event item. Grow for metadata/more entries up to cap |
| In progress — D03 | 240 × 40 compact, `today` glyph, `In progress`, chip/title. Expanded same content formula, not a coloured warning or progress bar |
| Just ended — D12 | No extra visibility interval: 240 × 40 compact `Just ended`/title is a transition-only outgoing state for at most the existing 300 ms morph. Expanded/focused view may show `Event ended` before release, but Join is removed immediately. Separate explicit details surface can retain historical text with `Event ended` and no Join; no toast |
| Long title/location — D04 | Compact unchanged 240 × 40; expanded adds 16 for title's second line. Baseline no-row two-line-title card 240 × 75; add 17 for one ellipsized location row = 92. Full values through tooltip/local details, privacy-safe |
| No optional rows — D04 | Expanded 240 × 59 if timezone is unavailable; 240 × 76 if timezone is known. No empty frames; source-event More alone adds 25 |
| Private Busy — D07 | Compact 240 × 40; anonymous expanded 240 × 59 or 84 with one full-width Join. All identifying fields removed as specified |
| Sync-error indicator — D17 | On an otherwise eligible Calendar card only: reserve 12 × 12 for warning icon at right of header; reduce header text width by 16. No card-height change. Tooltip `Calendar couldn't sync. Showing saved events.` Full-details/settings status row 13 plus gap; never use Antigravity red background or take host priority |
| Join: Meet/Zoom/Teams/Webex — D15 | All use same 110 × 21 Join paired with More, or 224 × 21 alone; no logo or button-colour change. Metadata copy `Google Meet · meet.google.com/…`, `Zoom · zoom.us/…`, `Microsoft Teams · teams.microsoft.com/…`, `Webex · {host}/…`; 208 px text, ending ellipsis. Accessible `Join {provider} meeting in browser`. Generic provider `Meeting · {host}/…`. Host samples illustrate presentation only, not URL recognition rules |
| Join unavailable — D05 | Hide Join; one non-clickable `Meeting link unavailable` metadata row (13 px + 4 gap); More can remain. This differs from absent meeting data, which produces no row |
| More full-details fallback — D05 | Width 240, actual height to 420 cap, full text/attendees in body scroll, Less footer. No new source/editor controls |

**PROPOSED [D15 — APPROVAL REQUIRED] assets:** keep measured `meeting_room` for all provider rows and the phase-driven calendar variants. Do not add vendor logos in the initial module. Proposed additional vector icons are a warning triangle 12 × 12 and chevron 12 × 12 for overlap/colour controls, with semantic foreground. If a chain-link glyph is preferred, obtain a 12 × 12 filled asset in a separate revision; it has no measured source. Export measured SVG assets listed in the companion spec, plus optional 1×/2× PNG references. There are no new fonts.

## 7. Calendar Settings and Add Calendar flow

All new page composition, controls, defaults and validation copy here are **PROPOSED [D18 — APPROVAL REQUIRED]**, except initial ICS-first sources, read-only access, the user-requested fields, default 15-minute window, default 5-minute lead and all-day default off. Page design uses the existing Settings window, not the compact card typography.

### 7.1 Placement and page structure

Modules list adds Calendar immediately below Antigravity. Existing setting-card style: radius 6, 1 px SettingsCardBorder, SettingsCardBackground, padding 16/12, bottom gap 8. Name `Calendar` (13 semibold), helper `Read-only event reminders and meeting links` (11 secondary). Switch 40 × 20, then 12 gap, gear 32 × 30 labelled `Calendar module settings`. Gear is available even while disabled. Both list and detail switches reflect the same state.

Default module off before setup. Adding first valid source offers `Enable Calendar` checked in the review step; committing that explicit selection enables it. No-source enabled module is allowed and shows setup help in Settings, not an error pod card. Disabled module has no card, toast or reminder; retains saved source/preferences for re-enable.

Calendar page in 740 × 560 outer window (minimum 640 × 480), sidebar 200, content scroll padding 24/20. Content width follows available client width: nominal 492 before scrollbar/native chrome adjustments, minimum nominal 392 at 640 outer width. Never horizontally scroll. Header: Back to Modules button with 12 bottom gap; `Calendar Module` 20 bold; helper `Read-only calendars. Pod never creates or edits events.` 11 secondary. Content groups below, each separated by 16; setting cards have existing 8 bottom margin.

1. Enable module card.
2. Sources section with Add calendar and Sync now actions.
3. Visible calendars list.
4. Visibility and reminders settings.
5. Privacy settings and shortcut.
6. Refresh settings and explanatory status.

Immediate settings changes follow existing window pattern; no new global Save button. Add/Edit source is transactional with Add/Save and Cancel. Under narrower width, put helpers below labels and action controls on their own line rather than squeezing text into the existing two-column card.

### 7.2 Source list

Use cards, not a wide table that overflows this Settings window. Each source entry minimum height 80, available width (nominal 492), existing 16/12 padding. First line height 30: 16 × 16 source-colour swatch, 8 gap, name label one line in remaining width, switch 40 × 20, 8 gap, Edit gear 32 × 30. Second line: status in 11 px secondary + last-sync copy; wrap when needed. Status text carries meaning independently of colour.

Source status vocabulary: `Not synced yet`, `Syncing…`, `Up to date`, `Sync failed`, `Stale data`, `Disabled`. Last-sync vocabulary: `Last synced just now`, `Last synced 5 min ago`, `Last synced today at 9:00 am`, `Last synced 12 Oct at 9:00 am`; `Never synced` before success. Disabled source may retain last-success text. Failed rows append Retry action and error helper below, growing height to content. Names trim to one line with full-name tooltip. Never display full ICS link tokens in the list/status or accessible row summary.

Add calendar action uses existing SettingsActionBtnStyle; Sync now disabled with copy `Syncing…` while a visible refresh is underway; per-source Retry uses same style. Sync now is available when at least one enabled source exists, independently of whether a card is eligible. Empty sources card nominal width 492 × 104: `No calendars added` (13 semibold), `Add a read-only ICS link to see upcoming events.` (11), Add calendar button (30 high); padding/gaps may increase height when helper wraps.

Visible calendars section lists source-provided calendars, each 40-high row: 16 swatch, name, checked visibility control. For ICS sources yielding one calendar, show one row with that source name. Source enabled and calendar visible are distinct: source switch disables the source as a whole; visible-calendar control chooses which enabled calendars can produce cards/reminders. When source is disabled, visibility selection remains but is disabled. No calendars available yet: `Calendars will appear after the first sync.` Future signed-in sources may expose several rows with the same presentation; no OAuth UI is designed here.

### 7.3 Controls, values and exact copy

| Setting | Control / default | Helper and validation |
|---|---|---|
| Show events starting within | Numeric/combo 112 × 30; 15 min. Presets 5, 10, 15, 30, 60, 120; custom 1–1440 min | `In-progress events remain visible until they end.` Error: `Enter a time from 1 to 1440 minutes.` |
| Show all-day events | Existing 40 × 20 switch, off | `Show today's all-day events after timed events.` |
| Reminder lead time | Numeric/combo 112 × 30; 5 min. Presets 0, 1, 5, 10, 15; custom up to look-ahead | `Meeting reminders appear this long before the start.` Error: `Lead time must not exceed the look-ahead window.` |
| Auto-expand meeting reminders | Switch, on | `Expand only events with a meeting link. Antigravity stays first.` |
| Toast reminders | Switch, on | `Show a Windows notification at the reminder lead time.` Also subject to global notification/DND preference; do not bypass it |
| Privacy mode | Switch, off | `Replace event titles and details with Busy.` |
| Privacy shortcut | Shortcut capture field 160 × 30 + Change button; Ctrl+Alt+B suggested | `Toggle privacy without opening Settings.` Include Clear action; cleared state `Not set`; collision copy in D07 |
| Sync interval | Combo 112 × 30; proposed 5 min; options 1, 5, 15, 30, 60 min | `Refresh enabled calendar sources at this interval.` This is a UI preference, not a polling/retry algorithm |
| Sync now | Existing action style, minimum 88 × 30 | Status adjacent/below; disabled if no enabled sources |
| Open Calendar details | Existing action style, 30 high | Explicit keyboard route described in D06 |

Changing look-ahead below lead does not silently clamp the other setting: leave previous saved values effective, show validation and a `Set lead time to {window} min` corrective action. Numeric values commit when valid on Enter/focus exit; invalid edits retain visible error and prior effective value. Switches apply immediately. Source disabled does not implicitly delete it. Later removal, if offered, is separate text action `Remove calendar…` inside Edit page, with source-specific confirmation `Remove {name} from Pod?` and buttons Remove/Cancel; it never removes remote calendar content.

### 7.4 Add/Edit Calendar

Inline subpage in the existing Settings window, same sidebar/width/scrolling; header `Add calendar` or `Edit calendar`, Back to Calendar button. Form inside an existing setting card with full available width. Labels 13 semibold; fields height 32, full content width (nominal 460), radius 4, 1 px SettingsButtonBorder, SettingsCardBackground/TextPrimary. Field gaps 12; helper/error text 11, wrap, margin top 4; errors associate with field and are announced once.

Fields in order:

1. `Calendar name`, placeholder `e.g. Classes`; required, proposed 1–64 displayed characters, inline error `Enter a calendar name.` or `Use 64 characters or fewer.`
2. `Read-only ICS link`, placeholder `https://…`; helper `Paste a subscription link, not an event invitation or calendar webpage.` Link is obscured after save in list/review, explicit Show link control within Edit. Initial UI accepts http/https subscription links; `webcal` handling is an open choice rather than silently implemented.
3. `Colour`, 16 swatch + named preset picker + custom hex input; preview of compact chip and expanded swatch. Proposed presets #6CECFA, #D084E7, #98C7F3, #2DC66B, #F38040; custom colour automatic black/white contrast. `Use calendar colour` option when source supplies one; otherwise chosen colour remains. Error `Enter a colour such as #6CECFA.`
4. `Enabled` switch, on for a new source. First-source review includes Enable Calendar as above.

Actions right-aligned: Cancel then `Check link` (minimum 88 × 30, gap 8). While checking: `Checking…`, prevent duplicate submission but keep Cancel available. UI does not promise a duration. On success, replace action with `Add calendar` / `Save changes`, show review panel: name, chip preview, `Ready to add`, count of available calendars if supplied, no event titles. Review panel existing style, min height 72, grows with content. Preserve entered values on failure; returning Back/Cancel discards uncommitted changes. After Add/Save, return to Calendar page, focus the source entry and announce `Calendar added` / `Calendar updated`. This flow never opens sign-in for ICS.

Future source options appear only when implemented: `Google Calendar` and `Microsoft Calendar`. Initial Add page uses ICS; explanatory secondary text `Google and Microsoft sign-in will be added later.` Do not show interactive buttons leading to an unfinished sign-in flow.

### 7.5 Error presentation

**PROPOSED [D17/D18 — APPROVAL REQUIRED]:** errors remain in Settings or as a subtle indicator on eligible Calendar content; never replace Antigravity with a Calendar failure card.

| Situation | Exact user-visible treatment |
|---|---|
| Empty link | Field error `Enter an ICS calendar link.` |
| Invalid/unsupported link | Field error `Enter a valid http or https ICS calendar link.` |
| Page rather than calendar feed | `This link doesn't provide a readable ICS calendar. Use a calendar subscription link.` |
| Source requests access | `This link requires access Pod can't use. Try a read-only subscription link.` |
| Checking/refresh failure | `Couldn't sync this calendar. Check the link and try again.` + Retry; retain form and last-sync timestamp |
| Refresh failed, saved events available | Source `Sync failed`; helper `Showing saved events. Last synced {time}.`; subtle header warning only if eligible event exists |
| Stale data | Source `Stale data`; helper `Calendar data may be out of date. Last synced {time}.`; Sync now action; same eligible-card warning |
| No saved data on failure | `No events available until this calendar syncs.`; no empty/error Calendar pod card |
| Module disabled | `Calendar is disabled. Your sources and preferences are saved.`; setup/edit remains available |

Source failure/stale status is supplied to UI by the technical plan; this design does not invent a cache-age threshold. New settings error colour light #B3261E, dark #FFB4AB; warning light #6B4F00/dark #FFD166. Inline error container uses existing card radius 6, 1 px status-colour stroke, 8 padding, no fixed text height; no raw server exceptions.

### 7.6 Toast at lead time

**REQUIRED:** Windows toast at lead time with Join action for meeting links.

**PROPOSED [D14 — APPROVAL REQUIRED]:** title `Calendar reminder · Pod`; body `{event title}` then `{calendar name} · {formatted start time}`; action `Join` when link is actionable, otherwise no Join. Non-meeting events receive the informational toast but never auto-expand. Toast body activation opens explicit read-only Calendar details, not a browser or Antigravity. Privacy toast title unchanged, body `Busy` / `Starts in 5 min` (current phase if queued); no name, link or precise time. Toast is once per event reminder; OS native typography, size, duration and DPI determine appearance—there is no custom 240 px toast to measure.

Respect global toast-enabled/Do Not Disturb settings and the Calendar toast switch. Queue behind active non-idle Antigravity presentation under D10; on release, queued copy reflects current phase (`In progress` as needed). Space catch-up reminders according to the sequential hold policy in Section 5, never send a simultaneous batch or ended-event notifications. When auto-expand is disabled, retain the same 10-second spacing between catch-up toasts without expanding the card. Old toast Join activation after end should open ended details with `This event has ended.` and no Join, rather than launching an outdated meeting. Toast identities must target the notified occurrence, never whichever event is currently primary. Native toast delivery can be suppressed by Windows; do not claim a toast was seen.

## 8. Theme and assets

**PROPOSED [D16 — APPROVAL REQUIRED]:** retain Figma's neutral light Calendar surface #EDEDED, black text and #1C1B1F icons in both application Light and Dark modes, matching current pod card treatment. Settings, menus and the separate full-details surface follow existing theme resources. This makes the initial Calendar reference measurable; a dark card would be an additional design needing approval, not a fabricated Figma variant.

If a later dark-card variant is approved: suggested surface #2B2B2B, text/icon #FFFFFF, description/More white at 12%, swatch label white, primary #FFFFFF/#000000, secondary hover white 18%/press 24%. Geometry and source-colour contrast policy remain identical. These values are a separate D16 alternative and must not be shipped alongside the recommended neutral-card default without approval.

Settings reuses actual runtime palette from `ApplySettingsTheme`:

| Token | Light | Dark |
|---|---|---|
| Window / sidebar | #F3F3F3 / #EBEBEB | #202020 / #282828 |
| Sidebar hover / selected | #E2E2E2 / #D8D8D8 | #353535 / #3D3D3D |
| Card / border | #FFFFFF / #E5E5E5 | #2B2B2B / #383838 |
| Primary / secondary text | #1F1F1F / #666666 | #FFFFFF / #A6A6A6 |
| Accent / hover | #0067C0 / #187BD0 | #4CC2FF / #60CDFF |
| Button / border / hover | #FBFBFB / #CCCCCC / #F0F0F0 | #333333 / #484848 / #3E3E3E |

Focus ring on dark Settings uses #4CC2FF; ring on the light Calendar card uses #0067C0 even in Dark app mode. Match the actual runtime palette, not XAML fallback sidebar shades. Measured icon export names, source IDs, dimensions, formats and fonts are in Part A Section 8. Additional warning/chevron glyphs D15 require a separate export source; no provider logos or new font files are required.

## 9. Manual design QA checklist

This is visual/interaction acceptance, not an automated test plan.

- [ ] Keep two comparisons: literal 200-wide Figma reconstruction for source fidelity and approved 240-wide product layout. Do not call approved deviations pixel errors.
- [ ] Check the four measured frames against Part A: shell vs visible union, 3 inset, radius 10/8/16, 5/8 padding, 22 and 12 icons, header x=36, 4 row gaps, 13/16 text metrics, exact source colours and 20% overlays. Check no unintended strokes/shadows.
- [ ] Match Geist weight, glyph baseline and −2% tracking; XAML's existing font selection alone does not guarantee tracking match. Check the system fallback font for clipped descenders or height growth.
- [ ] Check normalization: no 1 px jump at Upcoming→Now and no 2 px horizontal title shift; shell top remains fixed through all expansions/module changes.
- [ ] Verify the content-height examples and row removal; long title/location, no rows, no description, both location and link, five-line description and full-details scroll all retain footer access.
- [ ] Verify text contrast ≥4.5:1, meaningful icons/focus/control boundaries ≥3:1 where applicable. Choose black/white chip labels from actual source colours, and check bright/dark/custom colours. Test user opacity settings visually against bright/dark desktops; approved contrast at full opacity does not guarantee contrast at 50% whole-window opacity.
- [ ] Inspect Light, Dark and System mode using the approved card policy and actual Settings palette; check focus, hover, pressed, disabled, sync failed/stale and anonymous privacy chip.
- [ ] Inspect at Windows 100%, 125%, 150%, 175%, 200%: 240 DIP becomes 240/300/360/420/480 physical px; shell width 246 becomes 246/307.5/369/430.5/492. Inspect rounding, glyph sharpness, 1 px outlines, no double DPI scaling and no cut-off curved corners.
- [ ] Inspect monitor moves between mixed DPI displays, negative screen coordinates, different work areas and taskbar positions; shell/card centre remains on chosen monitor, buttons are visible, top anchor does not jump, hover region covers overflow and drag does not launch Join.
- [ ] Inspect 12/24-hour formats, midnight/year crossings, differing timezone offsets, All day dates and relative countdown boundaries. Do not clip dates to preserve a nominal header height.
- [ ] Verify keyboard entry with tray visible and hidden, Tab order, focus ring, overlap arrows, Enter/Space, Escape, scroll access and screen-reader labels. Ordinary hover/auto-expand never takes typing focus.
- [ ] Verify approval/error preemption visually: no Calendar buttons over Antigravity, no changed approval badge, queued Calendar resumes with current phase, no obsolete event/Join target after selection changes.
- [ ] Verify privacy replaces all sensitive text immediately, including tooltip/accessibility/overlap/details/toast preview, with no old-text fade. Check hotkey collision and visible setting state.
- [ ] Inspect normal and reduced motion; countdown ticks remain steady; changing content does not continually pulse or re-open the card.
- [ ] Check sources/Add/Edit at minimum and default Settings sizes, long calendar names, wrapped errors, colour contrast preview, keyboard focus return and status text with last-success timestamp.
- [ ] Verify Meet, Zoom, Teams, Webex and generic Join variants use identical dimensions, labels and browser action policy; absent link and unavailable link are visually distinct.

## 10. Open design questions and approval register

Every row requires approval; recommended defaults are not implicit user decisions. Sections tagged with these IDs contain their complete specifications.

| ID — APPROVAL REQUIRED | Open decision | Recommended default |
|---|---|---|
| D01 | Literal 200-wide Calendar or current 240-wide pod? Normalize Now geometry and DIP mapping? | 240 card/246 shell, 40/46 compact heights, gap 6/1, fixed top; no legacy 0.6 multiplier |
| D02 | Different purple across phases? Chip contrast/sizing policy? | One source colour; filled compact chip, expanded swatch; black/white label by contrast; sizing limits in Section 2 |
| D03 | Starting-now interval, future copy thresholds, zone/date formatting and icons? | First two minutes; upcoming relative under two hours; system formats/local zone; phase-driven glyph |
| D04 | Title/row/description limits and maximum/full-details sizing? | 1/2 title lines; 1 metadata line; five description preview lines; 420 cap, scroll body |
| D05 | More ellipsis/local Less behaviour, card click, single actions and launch failures? | More…; source browser or local details; background expands; 110 paired/224 single buttons; inline failures |
| D06 | Keyboard route with current non-activating pod? | Explicit Focus Calendar + Settings entry; separate accessible details surface when blocked, no hover focus |
| D07 | Privacy scope and shortcut? | Mask names/colour/precise time/details; keep phase/anonymous Join; Ctrl+Alt+B changeable, default privacy off |
| D08 | How long auto-expand stays and missed lead discovery behaviour? | One 10-second hold; hover/focus retains; upcoming catch-up only; no late replay for already running event |
| D09 | Calendar animation/button states/reduced motion? | Existing 300 ms cubic morph/staged fade; steady ticks; immediate reduced motion and privacy masking |
| D10 | Does “always priority” include Working/Done/Quota? Can Calendar alter Antigravity card? | Every non-idle Antigravity state blocks; no badge added; ready releases; drop obsolete reminders |
| D11 | Tentative/cancelled/all-day behaviour? | Tentative prefix, cancelled excluded; all-day enabled only for today, lower priority, no lead reminder |
| D12 | Empty/just-ended treatment? | No empty host card; explicit-view empty state; ended transition only, no extra dwell or Join |
| D13 | Overlap choice, stable selection and non-primary lead reminder? | Current first then next; +N badge/list; freeze on hover/focus; reminder may reveal list without switching target |
| D14 | Non-meeting toasts, toast queue and stale activation? | Informational physical-event toast; queue under strict priority; expired action opens ended details |
| D15 | Link glyph, provider logos and additional icons? | Measured meeting_room glyph; provider text only; warning/chevron vectors from separately approved assets |
| D16 | Calendar card dark mode? | Neutral Figma light card in both modes, themed Settings/details; dark-card palette is a separate alternative |
| D17 | Failure/stale indicator and error/status palette? | Subtle header warning only on eligible card; details in Settings; stale classification supplied by technical plan |
| D18 | New Settings flow/defaults/control ranges? Touch sizing, webcal input? | Inline Add/Check/Review; first source explicitly enables module; 5-min refresh preference; preserve 21-high mouse/keyboard pills; accept http/https initially; defer touch enlargement/webcal until separately approved |

Approving the recommended column also approves the linked detailed behaviour/dimensions in its sections. Alternative dark-card tokens are excluded from that recommendation. Technical questions such as stale thresholds, endpoint recognition, occurrence deduplication and source-URL validity remain with the second engineer; resolve their user-visible consequences against this specification.

## Constraints for the technical plan

This section specifies UI contracts and design constraints only. It does not prescribe data structures, parsers, credential storage, network policy, scheduling implementation, retry strategy, performance targets or automated tests.

1. **Read-only sources and actions (REQUIRED):** ICS links first, each with display name/enabled state/colour, Google/Microsoft later. No create/edit/RSVP UI or action. Join and source-event URLs are separate inputs. Only actionable http/https meeting targets produce a browser Join.
2. **Presentation input:** UI needs occurrence identity, title, timed/all-day display span, start/end, calendar identity/effective colour, tentative/cancelled status, optional location/attendees/description, meeting provider label/link, source event URL, display timezone/offset and source status/last-success time. Missing data must be representable independently; there is no placeholder row requirement. Identity/normalization method belongs to the technical plan.
3. **Eligibility (REQUIRED, D03/D11 details pending):** look-ahead defaults to 15 min; in-progress visibility lasts until end; expired cards disappear. All-day off by default, cancelled excluded under recommendation. Starting-now interval and explicit all-day dates constrain displayed phase input but do not mandate a timer implementation.
4. **Priority and reminders (REQUIRED, D08/D10/D13/D14 pending):** Antigravity always first; approval/error never interrupted. Recommended strict non-idle blocking can suppress Calendar indefinitely. Queue age/current phase/expiry must be reflected to UI; duplicate/missed reminder semantics must support one permitted reminder per occurrence and no ended replay. Auto-expand and toast targets must not be confused with primary selection.
5. **Observable settings (D18 pending):** source enable/visibility, look-ahead, lead, auto-expand, toast, privacy/shortcut, refresh preference and Sync now have distinct UI states. Disabled Calendar produces no Calendar presentation while Settings remains editable. Numeric validation retains prior effective value. Design asks for lead ≤ look-ahead, not a specific storage format.
6. **Privacy (REQUIRED, D07 scope pending):** masking must cover compact/expanded/overlap/separate details, tooltips, accessible names and queued/toast content. Immediate masking must bypass old-text animation. Report whether existing delivered OS toast content can be withdrawn; UI must not make an unsupported promise. Shortcut failure must be observable without replacing a working shortcut.
7. **Navigation (REQUIRED, D05/D14 pending):** browser Join result supplies success/failure feedback, not attendance state. More source URL and local fallback availability are independent. Old toast targets must be re-evaluated at activation and remain tied to the notified occurrence. Browser/platform validation details are deferred.
8. **Time and event status (D03/D11 pending):** UI must receive enough information to honour system 12/24 settings, cross-midnight dates, timezone-offset changes and user-visible all-day spans. Do not infer all-day as midnight, assume GMT+5:30, or compute status from displayed strings. Calendar/provider normalization and recurrence policy belong to technical plan.
9. **Overlap (D13 pending):** simultaneous eligible events need count/list/selection and stable identities even when title/time changes. Selection freezes while pointer/focus is interacting; primary event, selected list event and notification target can differ. Duplicate source occurrences need a technical decision before their UI count is reliable.
10. **Source health (D17 pending):** provide distinguishable checking/syncing/up-to-date/failed/stale/disabled/never-synced states and last-success time. No stale-age threshold is approved by this design. Decide whether/how saved events remain actionable when data is stale, then resolve any required disabled Join treatment with the designer.
11. **Host constraints:** current module registry is not a presentation arbiter; current snapshots, click handlers and toast activation are Antigravity-specific. The approved UI needs module-aware presentation without rewriting Antigravity's approval semantics. Ordinary host is non-activating; explicit keyboard route requires a focus-capable surface (D06).
12. **Layout constraints:** approved dimensions are DIPs; the fixed shell/card layering, dynamic row heights, scrolling cap, rounded hit area and mixed-monitor DPI affect host accommodation. Technical plan must preserve visible footer/hit area and must not apply legacy UiScale 0.6 accidentally. It should decide platform support mechanics, not redesign the approved geometry.
13. **Motion/accessibility:** proposed OS reduced-motion policy and screen-reader/focus semantics are observable UI requirements. Hiding a row/action removes it from interaction and accessible traversal. Invisible outgoing content must not retain active Join/More targets during preemption.
14. **Approval boundary:** D01–D18 remain pending. The technical plan must identify any inability to support a proposed UI contract and ask for a targeted design revision; it must not quietly resolve pending design choices through backend defaults.
