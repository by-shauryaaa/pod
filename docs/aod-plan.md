# AOD (always-on display) — implementation plan

Scope: the AOD state and the **minis framework**, with one mini (Date & time). Minis for other mods come later and plug into the same framework. See [v1-checklist.md](v1-checklist.md) for where this sits.

## Status (2026-10-27)

Implemented: steps 1–6 and 8 (no Settings → Demo entry; the AOD page itself is the way to try it). Decisions taken where this plan left questions open:

- **Enable AOD is off by default**, so existing installs behave exactly as before until it's turned on.
- The AOD shows only when **no** card is showing (Antigravity's compact Ready card counts as a card).
- Top-centre band: the pod's centre ± max(100 DIP, half the AOD's width).
- Mini type is **Geist Medium 11** with a 13-DIP icon and 6-DIP side padding: at 12 px, "Wed, Sep 30  12:59pm" is 126 DIP and doesn't fit the 146-wide mini.
- The clock icon is Rounded `schedule` **unfilled**, to match the mockup; swap when the per-mod icon list arrives.
- The time always uses a literal colon (en-IN culture data gives "1.07pm" otherwise).
- Tray: a single click toggles the peek immediately; a double-click still opens Settings (and also shows the peek).
- The AOD also hides while a fullscreen app or presentation is in front (checked every 2 s while AOD is on).

Code: `Config/AodSettings.cs`, `Modules/Minis/`, `Controls/MiniView.cs` (MiniView + AodView), `State/AodController.cs`, `Utils/TopEdgeWatcher.cs`, `Native/FullscreenState.cs`, `MainWindow.Aod.cs`, `Views/SettingsWindow.Aod.cs`. Tests: `Tests/AodTests.cs` (default suite), `Tests/AodUiTests.cs` (`--ui-aod`).

## Terms

- **AOD**: a pod state that shows a row of minis when no module card is showing.
- **Mini**: a small, glanceable pill (icon + one short label) from one provider. Mockup: [mini-datetime.png](mockups/minis/mini-datetime.png).
- **Mini provider**: anything that can produce a mini — a mod, or a built-in like Date & time (which isn't a mod).

> Naming clash: `CardVisibility.Mini` already exists (Antigravity's compact Ready card). Rename it to `CardVisibility.Compact` in step 1 so "mini" means only the new thing.

## Behaviour

1. **When the AOD shows.** AOD enabled, trigger condition met (below), and no module card visible and the drawer closed. Today the pod hides in that case (`MainWindow.UpdateWindowVisibility`); with the AOD active it shows the AOD row instead.
2. **Cards take over.** If any card becomes visible (approval, music, download…), the AOD morphs into the cards. When cards go away again, the AOD returns (if its trigger still holds).
3. **Triggers** (Settings → AOD → Trigger):
   - **Always** — shows whenever the condition in (1) holds.
   - **Tray icon** — a single left-click on the tray icon shows the AOD; it hides again after a timeout (see Peek timing). Clicking the tray icon again while it's showing hides it.
   - **Top centre of the screen** — cursor touches the top edge within the pod's horizontal band → AOD floats down; hides after the timeout.
4. **Peek timing** (tray and top-centre triggers): stays while the pointer is over it; hides 3 s after the pointer leaves, or 5 s after appearing if the pointer never reaches it. Constants in `PodVisualSpec`.
5. **Float animation**: slides down from above the top edge with opacity 0→1, reverse to hide; same easing and duration as existing card morphs (`PodCardHost.MorphDurationMs`).
6. **Empty AOD.** If every enabled mini has nothing to show, the AOD doesn't appear (Date & time always has something, so not an issue yet).
7. **AOD disabled.** Pod behaves exactly as today.
8. **Locked session / fullscreen app**: don't show; the top-centre watcher pauses while locked (`UserActivity.SessionChanged`).

## Visual spec (from the mockup)

Shell: black, `border-radius: 23px`, padding 3 px, gap 3 px between minis, height 32 px (max 46), horizontal auto layout. With one Date & time mini the shell is 152 px wide.

Mini: white (`#FFFFFF`) pill, inner height 26 px, fully rounded; Material Symbols clock icon (Rounded, wght 400, grade 0, fill per [v1-checklist.md](v1-checklist.md) icon item) + text in black, e.g. `Fri, Oct 26 12:53pm`. Width sizes to content within the provider's declared size.

Add to `PodVisualSpec`: `AodShellHeight = 32`, `AodShellMaxHeight = 46`, `AodInset = 3`, `AodGap = 3`, `MiniHeight = 26`, `MiniCornerRadius = 13`, mini font size/icon size (match mockup).

## Settings

### Config (`PetConfig` → new `AodSettings`)

```csharp
public class AodSettings
{
    public bool Enabled { get; set; } = false;          // off by default for existing users? see open questions
    public AodTrigger Trigger { get; set; } = AodTrigger.Always;
    public Dictionary<string, bool> Minis { get; set; } = new() { ["datetime"] = true };
}
public enum AodTrigger { Always, TrayIcon, TopCentre }
```

`SettingsService` gets `Aod` + `UpdateAod(Action<AodSettings>)`, following the `UpdateCalendar` pattern. Unknown mini ids default to their provider's `DefaultEnabled`.

### Settings window — new "AOD" nav item

New `NavAod` radio button (after Modules) and page in `Views/SettingsWindow.Aod.cs`, built in code like the newer module pages (`SettingsWindow.Scrobbler.cs`):

1. **Enable AOD** switch (top).
2. **Trigger** drop-down: "Always show", "Click the tray icon", "Touch the top centre of the screen".
3. **Minis** list: one row per registered provider — icon, name, short description, switch. Date & time on by default.

Everything under the Enable switch is greyed out (`IsEnabled = false`, reduced opacity) while AOD is off. Add `"aod"` to `NavigateTo`.

## Architecture

### Minis framework (`Modules/Minis/`)

```csharp
public interface IMiniProvider
{
    string MiniId { get; }               // stable config key, e.g. "datetime"
    string MiniName { get; }             // shown in Settings
    string MiniDescription { get; }
    bool DefaultEnabled { get; }
    MiniPresentation Presentation { get; }   // Hidden when nothing to show
    event EventHandler? PresentationChanged;
    void OnMiniClicked() { }             // optional action (later: start Pomodoro, etc.)
}

public sealed record MiniPresentation(bool Visible, Geometry Icon, string Text, Color Surface)
{
    public static MiniPresentation Hidden { get; } = new(false, Geometry.Empty, "", Colors.Transparent);
}
```

- Mods add minis by implementing `IMiniProvider` alongside `IPodCardModule` (later work).
- `MiniRegistry` lists built-in providers plus any `ModuleRegistry` module implementing `IMiniProvider`, in registry order (Date & time first).
- One shared `MiniView` control renders any `MiniPresentation` — providers don't supply custom views, which keeps every mini consistent.

### Date & time mini (`Modules/Minis/DateTimeMini.cs`)

- Text `ddd, MMM d  h:mmtt` (lowercase am/pm) or 24-hour per the Windows setting; uses current culture.
- One `DispatcherTimer` aligned to the next minute boundary, then every 60 s; also refresh on `SystemEvents.TimeChanged` and resume from sleep. Timer runs only while the AOD is showing.

### AOD host (`Controls/AodView.cs` + `MainWindow.Aod.cs`)

- `AodView`: black shell + horizontal `StackPanel` of `MiniView`s; measures its width from content.
- `MainWindow` gets an `AodController` that decides `ShouldShowAod` from: settings, trigger state (peek active?), card visibility, drawer state, session lock.
- `UpdateWindowVisibility` changes from "hide when empty" to "show AOD when `ShouldShowAod`, else hide". Hit-testing (`IsPointOnPod`) includes the AOD bounds.
- Card ↔ AOD switch: cross-fade/morph using the existing render loop, so there's no second animation system.

### Triggers

- **Tray**: `TrayIconManager` currently handles only double-click (settings) and right-click (menu). Add `WM_LBUTTONUP` → `Action onClick` passed from `MainWindow`, which calls `AodController.Peek()` when the trigger is TrayIcon. (The v1 checklist's "tray click opens AOD or drawer" setting can extend this later.) Double-click must still open Settings — delay single-click handling by the system double-click time, or accept peek-then-settings.
- **Top centre**: the pod window is hidden when empty, so it can't receive mouse events. Use a `TopEdgeWatcher` polling `GetCursorPos` every 100 ms only while trigger = TopCentre, AOD enabled, AOD not showing and session unlocked. Hit = cursor y within 2 px of the monitor's top and x within the pod's band (pod centre ± 100 px) on the pod's monitor. Cheaper and safer than a global mouse hook, and doesn't block clicks the way an invisible hot-zone window would.

## Steps

1. Rename `CardVisibility.Mini` → `Compact`. Add `AodSettings`, `AodTrigger`, `SettingsService.Aod`.
2. Minis framework: `IMiniProvider`, `MiniPresentation`, `MiniRegistry`, `MiniView`.
3. `DateTimeMini`.
4. `AodView` + `AodController` + `MainWindow` integration with the **Always** trigger.
5. Tray trigger, then top-centre trigger (`TopEdgeWatcher`), with peek timing and float animation.
6. Settings → AOD page (enable, trigger, minis list with greying).
7. Demo entry in Settings → Demo to show the AOD without waiting for idle.
8. Tests (below); README section.

## Tests (`Tests/AodTests.cs`, `Tests/AodUiTests.cs`)

- Settings round-trip, defaults, unknown mini ids.
- `ShouldShowAod` truth table: enabled/disabled × trigger × cards visible × drawer open × locked × peek active.
- Peek timeout (inject a clock) and re-trigger while showing.
- `TopEdgeWatcher` hit test across monitors and DPI scales (fix in f688d0a: scaling above 100 %).
- Date & time formatting (12/24 h, cultures) and minute-boundary scheduling.
- UI: AOD shell is 152×32 with the Date & time mini; Settings controls disabled while AOD off.

## Out of scope (later)

Minis for other mods, mini click actions, minis in the app drawer, transparency slider, burn-in drift, tray-click setting (AOD vs drawer), max-mini cap and ordering by drag.

## Open questions

- Default for **Enable AOD**: off (matches today's behaviour for existing users) or on for new installs?
- Should the AOD also show while Antigravity's compact Ready card is the only thing visible, or only when nothing is?
- Top-centre band width: the pod's own width, or a fixed ±100 px?
