# Pomodoro module: implementation plan

14 October 2026. Planning only; no code has been written. Sources:
- `main` at `2fb2d2d`, plus the **uncommitted** module-launcher work ("All modules" drawer: [module-launcher-implementation-plan.md](module-launcher-implementation-plan.md))
- [generic-pod-visual-spec.md](generic-pod-visual-spec.md)
- the owner's sketch, with three frames: idle normal, running normal, and idle expanded
- the owner's answers given on 14 October 2026

**Legend**
- **[V]**: verified in the repo.
- **[A]**: an assumption to check during implementation.
- **[P-nn]**: a decision. §11 lists the decided ones and the ones still open.

**Implementation status (14 October 2026):** implemented on `main`, behind the Pomodoro switch (off by default). The open decisions P-01 to P-11 use their recommendations.
- **Code:**
  - `Modules/Pomodoro/` (`PomodoroEngine`, `PomodoroStateStore`, `PomodoroModule`)
  - `Config/PomodoroSettings.cs`
  - `Controls/PomodoroCardView.xaml`
  - `Views/SettingsWindow.Pomodoro.cs`
  - generic module toasts in `Notifications/ToastNotificationService.cs` (Calendar now uses them too)
  - new Material Symbols glyphs
- **Tests:**
  - `PomodoroTests` in the default run: engine, settings steps, store, and a module run with toasts, persistence, catch-up, stop, disable and demo.
  - `--ui-pomodoro`: geometry, fill, lines, locking, and starting from the All modules drawer. Previews are in `obj/pomodoro-*.png`.
  - `--settings-preview` also renders the Pomodoro and Modules pages.
- **Deviations from the text below:**
  - Stepper fields are 44 DIP wide (84 body − two 16 DIP glyph targets − 4 DIP margins), not about 52.
  - In the expanded card the fill covers only the top 40 DIP row, so the steppers stay on white.
  - The time size is fitted at runtime to whole device pixels (at least 14 DIP).

---

## 1. Summary

A focus timer in the shared pod, at width **S (100 DIP)**:
- Play/pause button, remaining time (`25:00`), and one line per cycle with the current cycle drawn thicker.
- While a period runs, the card fills from the left with a colour that drains with the remaining time: **red for focus, green for break**.
- Hover expands the card to **Focus / Break / Repeat** steppers. They're editable only when the timer is idle.

Pomodoro follows the same two surfaces as the other modules:
- **Pod (automatic):** the card shows while a session is in progress (running, paused, or waiting for you to start the next focus). That's the module being "active".
- **All modules drawer (manual):** when idle, the module is reached from the drawer, which already lists every enabled module. The idle view offers Play and the steppers.

**Width note:** the sketch frames are labelled "Normal M", but their proportions match S. The 354 × 150 frame scales to about 108 × 46, which is the S shell (106 × 46). The plan uses S as instructed.

## 2. What exists in the repo

| # | Finding | Evidence |
|---|---|---|
| R1 | Cards are modules implementing `IPodCardModule` (Hidden/Mini/Normal/Expanded, content view, hover, click). The shell lays them out left to right in registry order, with 3 DIP gaps. | [V] `Modules/PodCardModule.cs`, `Controls/PodCardHost.cs`, `MainWindow.xaml.cs` |
| R2 | The S preset exists: card 100 × 40, shell 106 × 46; the normal text column is 52 wide (from x = 40); the expanded body is 84 wide. | [V] `Controls/PodVisualSpec.cs`, generic spec |
| R3 | The drawer lists enabled card modules and opens an access view through `IPodModuleAccess` (`LauncherIcon`, `LauncherColor`, `CreateAccessView`, `ApplyAccessContent(view, expanded)`). Nothing is special-cased for Pomodoro, and the launcher plan expects it to implement this contract. | [V, uncommitted] `Modules/PodModuleAccess.cs`, `Controls/PodLauncherView.cs` |
| R4 | `IModuleLifecycle` (`Start`/`Stop`) is called when the pod window loads and closes. | [V] `MainWindow.xaml.cs` |
| R5 | Settings use `AppConfigData` with nested module objects (see `Calendar`) and `SettingsService.UpdateCalendar`. The Modules page has hand-built cards with toggle + ⚙ → module page. | [V] `Config/*`, `Views/SettingsWindow*` |
| R6 | Toasts: `ToastNotificationService` has Antigravity helpers plus a calendar-specific `ShowCalendarReminder` and activation event. There's no generic per-module toast API yet. | [V] `Notifications/ToastNotificationService.cs` |
| R7 | Material Symbols geometries live in `Controls/MaterialSymbols.cs` (Apache-2.0, licence already shipped). | [V] |
| R8 | Test harness: the default suite plus UI modes (`--ui-host`, `--ui-calendar`, the launcher's `--ui-launcher`), with a temporary config. | [V] `Tests/*` |

**Prerequisite:** commit the launcher work first. Pomodoro's idle access depends on it.

## 3. Behaviour

### 3.1 States

| State | Pod card (automatic) | Play button | Time shown | Fill | Cycle lines |
|---|---|---|---|---|---|
| **Idle** | Hidden; reached from the drawer | ▶ | Focus length (`25:00`) | none | all thin; line 1 thick |
| **Focus running** | Normal (hover → Expanded) | ❚❚ | remaining, per second | **red**, width = remaining ÷ focus length | current cycle thick |
| **Focus paused** | Normal | ▶ | frozen | red, frozen [P-05] | current cycle thick |
| **Break running** | Normal | ❚❚ | remaining | **green**, width = remaining ÷ break length | current cycle thick |
| **Break paused** | Normal | ▶ | frozen | green, frozen | current cycle thick |
| **Waiting for next focus** (default after a break) | Normal | ▶ | next focus length | none | next cycle thick |
| **Session done** | Card closes; idle again (toast "Session complete") | — | — | — | — |

The fill drains with the remaining time. That's how the sketch reads: at 16:12 of 25:00, 65% remains, and the red covers about 65% of the card [P-02].

### 3.2 Sequence (from the owner's answers)

1. **Play from Idle:** focus 1 starts.
2. **Focus ends:** the break starts **automatically**, with a toast "Break time".
3. **Break ends:**
   - **Default:** *Waiting for next focus*, with a toast "Break's over" and a **Start focus** button.
   - With **"Auto-start next focus after a break"** on, the next focus starts immediately.
4. **Last focus ends:**
   - **Default:** the session is done.
   - With **"Break after the last focus"** on, a final break runs, and then the session is done.

`Repeat = 3` means three focus periods.

### 3.3 Interaction

- **Play/Pause button** (24 px circle, black, white glyph): starts, pauses or resumes. It's a real button, so it never starts a pod drag.
- **Hover:** expands to the stepper view after the shared 180/300 ms delays. The expanded card keeps the same top row (button, time, lines), as in the sketch.
- **Steppers** (Focus, Break, Repeat; `−` field `+`): change the saved defaults, which take effect from the next session.
  - They're **locked while a session is in progress** (running, paused or waiting): `−`/`+` are disabled and the fields read-only.
  - The expanded card then adds a **Stop** button, which ends the session and returns to Idle immediately [P-07].
- **Card background click:** does nothing (no pin) [P-08].
- **From the drawer:** opening Pomodoro shows the Idle normal view, and hover reveals the steppers. Pressing Play starts a session: the module becomes active, its pod card appears, and the drawer's existing dismissal rules apply.

### 3.4 Steppers [P-03]

| Setting | Default | Range | Step | Field format |
|---|---|---|---|---|
| Focus | 25 min | 5–90 min | 5 min (1 min below 10) | `25:00` |
| Break | 5 min | 1–30 min | 1 min | `05:00` |
| Repeat | 3 | 1–8 | 1 | `3` |

Holding a stepper repeats it after 400 ms. The cycle lines stay legible up to 8: at 52 DIP wide with 2 DIP gaps, each line is at least 4.75 DIP.

### 3.5 Notifications

Notifications are on by default, and respect the global toasts and Do-not-disturb settings plus a module toggle.
- **Focus ends:** "Break time · Pod" — "Focus 1 of 3 done. 5-minute break."
- **Break ends while waiting:** "Break's over · Pod" — "Ready for focus 2 of 3", with a **Start focus** button that starts it.
- **Session done:** "Session complete · Pod" — "3 focus sessions done."

These use the Windows notification sound [A]. There's no in-app sound in v1 [P-09].

## 4. Visual specification (S = 100, generic tokens unless noted)

**Card surface: white `#FFFFFF`**, as in the sketch [P-01]. Antigravity and Calendar use `#EDEDED`.

**Normal (100 × 40):**
- **Padding** 8/5. **Button:** a 24 px black circle at (8, 8), with a white Material Symbols `play_arrow`/`pause` glyph about 12 px [A: glyph names].
- **Time:** from x = 40, 52 wide, Geist SemiBold. The size is the largest that fits `88:88` in 52 DIP. That's about 17 DIP [A: measure], deliberately larger than the generic 12 title, per the sketch [P-04].
  - The digits must be tabular so the text doesn't shift each second. Use OpenType tabular figures if Geist supports them in WPF [A]; otherwise use fixed-width cells per character.
- **Cycle lines:** under the time, spanning the 52 DIP text column. There are `Repeat` segments with a 2 DIP gap and round caps. The current cycle is 3.5 DIP thick; the others are 2 DIP, all black.
- **Fill:** a layer behind the content, left-anchored, with `width = 100 × remaining fraction`. It's clipped to the card's rounded shape, so its left corners follow the card's radius-20 corners and its right edge is square, as in the sketch.
  - Focus red `#FF6B6B` (sampled from the sketch) [A: exact value]. Break green `#5BD08A` [P-06].
  - Black text stays readable on both: contrast is at least 7:1 on the red and at least 10:1 on the green [A: verify].
- **Updates:** once per second the text and fill width update in place. There's no card morph. A state change (start, pause, phase switch) cross-fades as usual.

**Expanded (100 × measured height):**
- **Top row:** identical to Normal.
- **Three stepper blocks**, each a centred label (Geist SemiBold 12) and then the row `−` (12 px glyph) · field · `+`.
  - The field is an outlined pill: 1 DIP black stroke, height 16, about 52 wide, Geist SemiBold 12, centred.
  - Glyphs `remove`/`add` [A: Material Symbols names] sit in 16 × 16 hit targets.
  - Gaps: 6 between blocks, 2 between label and row.
- **Stop button:** only while a session is in progress. Secondary style, full body width (84 × 24), after the steppers.
- **Padding** 8/5/8. The expected height is about 150, or about 180 with Stop. This deviates from the generic expanded header (26 high, two subtitle lines), because the sketch keeps the normal top row [P-04].

**Drawer mini:** the `timer` glyph [A] on white.

## 5. Architecture

```
ModuleRegistry ─► PomodoroModule : IPodCardModule, IPodModuleAccess, IModuleLifecycle
                       │ Presentation (Hidden when Idle; Normal/Expanded otherwise)
                       │ CreateContentView / CreateAccessView → PomodoroCardView (one control, two hosts)
                       ├─ PomodoroEngine (pure state machine, injected clock)
                       ├─ PomodoroStateStore (%LOCALAPPDATA%\agPod\pomodoro.json)
                       └─ ToastNotificationService.ShowModuleToast (generalised)
Config/PomodoroSettings (in config.json) ─ Settings → Modules → Pomodoro page
```

### 5.1 `PomodoroEngine` (pure, fully unit-tested)
- **State record:** `Phase` ∈ {Idle, Focus, Break, AwaitingFocus}; `Cycle` (1..Repeat); `Running`; `PhaseEndsUtc` (when running) or `Remaining` (when paused or awaiting); plus a snapshot of the session's Focus/Break/Repeat, taken at Play so that edits never affect a session in progress.
- **Operations:** `Start`, `Pause`, `Resume`, `Stop`, `StartNextFocus`, and `Advance(now)`. `Advance` returns the new state, the transitions crossed (for toasts), and the next instant something changes.
- **Time:** wall-clock based (UTC instants), not a counting timer. After sleep or a restart, `Advance` catches up across every boundary that passed.
  - The catch-up stops at *AwaitingFocus* unless auto-start is on, and only the latest transition gets a toast [P-10].
  - A long sleep with auto-start on can finish the whole session. It then shows the "Session complete" toast once.

### 5.2 `PomodoroModule`
- **Presentation:** `Hidden` when Idle (inactive), `Normal` when active, `Expanded` while hovered. `CardColor` is white. `ContentKey` = phase + running + cycle + hover, so the per-second ticks never cross-fade. `HoldsPointerCriticalUi` = false.
- **Ticks:** a `DispatcherTimer` aligned to the next whole second of remaining time, running only while a phase runs. It's stopped when idle, paused or awaiting, so there's no idle cost.
- **Access (drawer):** the same `PomodoroCardView`, given the current state. It's usually Idle; if a session is active, it mirrors the pod card.
- **Lifecycle:**
  - `Start` loads the persisted state and calls `Advance(now)`.
  - `Stop` persists the state.
  - Disabling the module in Settings stops any session (after a confirmation in Settings if one is running) and hides the card.
- **Persistence:** the state is saved on every transition and pause to `pomodoro.json` (not secret, so no encryption), written atomically. Corrupt → Idle.

### 5.3 `PomodoroCardView`
- One `UserControl` with the top row (button, time, lines), the fill layer and an expanded stepper panel.
- It raises `PlayPausePressed`, `StopPressed` and `StepRequested(field, ±1)`. The module applies them through `SettingsService.UpdatePomodoro`, or ignores them while locked.
- Text measurement chooses the digit size once per DPI and font, and caches it.

### 5.4 Settings
- **Stored:** `AppConfigData.Pomodoro`:
  - `Enabled` (default false)
  - `FocusMinutes` 25, `BreakMinutes` 5, `Repeat` 3
  - `AutoStartFocusAfterBreak` false
  - `BreakAfterLastFocus` false
  - `NotificationsEnabled` true

  `SettingsService` gets `PomodoroEnabled` and `UpdatePomodoro(...)`. Reset to defaults keeps the user's values [P-11].
- **Modules page:** a "Pomodoro" card with a toggle and ⚙, linking to the **Pomodoro module page**, which has:
  - an enable toggle
  - Focus / Break / Repeat combos (the same values as the card steppers, kept in sync)
  - "Auto-start next focus after a break"
  - "Break after the last focus"
  - "Notifications"
  - a status line ("Focus 2 of 3 · 12:40 left")
- **Demo page:** Idle, Focus running, Focus paused, Break running, Waiting for next focus, Expanded idle, Expanded locked.

### 5.5 Notifications
Generalise the toast service (the second module that needs it):
- `ShowModuleToast(module, key, title, body, buttons, expires)` and `RemoveModuleToast`, with activation routed by the `module` argument. A buffered activation (app launched by the toast) is delivered when the module subscribes.
- Calendar moves onto the same API with unchanged behaviour.
- Pomodoro's **Start focus** button calls `StartNextFocus` only if the state is still `AwaitingFocus` for that cycle. Otherwise it's ignored as stale.

## 6. Layout with other modules

- **Registry order:** Antigravity, Calendar, Pomodoro.
- **Shell widths:** Pomodoro alone 106. With Antigravity's Mini, 40 + 3 + 100 + 6 = 149. With everything at normal width, 200 + 150 + 100 + 2 × 3 + 6 = 462.
- **Window width:** the host window width already derives from the sum of all card presets, so no host change is needed [V]. The launcher's drawer width grows by one mini.
- **Approval anchoring:** an approval keeps Antigravity still. Pomodoro appearing or disappearing grows the shell to the right (the existing rule).

## 7. Edge cases

| Case | Behaviour |
|---|---|
| App closed mid-focus | On restart, catch up on the wall clock (§5.1). If the focus ended while closed, the break is already running, or finished. |
| PC asleep | Same as above. One toast for the latest transition. |
| Clock or time-zone change | Phase ends are UTC instants; a zone change has no effect. A manual clock change is treated like elapsed time. |
| Settings changed mid-session | Locked in the card. The Settings page combos are also disabled, with the note "Applies to your next session". |
| Module disabled mid-session | Settings asks "Stop the running Pomodoro?" Yes → stop and hide. No → stay enabled. |
| Repeat lowered below the current cycle | Not possible: locked mid-session. |
| Privacy mode | Not applicable: no personal data. |
| Drawer open while a session starts | The card appears in the pod. The drawer view mirrors the state and closes on the drawer's normal dismissal. |
| Approval arrives while Pomodoro is expanded | Both stay visible. Antigravity stays still (existing rule). |

## 8. Testing

- **Engine** (default suite, fake clock):
  - every transition in §3.2 with both setting combinations
  - pause/resume arithmetic and stop
  - the catch-up across 0, 1 and many boundaries, including a long sleep with auto-start
  - only the latest transition toasting
  - the snapshot isolating settings edits
  - the second-aligned next-tick computation
- **Module:**
  - persistence round trip and a corrupt file
  - Presentation Hidden ↔ Normal
  - locked steppers
  - stale toast-activation rejection
  - drawer access content while idle and while active
- **UI** (`--ui-pomodoro`, previews in `obj/pomodoro-*.png`):
  - card 100 × 40
  - shell widths beside the other modules
  - `88:88` fits the 52 DIP column at 100/125/150% DPI
  - line count = Repeat, with the current line thicker
  - fill width at 65% remaining is 65 DIP
  - the expanded card shows three stepper blocks and fits inside the card
  - Stop shows only while active
  - steppers disabled while active
- **Manual:**
  - a full 1-minute/1-minute/Repeat 2 session with both toggles
  - sleep during a focus
  - toast **Start focus** while agPod is open and while it's closed
  - drawer → Play

## 9. Milestones (each behind the module toggle, default off)

| M | Scope | Exit |
|---|---|---|
| P0 | Commit the launcher work; generalise the toast service (Calendar unchanged) | Existing suites pass |
| P1 | `PomodoroEngine` + settings + state store | Engine tests |
| P2 | `PomodoroCardView` (normal, fill, lines, expanded steppers) + module presentation + drawer access | UI geometry tests + previews |
| P3 | Notifications, Settings page, Demo states, persistence across restart and sleep | Module tests + manual session |
| P4 | Docs (README, this plan's status), licence note for the new glyphs (already Apache-covered) | Full suite |

## 10. Risks

| Risk | Mitigation |
|---|---|
| A 17 DIP time doesn't fit 52 DIP at some DPIs or fonts | Measure-and-fit with a floor of 14 DIP; test at 100/125/150% |
| Geist lacks tabular figures in WPF, so digits jitter each second | Fixed-width character cells |
| Toast fatigue | Three toasts per cycle at most; module toggle; respects DND |
| The fill's rounded clipping misaligns during morphs | Clip geometry recomputed on size change; covered by previews |
| Sleep catch-up surprises (session "finished" while away) | Single summary toast; Idle card |

## 11. Decision register

### Decided by the owner (14 October 2026)

| ID | Decision | Outcome |
|---|---|---|
| — | Width | S = 100 |
| — | Cycle lines | One per Repeat; the current cycle is thicker |
| — | After a break | Default: wait for Play. Setting: auto-start the next focus |
| — | After a focus | The break starts automatically |
| — | Break look | Green fill (focus is red) |
| — | Last focus | Default: no break, session done. Setting: break after the last focus |
| — | Editing while running | Steppers locked while a session is in progress |

### Open (recommendations used until answered)

| ID | Decision | Recommendation |
|---|---|---|
| P-01 | Card surface | White, as in the sketch (others use `#EDEDED`) |
| P-02 | What the fill shows | Remaining time (drains), matching 16:12 ≈ 65% in the sketch |
| P-03 | Stepper ranges | Focus 5–90 (5-min steps, 1-min below 10); Break 1–30; Repeat 1–8 |
| P-04 | Time size and expanded header | Larger digits (~17 DIP, fit to 52 DIP) and the normal top row reused in Expanded, both deviating from the generic tokens as the sketch shows |
| P-05 | Paused look | Fill and time frozen, ▶ shown; no blinking |
| P-06 | Break green | `#5BD08A` |
| P-07 | Ending a session early | A Stop button in the expanded card (only while active), no confirmation |
| P-08 | Card background click | No action |
| P-09 | Sound | Windows notification sound only; no in-app sound in v1 |
| P-10 | Catch-up after sleep or restart | Wall-clock catch-up; one toast for the latest transition |
| P-11 | Reset to defaults | Keeps Pomodoro values (as Calendar does) |
