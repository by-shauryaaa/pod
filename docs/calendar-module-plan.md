# Calendar module: implementation plan (Google Calendar)

> **Note (28 October 2026):** For the Today's events expandable mini (`calendar.today`) for the Always-on display, see [standard-mods-plan.md §5](standard-mods-plan.md#5-calendar-todays-events-mini-do-this-after-screenshots-and-downloads). The Calendar card itself is unchanged.

13 October 2026. Planning only; no code has been written. Sources: the repository at commit `0c2a295` plus the **uncommitted** generic-layout working-tree changes (App.xaml, PillContentView, PodVisualSpec, MainWindow, ModuleRegistry, README, Tests, installer.iss); [generic-pod-visual-spec.md](generic-pod-visual-spec.md); the request; and its two screenshots. The other calendar documents in `docs/` were deliberately not used.

**Provider scope: Google Calendar only.** There is no Outlook, iCloud or generic-ICS support.

**Status:** decisions D-01 to D-34 were approved by the owner on 13 October 2026, and their outcomes are written into this plan (§15). D-35 (publishing URLs) is open.

**Implementation status (13 October 2026):** M1–M6 implemented on `main`, behind the Calendar switch (off by default).
- Code: `Modules/PodCardModule.cs`, `Controls/PodCardHost.cs`, `MainWindow` (shell); `Modules/Calendar/*` (engine, Google client, sync, cache, module, setup guide); `Controls/CalendarCardView.xaml`, `Views/EventDetailsWindow.xaml`, `Views/SettingsWindow.Calendar.cs`; `Security/*`; `Utils/GlobalHotkeys.cs`, `Utils/UserActivity.cs`.
- Tests: the default run includes `CalendarTests` (phase, birthday, DST, formatting, links, mapper, OAuth client, presenter, DPAPI cache, Credential Manager, loopback sign-in with PKCE, sync, and a module run with reminders, auto-expand, restart, Join/More, privacy, cancellation, disconnect and secret hygiene). UI modes: `--ui-host`, `--ui-calendar` (previews in `obj/calendar-*.png`), `--settings-preview`. Tests use a temporary config file.
- 14 October 2026: D-36/D-37 implemented. Reminders come from Google (`reminders`, and the calendar list's `defaultReminders`); the Settings timing card explains the rule and adds the whole-duration toggle; Demo has an "Ending soon" state.
- Deviations from the text below:
  - Provider join boilerplate is dropped from descriptions whenever a meeting link is detected, not only when it came from conference data.
  - Blank lines are collapsed in descriptions, because the box is four lines tall.
- Verified by tests: §16 #6 (IANA zone IDs resolve on this Windows build) and #7 in part (the loopback listener works without a URL ACL).
- Not yet verified: live Google calls with your project, toast activation when agPod is closed, the hotkey in the running app, and a firewall prompt on first sign-in.

**Legend**
- **[V]**: verified by reading the repo. A file reference is given.
- **[A]**: an assumption or external fact (often Google's behaviour) that was not verified here. Check it before relying on it.
- **[D-nn]**: a decision reference (§15).

---

## 1. Summary

- **What it is:** a read-only, M-width (150 DIP) Calendar card. It shows the next relevant Google Calendar event, expands on hover, and auto-expands shortly before a meeting so Join is one click away. It sits beside the Antigravity card and is never hidden by it. Both cards can be normal or expanded at the same time.
- **Data:** Google Calendar API v3 with read-only OAuth sign-in. **Each user creates and owns their own Google Cloud project and OAuth client.** The Calendar settings page walks them through it step by step, and they paste in (or import) the client ID and secret. agPod ships no Google credentials and needs no Google app verification. One or more Google accounts can be connected, and calendars show with their Google names and colours.
- **Main repo finding: the "generic layout" is generic only in its tokens and styles, not in its host.** The pod window renders exactly one card, driven by Antigravity's `PetStateManager`/`PetState`, and the Settings Modules page is hand-built per module. Screenshot 1 shows several cards side by side in one shell, and that has no implementation yet. Milestone M1 is therefore a host refactor that ships with no visible change.

## 2. What I found in the repo

| # | Finding | Evidence |
|---|---|---|
| F1 | WPF on .NET 10, TFM `net10.0-windows10.0.19041.0`. Single NuGet dependency: `Microsoft.Toolkit.Uwp.Notifications` 7.1.3. Tests are excluded from the main project. | [V] [AgyPet.csproj](../AgyPet.csproj) |
| F2 | `IModule` has `Id`, `Name`, `Description`, `IsEnabled`, `HasSettings` and `NormalSize` (default Large). The registry is a static list containing only `AntigravityModule`. `IsEnabled` proxies a flat `SettingsService` property. | [V] [Modules/ModuleRegistry.cs](../Modules/ModuleRegistry.cs) |
| F3 | Shared geometry: M card 150 wide, Mini 40 × 40, shell = card + 6, 46 high, radius 23/20, padding 8/5 (normal) and 8/5/8 (expanded), icon 24, header gap 8, section gap 6, buttons 24 high with gap 4, detail box at 20% black with radius 8. These match the generic spec. | [V] [Controls/PodVisualSpec.cs](../Controls/PodVisualSpec.cs), [App.xaml](../App.xaml) styles `PodSubtitleStyle`, `PodBodyTextStyle`, `PodTitleStyle`, `PodDetailBoxStyle`, `PodDetailsListStyle`, `PodPrimaryButtonStyle`, `PodSecondaryButtonStyle` |
| F4 | **Sizing and colour depend on Antigravity's `PetState`.** `GetShellWidth`, `GetCardWidth`, `GetCardBaseHeight` and `GetCardColor` all take `PetState`, and `Ready && !expanded` maps to the 40-wide Mini. | [V] `PodVisualSpec` |
| F5 | **The host has one card.** It has one `ShellBorder`, one `CardBorder`, and two cross-fade layers, both of type `PillContentView`. The window is fixed at **220 wide**. Height is `max(220, cardH + 19)`. The window stays centred on `_currentPillCenterX`. | [V] [MainWindow.xaml](../MainWindow.xaml) lines 20, 48–72; [MainWindow.xaml.cs](../MainWindow.xaml.cs) lines 515, 568, 734–738 |
| F6 | The morph engine animates a single shell width and card width, height, corner radius and colour over 300 ms (ease-out cubic). It is triggered only by `PetStateManager.PropertyChanged`. | [V] `MainWindow.xaml.cs` 413–581 |
| F7 | `GetTargetSpecs` and the approval-preview wrap use `ModuleRegistry.Modules[0].NormalSize`, so they depend on Antigravity being at index 0. | [V] `MainWindow.xaml.cs:460`, [PillContentView.xaml.cs:268](../Controls/PillContentView.xaml.cs) |
| F8 | Hover timers sit on the whole `PodHost`: open after 180 ms, close after 300 ms. They read Antigravity state directly. Approval cards ignore hover and stay expanded. | [V] `MainWindow.xaml.cs` 159–189, 687–708 |
| F9 | A click without a drag **always focuses Antigravity** and resets Done/Error/Quota to Ready. | [V] `MainWindow.xaml.cs` 650–670 |
| F10 | Hit-testing via `WM_NCHITTEST` covers only the one shell rectangle and the one card rectangle. The window is `WS_EX_NOACTIVATE \| WS_EX_TOOLWINDOW`, so it never takes focus. | [V] `MainWindow.xaml.cs` 199–243 |
| F11 | `PillContentView` is entirely Antigravity-specific: 11 visibility-switched state grids and Allow/Deny handlers. Approval buttons have a 500 ms enable guard. | [V] [Controls/PillContentView.xaml](../Controls/PillContentView.xaml); guard asserted in `Tests/Program.cs` 63–67 |
| F12 | Turning off Antigravity stops the hooks, native approvals and toasts, but **the pod still shows the Mini**. `MainWindow` never checks `EnableAntigravity`. | [V] grep: `HookHandler.cs:14`, `NativeApprovalMonitor.cs:122`, `ToastNotificationService.cs:48` |
| F13 | Settings: `AppConfigData` is a flat JSON file at `%APPDATA%\agPod\config.json` with `[JsonExtensionData]`. It is saved atomically (temp file, then move). `SettingsService` exposes one property per setting. `ResetToDefaults` replaces the whole object. | [V] [Config/PetConfig.cs](../Config/PetConfig.cs), [Config/SettingsService.cs](../Config/SettingsService.cs) |
| F14 | The About page shows the config path and has "Open config file" / "Show in folder", so **anything in config.json is visible to the user and to anyone looking over their shoulder**. | [V] `SettingsWindow.xaml.cs` About region |
| F15 | The Settings Modules page is hand-written XAML: an Antigravity card with a toggle and a ⚙ button (`BtnModuleSettingsAntigravity`) that goes to `PageAntigravityModule`. `NavigateTo` has a fixed switch over page names. It is not driven by `ModuleRegistry`. | [V] [Views/SettingsWindow.xaml](../Views/SettingsWindow.xaml) 385–480, `SettingsWindow.xaml.cs` `NavigateTo` |
| F16 | Toasts: `ToastNotificationService.ShowToast` returns early when `!EnableToasts \|\| ToastDoNotDisturb \|\| !EnableAntigravity`. Dedupe uses an **in-memory** `HashSet`. `OnActivated` **always** focuses an Antigravity window. Buttons are not used. The AUMID is `Google.Antigravity.Pod`. | [V] [Notifications/ToastNotificationService.cs](../Notifications/ToastNotificationService.cs) |
| F17 | "Do not disturb" means the app's own `ToastDoNotDisturb` flag. There is no Windows Focus/DND check. | [V] same file; `AppConfigData` |
| F18 | Logs and crash files: `crash.log` and `dispatcher_crash.log` write the **full `Exception.ToString()`**, and `native-approvals.log` is append-only. There is no logging framework. | [V] `App.xaml.cs` 75, 86; `MainWindow.xaml.cs:342` |
| F19 | The theme comes from `ThemeHelper`, and `SystemEvents.UserPreferenceChanged` is already subscribed in `MainWindow` and `SettingsWindow`. | [V] [Utils/ThemeHelper.cs](../Utils/ThemeHelper.cs), `MainWindow.xaml.cs:287–291` |
| F20 | The tray menu has Open Settings and Exit, and can be hidden (`ShowTrayIcon`). The pod context menu has Settings, Reset, Hooks and Exit, and **a UI test asserts that exact order**. | [V] [Utils/TrayIconManager.cs](../Utils/TrayIconManager.cs) 174–187; [Tests/Program.cs:264](../Tests/Program.cs) |
| F21 | Tests are a console harness (`Check(cond, msg)`) with modes `--ui-probe`, `--ui-style` and `--settings-memory`. The UI-style test asserts card width ∈ {200, 40} and shell = card + 6. | [V] `Tests/Program.cs` 13–27, 289–299 |
| F22 | Startup: a single-instance mutex. **Launching agPod a second time opens Settings** (`open-settings` over the named pipe). Any non-`--demo` argument goes down the CLI path, but unknown arguments fall through to the GUI. | [V] [App.xaml.cs](../App.xaml.cs), [Ipc/NamedPipeServer.cs](../Ipc/NamedPipeServer.cs) |
| F23 | Current release installer: `installer.iss`, producing `dist/agPod-Setup.exe` and installing to `{localappdata}\agPod`. The obsolete alternate Inno script was removed on 13 October 2026. The current installer runs `AgyPet.exe uninstall` (hooks only) on uninstall and ships the single exe plus licenses; it does not purge user data. `installer.ps1` remains a legacy helper targeting `{localappdata}\AgyPet`, not the release installer. | [V] [installer.iss](../installer.iss), [installer.ps1](../installer.ps1), [README.md](../README.md) |
| F24 | The Demo page and context-menu demos drive `PetStateManager` presets. Calendar can follow the same pattern for design QA. | [V] `SettingsWindow.xaml.cs` Demo region, [State/DemoPresetProvider.cs](../State/DemoPresetProvider.cs) |
| F25 | There is no existing HTTP, OAuth or network code in the app. The only IPC is a local named pipe. | [V] grep |

**Consequences:**
- F4–F11 mean Calendar cannot "just plug into" the shell, so §4.2 specifies a generic multi-card host.
- F5 + F11: a centred shell that widens would slide the Antigravity approval buttons under the cursor (D-32).
- F12 + F16 mean toasts and module-enable semantics must be separated per module.
- F14 + F18 mean tokens, client secrets and event data must never reach config.json or exception text.
- F20 + F22: a fully hidden pod (D-04) is still reachable via the tray or by relaunching.

---

## 3. Behaviour specification

### 3.1 Geometry (generic spec only; no Calendar-specific layout rules)

| Area | Value |
|---|---|
| Card (normal/expanded) | M: 150 wide in both states. Radius 20. |
| Card (Mini) | 40 × 40 with the 24 px icon centred. Used only for long events (§3.2). |
| Normal | Padding 8/5. Icon 24 at (8,8). Text from x = 40, **102 wide**. Row 1 (13 high) = phase + chip with a 4 gap. Gap 1. Title 16 high, one line, ellipsis. |
| Expanded | Padding 8/5/8. **Body 134 wide.** Header 26 high: icon, then two stacked 13-high lines (time range; then swatch + calendar name), **102 wide**. Then a 6 gap, then the sections. |
| Rows | 12 icon + 4 gap gives **118 wide** text, Geist Medium 10, line 13, with a 6 gap between rows. |
| Description box | `PodDetailBoxStyle`, text **126 wide**, `PodBodyTextStyle` (proportional, as in screenshot 2). Up to 4 lines, then ellipsis. |
| Buttons | Two equal buttons of **65 × 24** with a gap of 4: secondary "More…" and primary "Join Now" (or "Join" if "Join Now" doesn't fit; D-09). If only one is shown, it fills 134. |
| Surface colour | Neutral `#EDEDED` (D-03). The calendar's Google colour appears only in the chip and the swatch. |
| Shell | Σ card widths + 6 + 3 per inter-card gap (D-01). Calendar alone: 156 × 46. Antigravity Mini + Calendar: 46 + 3 + 150 + … = **199 × 46**. Antigravity L + Calendar: **359 × 46**. |

Text trimming at M (every element trims explicitly):
- **Chip:** `MaxWidth` = the space remaining after the phase text, with ellipsis.
- **Title:** one line in the normal card. In the expanded card it wraps to two lines, with ellipsis on the second.
- **Attendees:** first two names plus "+N". If two names don't fit in 118, show one name plus "+N". If one name doesn't fit, ellipsize the name but keep "+N". The count is never truncated. The text is measured with `FormattedText`.
- **Tooltips:** full text everywhere, except in privacy mode.

### 3.2 States and copy

**Superseded by D-36/D-37 (14 October 2026), which replace the look-ahead and the in-progress rules in the table below:**
- **Before the start:** the card appears at the event's earliest Google Calendar notification ("popup") reminder, capped at 2 hours, and counts down ("in 10 min"). Events without such a reminder don't appear before "Starting now". Each notification reminder also triggers an agPod toast with Join. Email reminders are ignored. The global look-ahead and "Remind me" settings are removed.
- **Default:** "Starting now" (`S − 1 min` to `S + 2 min`), then nothing, then "Ends in N min" for the last 5 minutes. Nothing after the end. Events shorter than 7 minutes stay continuous. There's no long-event Mini.
- **"Show events for their whole duration" (off by default):** in progress throughout, "Just ended" for 5 minutes, and long events shrink to the Mini (D-07).
- **Auto-expand:** meetings open at the auto-expand lead, but never before their card appears. Without reminders, that's at "Starting now".

Times are rendered in the user's local zone (§6.4). `S` = start, `E` = end, `t` = now.

| State | When | Card | Icon | Line 1 | Notes |
|---|---|---|---|---|---|
| Hidden | Nothing eligible | — | — | — | No calendar card at all |
| Upcoming | `S − lookAhead ≤ t < S − 1 min` (default look-ahead 15) | Normal | `event_upcoming` | `in 5 min` (⌈(S−t)/1 min⌉); `at 6:30pm` if ≥ 60 min | Screenshot state 1 |
| Starting now | `S − 1 min ≤ t < S + 2 min` (D-05) | Normal | `today` | `Starting now` | Screenshot state 2 |
| In progress | `S + 2 min ≤ t < E` | Normal | `today` | `Ends in 25 min` (< 60 min left), else `Until 7:00pm` | Join stays available (D-06) |
| Just ended | `E ≤ t < E + 5 min`, only if no other event is eligible | Normal | `today` | `Just ended` | Join kept for meetings that run over; no auto-expand or toast (D-06) |
| **Long event** (duration ≥ 4 h) | Upcoming and starting as above; normal card until **`S + 5 min`**, then **Calendar Mini until `E`** (D-07, D-34) | Normal → **Mini** | `today` | — (Mini has no text) | Hovering the Mini expands it to the full 150-wide expanded card; leaving returns it to Mini (D-34). No "Just ended" afterwards. Any other eligible event takes over the normal card. |
| All-day (setting, off by default) | During that local day, only if no timed event is eligible (D-12) | Normal | `today` | `All day` | No toast, no auto-expand |
| **Birthday** | **Once per day, in the morning** (D-22, D-33): first moment the user is active between 08:00 and 12:00 local, shown for 5 min (longer while hovered), then gone for the day | Normal | `cake` | `Today` | Shown even if all-day events are hidden. No toast, no auto-expand. Waits if a timed event is eligible; skipped if the morning window passes. |

Expanded content, top to bottom, with each row hidden when its data is missing (the card height is measured by the host):
1. Header: icon, then `5:30pm - 7:00pm`, then swatch + calendar name.
2. Title (≤ 2 lines).
3. Location (`location_on`).
4. Attendees (`group`).
5. Meeting link (`meeting_room`). The text is host + path from the **validated** URI; clicking it does the same as Join.
6. Time zone (`globe`/clock, `GMT+5:30`; D-08).
7. Description box.
8. Buttons.

Rules:
- **Join Now:** only with a validated meeting link.
- **More…:** whenever there is a validated `htmlLink` (D-11).
- **Description box:** whenever there is a description. It sits above the buttons in the meeting variant (D-09).
- **Details hidden from the user** (private on a shared calendar, free/busy-only access): title `Busy`, no detail rows.

**Icons** (D-10): Material Symbols (Apache-2.0), converted to XAML `Geometry` resources like `AppMarkGeometry`. 24 px: `event_upcoming`, `today`, `cake`. 12 px: `location_on`, `group`, `meeting_room`, globe-clock.

### 3.3 Interaction

- **Independent cards** (D-02): each card has its own hover timers (180/300 ms). Hovering the Calendar card expands only that card. Antigravity's approval card stays expanded regardless. **Both cards may be expanded at once.** Each expanded card overflows below the fixed 46-high shell, and the window height covers the tallest one.
- **Click (no drag) on the Calendar card background:** toggles a "pinned expanded" state until the pointer leaves. It never focuses Antigravity. Dragging moves the whole pod.
- **Auto-expand:** only for events with a meeting link, at `S − autoExpandLead` (default 5 min). The card stays expanded until `S + 2 min`, or until the pointer enters and leaves. Once per event instance. It is **not** suppressed by any Antigravity state (D-02). It never changes the Antigravity card's size or content, and it never moves it during an approval (§4.4).
- **Join Now:** re-validate the URI against the allowlist (§5.5), then `Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })`. Failure shows an inline "Couldn't open link" row for 4 s.
- **More…:** opens the event's Google Calendar page in the default browser. When `htmlLink` is missing or invalid: a small read-only **Event details window** themed like Settings (selectable text, keyboard-accessible). Hidden in privacy mode.

---

## 4. Architecture

### 4.1 Component map (new code under `Modules/Calendar/` unless noted; names are proposals)

```
                         ┌──────────────── UI thread ────────────────┐
ModuleRegistry ──► PodHost (MainWindow) ──► PodCardHost ×N ──► content view
   │                 ▲  layout/anchoring/shell width   │            ├─ PillContentView (Antigravity, unchanged)
   │                 │                                 │            └─ CalendarCardView (new; normal/expanded/Mini)
   ├─ AntigravityModule ─ adapter over PetStateManager
   └─ CalendarModule ──► CalendarPresenter (phase → view model, privacy redaction)
                           ▲ snapshot          ▲ ticks
                    CalendarStore ◄── CalendarScheduler (single timer, pure PhaseEngine, UserActivity)
                           ▲
                    CalendarSyncService (background, per connected account)
                           ├─ GoogleCalendarClient (HttpClient + System.Text.Json)
                           ├─ GoogleAuthService (user-supplied client, loopback + PKCE, refresh, revoke)
                           ├─ GoogleEventMapper, MeetingLinkDetector
                           ├─ CalendarCache (DPAPI, %LOCALAPPDATA%)
                           └─ SecretStore (Credential Manager)  [shared, Security/]
Notifications/ToastNotificationService (generalised) ◄── CalendarReminderService
Utils/GlobalHotkey (RegisterHotKey on the pod HWND) ──► privacy toggle
Views/SettingsWindow ── PageCalendarModule (+ Google setup guide);  Views/EventDetailsWindow
```

Pure, unit-testable classes (no WPF, no network, no `DateTime.Now`): `PhaseEngine`, `GoogleEventMapper`, `MeetingLinkDetector`, `TimeFormatter`, `AttendeeFormatter`, `OAuthClientValidator`, and the redaction step in `CalendarPresenter`. They take an injected `TimeProvider`, `TimeZoneInfo` and `IUserActivity` (last-input age, for birthdays). HTTP goes through an injectable `HttpMessageHandler`.

### 4.2 Generic multi-card host (prerequisite, milestone M1)

The goal is that Antigravity's look and behaviour stay pixel-identical, and the host can render N independent cards side by side.

1. **Presentation contract** (`IPodCardModule`, extending `IModule`):
   - `CardPresentation` (an immutable record): `Visibility` ∈ {Hidden, Mini, Normal, Expanded}; `CardColor`; `WantsExpanded` (approval, auto-expand); `HoldsPointerCriticalUi` (true for Antigravity while an approval is pending; used for anchoring, §4.4); `ContentKey`.
   - `CreateContentView()` (two instances for the cross-fade), `ApplyTo(view)`, `OnCardClicked()`, and a `PresentationChanged` event.

   `NormalSize` picks S/M/L. Modules never supply widths.
2. **`AntigravityModule` adapter:**
   - Ready + not expanded → Mini.
   - Ready-expanded / Working / Done → Normal or Expanded.
   - NeedsApproval → Expanded with `HoldsPointerCriticalUi`.
   - Error/Quota → Normal or Expanded.
   - The content view **is** today's `PillContentView`, unchanged. The click handler is today's F9 behaviour.
3. **`PodCardHost`:** extracted from `MainWindow`. It holds `CardBorder`, the two layers, the morph engine (F6), per-card hover timers (F8) and height measurement. Each host animates its own width (Mini ↔ M, as the generic spec allows), height, radius and colour.
4. **`MainWindow` becomes the shell:**
   - A horizontal `StackPanel` of `PodCardHost`s in registry order: Antigravity left, Calendar right (D-01).
   - Shell width = Σ widths + 6 + 3 × (n − 1), animated with the same 300 ms ease.
   - Window width and height are computed from the content (replacing the fixed 220; F5). Height covers the tallest expanded card.
   - Re-clamped to the work area.
   - **Positioning:** centred on `_currentPillCenterX` as today, except while anchored (§4.4).
5. **Hit-testing** (F10) covers the shell plus every visible card's rounded rectangle. The 3 DIP gaps are part of the black shell, so they count as "inside".
6. **Remove `Modules[0]`** (F7) and look modules up by `Id`. Replace `PodVisualSpec`'s `PetState` parameters with `(CardVisibility, NormalPodSize)`. Antigravity's colour mapping moves into its adapter.
7. **No visible module → hide the window** (`Visibility.Hidden`, keeping the HWND so the hotkey keeps working). Re-show it when a card appears (D-04).

**Rendering rules (D-01, D-02, D-04):**

| Antigravity module | Antigravity state | Calendar has content | Rendered (left → right) |
|---|---|---|---|
| Enabled | any (Mini, Normal, Expanded, approval, error, quota) | yes | Antigravity card as today + Calendar card (normal, expanded or Mini) |
| Enabled | any | no | Antigravity exactly as today |
| Disabled | — | yes | Calendar card only |
| Disabled | — | no | **Nothing: the pod window is hidden.** No Mini. |
| — | — | Calendar module disabled | Antigravity as today, or nothing if Antigravity is disabled too |

Reachability when the pod is hidden: the tray icon if shown, or **launching agPod again opens Settings** (F22). If the user turns Antigravity off while the tray icon is hidden, the Modules page shows: "When there's nothing to show, the pod hides. Launch agPod again to open Settings."

### 4.3 Registration

- `ModuleRegistry.Modules` gets a `CalendarModule` (`Id="calendar"`, `Name="Calendar"`, `NormalSize=Medium`, `HasSettings=true`).
- `IsEnabled` proxies `SettingsService.CalendarEnabled`, which **defaults to false**. That default is the switch every milestone ships behind.
- When the module is disabled, it stops the scheduler and the sync, unregisters the hotkey, and presents Hidden. Accounts and cache are kept.
- Settings Modules page (F15, D-29): a hand-built "Calendar" card mirroring Antigravity's (toggle + ⚙ → `NavigateTo("calendar")` → `PageCalendarModule` with "← Back to Modules").
- Demo page: Calendar presets (upcoming, starting now, in-person expanded, meeting expanded, long-event Mini, birthday, privacy, overlap, side by side with an approval) built from fixtures, so design QA needs no Google account.

### 4.4 Coexistence with Antigravity

Your D-02 answer replaces the brief's original "pending reminder waits" rule. Calendar is never hidden or deferred. "Antigravity always has priority" now means the following three guarantees.

1. **Calendar never changes Antigravity's card.** It doesn't alter its content, size or colour, and it doesn't take its input. The cards are independent `PodCardHost`s.
2. **Antigravity's approval buttons never move under the pointer (D-32).** While Antigravity reports `HoldsPointerCriticalUi`, the host **anchors the Antigravity card's screen position**. Calendar appearing, disappearing or switching between Mini and M grows or shrinks the shell **to the right only**. When the approval resolves, the pod re-centres with the normal 300 ms ease. If anchoring would push the shell off the work area, the Calendar change waits (it is not dropped) until the approval resolves or the pointer leaves the Antigravity card. Antigravity's existing 500 ms button guard (F11) remains as a second safety net.
3. **The toast** fires on time regardless of Antigravity state (D-13).

---

## 5. Data handling (Google Calendar)

### 5.1 Google Cloud setup: done by the user, explained in Settings (D-15)

agPod ships **no** OAuth client. Each user creates their own (`OAuthClientValidator` checks the inputs). The Calendar settings page contains a **"Set up Google access" guide**: numbered steps, each with an "Open this page" button that launches the Google Cloud Console page in the browser [A: exact console URLs and labels must be re-checked at implementation, and kept in one resource file for easy updates]:

1. **Create a project** in Google Cloud Console (any name, e.g. "agPod").
2. **Enable the Google Calendar API** for that project.
3. **Configure the OAuth consent screen / Google Auth Platform:**
   - App name (e.g. "agPod (personal)") and the user's own email as the support and developer contact.
   - **Audience: External** if they will connect personal Gmail accounts or accounts from more than one organization. **Internal** is possible only when the project lives in a Workspace organization and every connected account belongs to it. Internal avoids the unverified-app screen [A].
   - Add the two scopes from §5.2. Adding scopes here is optional for a personal project, but it makes the consent screen clearer [A].
   - **Publishing status.** **[V, observed 13 October 2026]** The console blocks *Publish app* for an External app until Branding has a valid app name, support email, **homepage URL and privacy policy URL**. The guide therefore offers two paths:
     - **Quick start (Testing):** add the user's own account(s) under *Audience → Test users*. Sign-ins expire after 7 days [A], so the user clicks Reconnect weekly. The `invalid_grant` hint (§5.2) covers this.
     - **No weekly reconnect (In production):** under *Branding*, enter the homepage URL and privacy policy URL and add their domain under *Authorized domains*, then *Publish app*. The guide shows agPod's published homepage and privacy-policy URLs ready to copy (D-35). After publishing, the console shows a "Your app requires verification" banner [V]. The guide tells users to ignore it and not submit for review. An unverified production app shows Google's "Google hasn't verified this app" screen to the owner, who continues via *Advanced → Go to agPod (unsafe)* [A].
4. **Create credentials → OAuth client ID → Application type "Desktop app"**, then download the JSON.
5. **Back in agPod:** either click **Import client file…** (reads the downloaded `client_secret_*.json`) or paste the **Client ID** and **Client secret**.
   - Validation: the client ID must end in `.apps.googleusercontent.com`, the secret must be non-empty, and the JSON must be `installed`-type.
   - After importing, the guide suggests deleting the downloaded file from Downloads.
6. **Connect Google account.**

The guide also states plainly: "These credentials belong to your own Google project. agPod sends them only to Google." Status chips per step show what's done: "Client configured ✓", "Account connected ✓". If the client is missing, Connect is disabled, with a link to the guide.

### 5.2 Sign-in (`GoogleAuthService`)

- **Flow:** OAuth 2.0 for installed apps, using the **user's** client ID and secret.
  1. Open the system browser at the authorization endpoint with `response_type=code`, PKCE `S256`, a random `state`, `access_type=offline`, `prompt=consent` (first connect), and `redirect_uri=http://127.0.0.1:<random port>/`.
  2. A `TcpListener` bound **only to 127.0.0.1** accepts one request (5-min timeout). It checks `state`, then returns "You can close this tab".
  3. Exchange the code for an access token and a refresh token.
- **Scopes (D-16):** `calendar.calendarlist.readonly` + `calendar.events.readonly` [A: availability], fallback `calendar.readonly`. No identity scopes; the account label is the primary calendar's id [A].
- **Granted-scope check:** if the user unticked a scope [A], show "agPod needs permission to read your calendars" and offer Connect again.
- **Tokens:**
  - The refresh token goes to Credential Manager. The access token is held in memory and refreshed about 5 minutes before expiry or on a 401.
  - `invalid_grant` → "Reconnect needed". If refresh tokens die after about 7 days, the status adds the hint "Your Google project may still be in Testing; set it to In production (step 3)."
  - `invalid_client` / `unauthorized_client` → "Client ID or secret is wrong or was deleted" → link to step 5.
- **Disconnect:** best-effort revoke, then delete the account's credential, cached events and reminder keys.
- **Changing or removing the client:** this disconnects all accounts, because their refresh tokens are bound to the old client [A], after a confirmation.
- **Library (D-17):** plain `HttpClient` + `System.Text.Json`.

### 5.3 Managed (school or work) accounts

- Workspace admins can block third-party apps or the Calendar API. The redirect then returns an `access_denied`/`admin_policy_enforced`-style error [A].
- agPod shows: "Your organization doesn't allow this app to read your Google Calendar." It offers two documented options:
  - (a) Ask an admin to trust **your** client ID (shown with a copy button) under API controls → App access control.
  - (b) If your organization lets you create Cloud projects, create the project inside it with audience **Internal** (step 3).
- No workaround around policy is suggested. There is no secret-iCal fallback (D-14).
- Multiple accounts (D-19): one External client can sign in personal and school accounts. Each account appears separately with its own status, so a blocked school account doesn't affect the personal one.

### 5.4 Fetching (`GoogleCalendarClient`)

- **Calendar list:** `GET /calendar/v3/users/me/calendarList?minAccessRole=freeBusyReader&fields=items(id,summary,summaryOverride,backgroundColor,foregroundColor,primary,accessRole,timeZone),nextPageToken`. Fetched on connect, when Settings opens, and every 6 h.
- **Events (per enabled calendar):**
  `GET /calendar/v3/calendars/{id}/events?singleEvents=true&orderBy=startTime&timeMin=<now−1h>&timeMax=<now+48h>&maxResults=250&fields=items(id,status,htmlLink,summary,description,location,start,end,attendees(displayName,email,self,resource,responseStatus),conferenceData(entryPoints(entryPointType,uri)),hangoutLink,eventType,visibility,updated),nextPageToken`
  - `singleEvents` expands recurrences server-side [A].
  - `timeMin` filters on end time, so in-progress events are included [A].
- **Polling (D-23):** every 5 min, plus startup (after the cache loads), Sync now, resume, network available, and a targeted refresh 2 min before each pending reminder. `watch` push isn't feasible for a desktop app.
- **Errors:**
  - 401 → refresh once, then Reconnect.
  - 403 rate-limit / 429 / 5xx → back-off 1/2/5/15 min with jitter.
  - 404 calendar → "No longer available", disabled.
  - Accounts and calendars sync independently. 30 s timeout, HTTPS only, system proxy.
- **Quota:** the user's own project. Roughly 1.5k requests per day for ~5 calendars, far below the defaults [A].

### 5.5 Mapping to `CalendarEvent` (`GoogleEventMapper`)

- **Kept fields** (nothing else; emails are not stored):
  - `InstanceKey` = hash(accountId, calendarId, event id)
  - `AccountId`, `CalendarId`
  - `Title` (`summary`; missing → `Busy` if details are hidden, else `(No title)`)
  - `StartUtc`/`EndUtc` from RFC 3339 `dateTime`; for all-day events, `StartDate`/`EndDate` (exclusive end)
  - `EventTimeZoneId`, `Location`, `DescriptionPlain` (≤ 4 KB)
  - `AttendeeNames` (display name, else the email local-part; ≤ 50) and `AttendeeCount`, both excluding `resource=true`
  - `MeetingLink` + provider
  - `EventPageUrl`, `SelfResponse`, `EventType`, `Status`, `Updated`
- **Filtering (D-22):**
  - Drop: `status=cancelled`; events the user **declined** (setting, on by default); `eventType` `workingLocation` and `outOfOffice`; calendars not enabled.
  - Keep: `focusTime`, `fromGmail`, `default`.
  - **Birthdays:** `eventType=birthday`, plus events on Google's contacts-birthday calendar if it appears as a separate calendar [A]. They are kept and routed **only** to the once-a-morning birthday rule (§6.5), never the normal timed/all-day flow.
- **Sanitising:** HTML → plain text and never rendered; entities decoded; control characters and bidi overrides removed; whitespace collapsed; conference boilerplate dropped when the link came from `conferenceData` [A, heuristic].
- **Meeting link (`MeetingLinkDetector`; D-30):**
  - Candidate order: `conferenceData` video entry point → `hangoutLink` → `location` → description URLs.
  - Accepted only for an absolute `http/https` URI with no user-info, ≤ 2048 chars, and a host on or under `meet.google.com`, `zoom.us`, `teams.microsoft.com`, `teams.live.com` or `webex.com` (IDN → ASCII, dot-boundary match). Launched as `https`.
  - Safe Links are unwrapped only to an allowlisted host.
  - Display text comes from the validated URI.
- **Event page:** `htmlLink` only if `https` on a Google Calendar host [A: confirm the host].
- **Calendar name and colour (D-21): exactly as in Google**, with no local override: `summaryOverride ?? summary` (the user's own rename in Google) and `backgroundColor`. Chip text is black or white, whichever contrasts better (≥ 4.5:1, with Google's `foregroundColor` as a hint). A rename or recolour in Google appears after the next calendar-list refresh, or immediately via Settings → Refresh list.

### 5.6 Storage

| Data | Where | Protection |
|---|---|---|
| OAuth client ID + secret (user's own) | Credential Manager, generic credential `agPod/google-client` (D-24) | OS-protected. The ID is also displayed in Settings for admin requests. Never in config.json. |
| Refresh token per account | Credential Manager `agPod/google/<accountId>`, `CRED_PERSIST_LOCAL_MACHINE`, via P/Invoke `CredWrite/CredRead/CredDelete` (D-24) | Never in config.json. |
| Access token | Memory only | — |
| Account labels, enabled calendar ids and order, module settings | `config.json` → nested `Calendar` object (§7.1) | Not secret; visible via About (F14). |
| Event cache (next 48 h), fired-reminder keys, birthday "shown today" keys | `%LOCALAPPDATA%\agPod\calendar\cache.bin`, DPAPI `CurrentUser` (D-25) | Offline startup. Past items are purged on write. Corrupt → discard and resync. |

`ResetToDefaults` keeps the `Calendar` object and the credentials (D-26).

---

## 6. Time and state logic

### 6.1 Principles
- All comparisons use **UTC instants** from the injected `TimeProvider`. Local time is used only for formatting and for the birthday morning window.
- `PhaseEngine.Evaluate(events, birthdays, nowUtc, settings, localZone, userActivity)` is pure. It returns the selected item, its card form (Normal, Mini or Hidden), the phase-text inputs, and the **next instant at which anything could change**.

### 6.2 Scheduler
- One `DispatcherTimer` set to `nextChange − now`, clamped to [1 s, 60 s] while a card is visible, and ≤ 5 min otherwise. Change points:
  - Look-ahead entry; auto-expand time; toast time; the pre-reminder refresh
  - The start of "Starting now"; `S + 2 min`
  - **`S + 5 min` for long events (→ Mini)**
  - Each countdown minute boundary
  - `E`; `E + 5 min`
  - **08:00 local and 12:00 local** (birthday window), and the birthday's 5-min display end
- Each tick re-reads the clock, so drift never accumulates.
- **Birthday activity check:** inside 08:00–12:00, while a birthday is pending, evaluate every 60 s. "Active" = session unlocked and last input < 60 s ago (`GetLastInputInfo`). `SystemEvents.SessionSwitch` (unlock) triggers an immediate evaluation.
- Re-evaluate immediately on: sync completion; settings changes; privacy toggle; `SystemEvents.TimeChanged` (+ `TimeZoneInfo.ClearCachedData()`); resume; `UserPreferenceChanged` Locale (+ `CultureInfo.CurrentCulture.ClearCachedData()`; reuses the existing subscription, F19).

### 6.3 Reminders after sleep or late discovery
- The toast fires if `S − lead ≤ t < S`, even if late. No toast at `t ≥ S`. Auto-expand follows the same rule, extended to `S + 2 min`.
- **Dedupe:** `InstanceKey + StartUtc`, persisted. A moved event reminds again, and a restart doesn't repeat a reminder.

### 6.4 Time zones and DST
- **Instants:** Google returns `dateTime` with an offset and expands recurrences in the event's own zone [A], so `DateTimeOffset` parsing is exact.
- **Display:** convert to the current local zone. The zone row shows the local offset at the event's start (`GMT+5:30`, `GMT-4`, `GMT+5:45`, `GMT`). If the event's own zone differs at that instant, append `· event GMT-4`, using ICU-backed `FindSystemTimeZoneById` [A]. If lookup fails, the suffix is omitted (D-08).
- **12/24 h** from `ShortTimePattern`: `5:30pm` / `17:30`; separator ` - `; midnight crossing `11:30pm - 1:00am +1`; multi-day `Mon 9:00am - Wed 5:00pm` (D-08).
- **All-day and birthday dates** are floating local dates.
- Clock and zone changes are handled by §6.2.

### 6.5 Special events
- **Long events (D-07, D-34):** duration ≥ 4 h.
  - They follow the normal Upcoming → Starting now path.
  - In-progress they stay in the normal card until `S + 5 min`, then the card shrinks to the **Calendar Mini** (40 × 40, `today` icon) until `E`.
  - The Mini hover-expands to the full expanded card.
  - If another event becomes eligible, it takes the normal card, and the long event is counted only in `+N` / "Also:".
  - There is no "Just ended" afterwards.
- **All-day (D-12):** hidden by default. When enabled, shown that day only when no timed event is eligible.
- **Birthdays (D-22, D-33):**
  - Each birthday is shown **once per local date**: at the first moment the user is active between **08:00 and 12:00**, as a normal card (`cake` icon, `Today` + chip + title) for **5 min**, extended while hovered.
  - Then it is marked shown (persisted) and doesn't return that day, even after a restart.
  - If a timed event is eligible at that moment, the birthday waits within the window.
  - If the user isn't active before 12:00, it is skipped for the day.
  - Several birthdays on one day appear together as one card ("Alicia's birthday", `+1`).
  - No toast, no auto-expand, no Join.
  - Shown regardless of the all-day setting.

### 6.6 Overlaps and selection (D-27)
Ranking:
1. Starting now
2. Upcoming (soonest)
3. In progress (latest start; long events excluded once they go Mini)
4. Just ended
5. Birthday (inside its window)
6. All-day
7. Long event in Mini form

Ties are broken by: has a meeting link → accepted over tentative → calendar order → title. The normal card shows the top item, with `+N` in row 1. The expanded card lists every additional event with its time and title. Titles wrap; the list scrolls after 130 DIP instead of replacing remaining events with another count. While hovered, keep the advertised selection and events readable even if a notification phase expires. Re-resolve current event data on each update, removing cancelled, moved, declined or ended items. Leaving hover resumes the normal phase/visibility rules. Privacy hides all additional titles.

### 6.7 Cancellation and changes
If a sync shows the displayed event cancelled, declined, moved out of the window or deleted: the card cross-fades to the next selection, or to Hidden (and the pod hides if nothing else is visible). The pending toast is cancelled, and a delivered toast is removed. The pre-reminder refresh (§5.4) catches most last-minute changes.

---

## 7. Settings

### 7.1 Storage
`AppConfigData.Calendar` (a nested `CalendarSettings`). `SettingsService` gets `CalendarEnabled` and `UpdateCalendar(Action<CalendarSettings>)`.

| Setting | Default | Range |
|---|---|---|
| `Enabled` | false | |
| `LookAheadMinutes` | 15 | 5, 10, 15, 30, 60, 120 |
| `ReminderLeadMinutes` (toast) | 5 | 0 to 30, ≤ look-ahead |
| `AutoExpandEnabled` / `AutoExpandLeadMinutes` | true / 5 | 0 to 15, ≤ look-ahead |
| `ToastsEnabled` | true | Also gated by the global `EnableToasts` / `ToastDoNotDisturb` |
| `ShowAllDay` | false | |
| `HideDeclined` | true | |
| `ShowBirthdays` | true | Morning-once rule (D-33) |
| `PrivacyMode` | false, persisted (D-28) | |
| `PrivacyHotkey` | `Ctrl+Alt+Shift+B` (D-28) | Changeable; can be cleared |
| `GoogleClientConfigured` | false | Flag only. The ID and secret live in Credential Manager. |
| `Accounts[]` | empty | `{ AccountId (Guid), Label (address), Status }`. No tokens. |
| `Calendars[]` | — | `{ AccountId, CalendarId, Enabled, Order }`. **No name or colour overrides** (D-21). |

### 7.2 Calendar settings page (`PageCalendarModule`, existing Settings styles)
1. Back link, title, module toggle.
2. **Set up Google access:** the guided steps from §5.1, with status chips. It is collapsed once the client is configured and an account is connected. "Change client…" and "Remove client…" have confirmations (§5.2). It shows the client ID with a Copy button.
3. **Google accounts:** for each account, address + status + **Reconnect** + **Disconnect** (with confirmation; revokes). **Connect Google account** shows an "Opening your browser…" panel with Cancel.
4. **Calendars:** grouped by account, built from Google's calendar list. Each row has an enabled toggle (default: primary on, others off; D-20), the **Google colour swatch and Google name (read-only)**, and up/down ordering. **Refresh list** sits below. "Add/remove calendars" = connect or disconnect accounts, and enable or disable calendars.
5. **Timing:** look-ahead, reminder lead, auto-expand toggle and its lead (validated ≤ look-ahead), show all-day events, hide declined events, show birthdays in the morning.
6. **Notifications:** Calendar toasts toggle. It notes when the global "Do not disturb" is on.
7. **Privacy:** privacy mode toggle; hotkey capture + Clear (warns if `RegisterHotKey` fails).
8. **Sync:** Sync now, plus "Last synced 10:42".

Context menu and tray (D-28): add a checkable **Privacy mode** item to both. Update the menu-order test (F20).

---

## 8. Notifications

1. **Generalise `ToastNotificationService`** (F16):
   - A generic `Show(ToastRequest)` gated by `EnableToasts && !ToastDoNotDisturb && module.IsEnabled && moduleToastsEnabled`. Antigravity's helpers keep their current behaviour.
   - A `module=` argument on every toast; `OnActivated` dispatches by module.
2. **Calendar toast** at `S − ReminderLead` (D-13):
   - Title `Starting in 5 min · Pod` / `Starting now · Pod`; body: title, then `Design Club · 5:30pm - 7:00pm`.
   - Buttons: **Join** (only with a link) and **Dismiss**. The body opens the Google event page (or the details window).
   - It fires for all timed events, independent of Antigravity state. **No toasts for birthdays, all-day events, or the long-event Mini transition.**
3. **The link is never put in the toast XML.** Buttons carry only `InstanceKey`; the link is re-validated on activation.
4. **Lifetime:** `Tag = InstanceKey`, `Group = "calendar"`, `ExpirationTime = E`. Removed if the event is cancelled.
5. **Do not disturb:** the app's DND flag suppresses calendar toasts. Windows Focus/DND is handled by the OS [A].
6. **Privacy mode:** body `Busy` + `Starts 5:30pm`. Join kept.
7. **Activation when the app isn't running:** the Toolkit relaunches the exe with an activation argument [A]. `App.OnStartup` treats it as a GUI launch (no `AttachConsole`). Verify in M4.

---

## 9. Security and privacy

- **Read-only:** only `*.readonly` scopes; only GET requests to `calendarList` and `events`.
- **User-owned client:** the client ID and secret come from the user's own Google project and live only in Credential Manager. They are sent only to Google's OAuth endpoints. They never appear in config.json, logs or exception text. There are **no shipped secrets in the repo or the exe**.
- **Tokens:** refresh tokens in Credential Manager; access tokens in memory; sent only in the `Authorization` header to `https://www.googleapis.com`. The redirect URL (with its single-use code) is never logged.
- **OAuth hardening:** PKCE S256; `state` check; loopback on 127.0.0.1 only; single request; 5-minute timeout; errors shown only as mapped messages; system browser only [A].
- **Import of the client JSON:** read once, validate, store in Credential Manager, keep no copy. The UI suggests deleting the downloaded file.
- **No event data in logs:** the calendar code writes no files except `cache.bin`.
  - Background tasks catch all exceptions and map them to `CalendarSyncError`: `NotConfigured`, `InvalidClient`, `ReconnectNeeded`, `BlockedByAdmin`, `ScopeMissing`, `RateLimited`, `Network`, `Timeout`, `ServerError`, `CalendarGone`, `MalformedResponse`.
  - `Exception.Message` is never surfaced or persisted (F18). Model, token and client types redact `ToString()`.
  - Sentinel test (§11).
- **Untrusted content:** sanitising (§5.5), no HTML rendering or remote images, a 5 MB response cap, and only allowlisted, validated URIs launched.
- **Privacy mode** (setting + global hotkey; D-28):
  - **Normal card:** phase kept; chip hidden; title `Busy`.
  - **Expanded card:** time and zone kept; header line 2 `Busy`; title `Busy`; location, attendees, link text, description, "Also:" and More… hidden; Join kept.
  - **Birthday card:** title `Busy`.
  - **Mini:** unchanged (icon only).
  - Tooltips and the details window are disabled. Toasts follow §8. The switch is instant.
- **Data minimisation:** no emails stored, descriptions capped, a 48 h encrypted cache, and everything purged on Disconnect or uninstall.

## 10. Performance

- **Idle:** one timer (≤ 5 min; 60 s only inside the birthday window while one is pending) and a 5-minute poll per account (1–3 small, field-filtered requests).
- **Card visible:** one evaluation per minute boundary. Text updates in place. A morph happens only on a phase, form or content change (per-card `ApplySnapshot` path, F6).
- **Sync:** off the UI thread, delivering one immutable snapshot per sync.
- **Startup:** not delayed; the cache loads asynchronously after the window is shown.
- **Pod hidden:** no rendering cost. Hiding and showing the window must not leak HWND resources or drop the hotkey.
- **Budgets to measure in M6:** < 15 MB added working set; zero CPU between ticks; no UI-thread stall > 16 ms during sync.

## 11. Testing

Tests extend `Tests/Program.cs` (F21). Pure logic is tested by default; UI checks go under `--ui-style`.

- **Recorded JSON fixtures** (`Tests/Fixtures/Calendar/*.json`, synthetic):
  - `calendarList` with `summaryOverride` and colours.
  - Every `eventType`, including birthdays and the contacts-birthday calendar.
  - Declined, tentative, cancelled and private events.
  - All-day, multi-day, midnight-crossing and ≥ 4 h events.
  - DST-crossing recurrences.
  - Conference variants, Safe Links, spoofed hosts, bidi text, HTML descriptions, rooms, paging.
  - Error bodies for 401, 403 rate-limit, 403 admin-blocked, `invalid_client`, `invalid_grant`, 404 and 5xx.
- **`OAuthClientValidator`:** valid and invalid client IDs, empty secret, web-type vs installed-type JSON, a malformed file.
- **`GoogleAuthService`** (fake endpoints and browser): PKCE and state, timeout, `access_denied`, missing scope, refresh, `invalid_grant`, the Testing-status hint, `invalid_client`, revoke on Disconnect, changing the client disconnects accounts.
- **PhaseEngine** (fake `TimeProvider`, `IUserActivity`):
  - Every boundary in §3.2 (±1 s); countdown rounding; overlap ranking; hover-freeze.
  - **Long event: normal → Mini at `S + 5 min` → gone at `E`; Mini superseded by a short event.**
  - **Birthday: shown at the first activity after 08:00; not before 08:00; skipped after 12:00; shown once per day across a restart; waits for a timed event; several birthdays grouped.**
  - Late discovery; sleep/resume; reminder dedupe across restart; a moved event reminding again.
- **Display time-zone matrix:** Asia/Kolkata, America/New_York, Europe/London, Australia/Lord_Howe, Asia/Kathmandu, Pacific/Chatham, UTC. DST on both sides, the event-zone suffix, 12 h / 24 h.
- **Link detector:** an accept/reject table.
- **Privacy:** the redacted model and the toast payload contain no sensitive fields.
- **Secret and log hygiene:** after configure, connect, refresh, error and disconnect runs, no sentinel client secret, token, title or link appears in any file under `%APPDATA%\agPod` or `%LOCALAPPDATA%\agPod`, nor in config.json.
- **Host (M1 onwards):**
  - Antigravity checks unchanged.
  - Widths: Mini + M = 199, L + M = 359; Calendar Mini ↔ M animation.
  - **Both cards expanded at once**; window height covers the tallest.
  - **Approval anchoring:** the Antigravity card's screen X is unchanged while Calendar appears or disappears during an approval, and the pod re-centres afterwards.
  - **Pod hidden when Antigravity is disabled and there's nothing to show**; it re-shows when an event arrives; the hotkey still works while hidden.
  - Hit-testing through the gaps; the updated menu-order test.
- **Manual QA:**
  - A personal Gmail account (External audience, production, unverified) and, if available, a Workspace account, including an admin-blocked one.
  - Following the in-app setup guide from scratch.
  - The four screenshot states.
  - An approval arriving while the Calendar card is expanded and while it switches to Mini.
  - 100/150/200% scaling; top-left, top-right and centre presets.
  - Sleep/resume; Windows time-zone and 12/24 h changes.
  - Toast Join with the app open and closed.
  - Revoking access at myaccount.google.com.
  - A birthday morning.

## 12. Installer changes (`installer.iss` only; F23, D-31)

- **Files:** none new. No new NuGet packages (D-17) and no embedded credentials. Add the Material Symbols notice (Apache-2.0) to `THIRD-PARTY-LICENSES`.
- **Build:** no secrets are needed to build or release.
- **Uninstall cleanup (D-26):** a new CLI command `purge-calendar-data`. It makes a best-effort token revoke (2 s timeout), deletes the `agPod/google/*` and `agPod/google-client` credentials, and deletes `%LOCALAPPDATA%\agPod\calendar`. Add it to `[UninstallRun]` in `installer.iss`, separate from the hooks-only `uninstall` command. `installer.ps1` is legacy and not updated.
- **Startup arguments:** handle the toast-activation argument (§8).
- **Upgrades:** keep the existing `AppId`. No new registry keys or elevation.
- The 127.0.0.1-only loopback listener should not trigger a firewall prompt [A]. Verify this.

## 13. Milestones

Every milestone ships with `CalendarEnabled = false` by default.

| M | Scope | Shippable result | Exit criteria |
|---|---|---|---|
| M0 | Commit the generic-layout working tree and installer cleanup; the developer creates a personal test Google project by following the draft setup steps | Baseline | The steps work end to end in a browser |
| M1 | Multi-card host (§4.2): presentation contract, Antigravity adapter, independent per-card hover and click, multiple expanded cards, dynamic window size, **approval anchoring**, **hide window when nothing is visible**, hit-testing, `Modules[0]` removal | No visible change with Antigravity on | Existing tests and probes pass; a demo-only second card renders; anchoring and hiding tests |
| M2 | `CalendarModule`; Settings card and page with the **setup guide**, client import/paste, Connect/Disconnect (multi-account), calendar list (Google names and colours); events fetch, mapping, DPAPI cache, sync status; **normal card** states incl. just ended; Demo presets | Calendar visible next to Antigravity | Validator, auth, mapper, phase and TZ tests; secret-hygiene test |
| M3 | Expanded card, hide-empty rows, M trimming, link detection, Join, More… → Google page (+ details window fallback), overlap row, **long-event Mini** | Hover details, one-click Join | Link and geometry tests; screenshot parity |
| M4 | Auto-expand, generalised toasts with Join, pre-reminder refresh, persisted dedupe, sleep/resume, toast activation when closed | Reminders | Reminder tests; manual toast QA |
| M5 | Privacy mode, hotkey and menu items; all-day option; declined/eventType filters; **birthday morning rule**; cancellation polish | Feature complete | Privacy and birthday tests |
| M6 | Hardening: TZ matrix, performance, `purge-calendar-data` + `installer.iss`, licenses, accessibility pass, managed-account QA, setup-guide copy check against the current Google console | Release candidate | Budgets met; manual QA |

(The previous Google app-verification milestone is gone: each user's app is their own, so verification isn't needed.)

## 14. Risks

| Risk | Likelihood / impact | Mitigation |
|---|---|---|
| The host refactor regresses Antigravity approvals | Medium / High | M1 isolated; content view reused unchanged; UI probes; manual approval QA |
| **Calendar appearing beside an approval shifts Allow/Deny under the cursor** | High without mitigation / High | Anchoring (§4.4, D-32) + the existing 500 ms guard; tests |
| Publishing needs homepage and privacy-policy URLs, adding setup steps or a weekly reconnect | Certain / Medium | Shared agPod-hosted pages (D-35); Testing path documented as a quick start |
| **Setup is too technical for some users** (Cloud Console, consent screen, client creation) | High / Medium | Step-by-step guide with direct links, JSON import, validation, clear status per step; copy kept in one resource file and re-checked each release |
| Google Console UI or wording changes make the guide stale | Medium / Medium | Guide text is data-driven; M6 check; a link to Google's own docs per step |
| Unverified-app warning alarms users; or the project is left in Testing so sign-in expires weekly [A] | Medium / Medium | The guide explains both; a targeted "Testing status?" hint on weekly `invalid_grant` |
| Workspace admins block the user's client | High for managed accounts / High | Clear message, client ID copy, Internal-project option; no policy workaround |
| Two expanded cards make a tall, wide pod that covers more of the screen | Medium / Low | Each collapses on hover exit; auto-expand ends at `S + 2 min` |
| Hidden pod with the tray icon hidden confuses users | Low / Medium | Relaunch opens Settings (F22); explanatory note on the Modules page |
| Birthday "active in the morning" detection misfires (PC left unlocked overnight) | Low / Low | Requires input within 60 s, not just an unlocked session |
| Polling misses a last-minute change | Medium / Low | 5-minute poll + pre-reminder refresh + Sync now |
| 150 DIP is cramped | High / Low–Medium | Trimming rules, tooltips, More… → Google page, "Join" fallback label |
| Toast activation quirks for an unpackaged app | Medium / Medium | Verify in M4 |
| Global hotkey collisions | Medium / Low | Changeable, clearable, failure reported |
| Secret or event text leaks via crash.log | Low / High | Error codes, redacting `ToString`, sentinel test |
| The non-activating pod blocks keyboard users from Join | Certain / Medium | Toast Join and the details window as keyboard paths |

## 15. Decision register

### Decided (13 October 2026)

| ID | Decision | Outcome |
|---|---|---|
| D-01 | Card order and spacing | Antigravity left, Calendar right; 3 DIP gap; shell centred (except while anchored, D-32) |
| D-02 | Antigravity states that hide Calendar | **None.** Both cards stay visible; each can be normal or expanded independently, including during approval, error or quota |
| D-03 | Card surface | Neutral `#EDEDED`; Google colour only in the chip and swatch |
| D-04 | Antigravity disabled | Calendar card alone when there is an event; **otherwise nothing (pod hidden, no Mini)** |
| D-05 | "Starting now" window | `S − 1 min` to `S + 2 min` |
| D-06 | In-progress / just-ended | `Ends in N min` / `Until h:mm`; `Just ended` for 5 min with Join kept |
| D-07 | Long events (≥ 4 h) | **Normal card until 5 min after start, then the Calendar Mini until the end** |
| D-08 | Time and zone formatting | As recommended (§6.4) |
| D-09 | Description with buttons; label fit | As recommended |
| D-10 | Icons | Material Symbols |
| D-11 | More… | Google event page; details window as fallback |
| D-12 | All-day events | Off by default; when on, only when no timed event is eligible; no toast or auto-expand |
| D-13 | Toasts | Fire on time for timed events regardless of Antigravity; Join only with a link |
| D-14 | Data access | Google Calendar API with read-only sign-in only; no iCal fallback |
| D-15 | Google Cloud project | **Each user owns and sets up their own project and OAuth client, guided by the Calendar settings page**; agPod ships no credentials; no verification |
| D-16 | Scopes | `calendar.calendarlist.readonly` + `calendar.events.readonly` (fallback `calendar.readonly`) |
| D-17 | HTTP vs Google libraries | Plain `HttpClient` + `System.Text.Json` |
| D-18 | How the OAuth client ships | Superseded by D-15: entered by the user and stored in Credential Manager |
| D-19 | Multiple Google accounts | Supported |
| D-20 | Default enabled calendars | Primary only |
| D-21 | Names and colours | **Google's, with no local override**; chip text black or white by contrast |
| D-22 | Filtering | Hide declined, `workingLocation`, `outOfOffice`; show `focusTime`; **birthdays kept, shown once in the morning** (details D-33) |
| D-23 | Sync cadence | 5-min poll + pre-reminder refresh + Sync now |
| D-24 | Secret store | Credential Manager via P/Invoke (client + tokens) |
| D-25 | Event cache | DPAPI-encrypted 48 h cache in `%LOCALAPPDATA%` |
| D-26 | Reset / uninstall | Reset keeps Calendar settings and credentials; uninstall runs `purge-calendar-data` |
| D-27 | Overlaps | Top item + `+N` + "Also:" row |
| D-28 | Privacy mode | Persisted; `Ctrl+Alt+Shift+B`; Join kept; menu items in the pod and tray menus |
| D-29 | Settings Modules page | Hand-built Calendar card now |
| D-30 | Providers and Safe Links | Meet, Zoom, Teams, Webex; Safe Links unwrapped only to the allowlist |
| D-31 | Installer | `installer.iss` is current (`dist/agPod-Setup.exe`); `installer-pod-new.iss` removed; keep the AppId |

| D-32 | Keep Allow/Deny stationary beside an approval | Anchor the Antigravity card while an approval is pending; the shell grows or shrinks to the right; re-centre after the approval resolves |
| D-33 | Birthday "once in the morning" specifics | First moment the user is active (input within 60 s) between 08:00 and 12:00 local; normal card for 5 min (longer while hovered); once per day, persisted; skipped if not active by noon; no toast; on by default (`ShowBirthdays`) |
| D-34 | Long-event Mini behaviour | Hover expands the Mini to the full expanded card; another eligible event takes the normal card; the Mini disappears at the event's end, with no "Just ended" |
| D-36 | When events show while in progress | Default: only "Starting now" and the last 5 minutes ("Ends in N min"), not the middle or after the end. A setting, "Show events for their whole duration", restores whole-duration display, "Just ended" and the long-event Mini |
| D-37 | When events appear before they start | At the event's earliest Google Calendar notification reminder (calendar defaults or the event's own; email reminders ignored), capped at 2 h on screen. No reminder → not shown before "Starting now". Toasts fire at each notification reminder. Look-ahead and "Remind me" settings removed |
| D-35 (partly confirmed) | Homepage and privacy-policy URLs required to publish | **Chosen and live:** agPod's GitHub Pages site on the `gh-pages` branch: `https://by-shauryaaa.github.io/pod/` and `https://by-shauryaaa.github.io/pod/privacy.html`, authorized domain `by-shauryaaa.github.io`. The setup guide shows these ready to copy. **[V, 13 October 2026]** The owner's project published to "In production" with these URLs. The console then shows a "Your app requires verification" banner; users ignore it and don't submit for review. Still open: whether Google accepts these URLs in projects owned by users who don't own the domain. If it doesn't, the guide offers Testing (weekly reconnect) or hosting your own pages. |

## 16. Assumptions to verify early (all [A] above)

1. Google Cloud console flow and wording for: project creation, enabling the Calendar API, consent screen / Google Auth Platform audience (External vs Internal), publishing status, and Desktop client creation. Also the JSON download format (`installed` key).
2. Consent-screen behaviour for a personal unverified production app (owner sees the warning but can continue; no verification needed), the Testing-status 7-day refresh-token expiry, and **whether an unverified app may list homepage and privacy-policy URLs on a domain the user doesn't own** (D-35). The requirement for those URLs before publishing is verified.
3. Availability of the granular `calendar.calendarlist.readonly` / `calendar.events.readonly` scopes, and users being able to untick scopes.
4. Events API behaviour: `singleEvents`, `timeMin` on end time, `htmlLink` host, `conferenceData` for add-ons, HTML descriptions, the primary calendar id equalling the address, `eventType=birthday` and the contacts-birthday calendar.
5. Refresh tokens being bound to the client (changing the client requires reconnecting).
6. The admin-block error shape at the loopback redirect.
7. `TcpListener` loopback: no URL ACL, no firewall prompt.
8. ICU-backed `TimeZoneInfo` IANA lookups on target Windows builds.
9. Toolkit toast button activation and relaunch for this unpackaged exe; Windows Focus/DND suppressing toasts.
10. `RegisterHotKey` continuing to work while the pod window is hidden (HWND kept).
11. Material Symbols names (`event_upcoming`, `today`, `cake`, `location_on`, `group`, `meeting_room`, globe-clock) match the screenshots; "Join Now" fits 65 DIP.
