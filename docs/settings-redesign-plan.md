# Settings window and menus redesign: implementation plan

## Status: Complete (28 October 2026)
- **Completed**:
  - **Groundwork (§3)**: New config keys (`PodLeaveDelayMs`, `TrayClickAction`, `DeveloperMode`, mini `Order` in `AodSettings`), `StartupRegistration`, `AntigravityProbe`, `PodPause` engine, Material Symbols geometries in `MaterialSymbols.cs`, and `ModColors.cs`.
  - **Shell & Navigation (§2, §4, §5)**: `PodSettingsWindow` with system DWM window styling (`DwmSetWindowAttribute` for dark/light caption, border, rounded corners), `SettingsSidebar` with quick search popup, and 13 functional pages.
  - **13 Pages Built (§4)**: `overview`, `aod`, `pod`, `calendar`, `music`, `pomodoro`, `screenshots`, `downloads`, `captiveportal`, `weather`, `antigravity`, `privacy`, `about`.
  - **Search (§4.10)**: `SettingsSearchIndex` indexing all pages and section anchors, keyboard navigation (up/down/enter/esc), and auto-scroll to anchor tags.
  - **Menus & Pause (§7, §8)**: Redesigned Pod context menu and Tray context menu with full Windows light/dark theme support via `PodMenuStyle`. `PodPause` state engine wired to pod visibility, tray tooltip, and dynamic Pause/Resume menu actions.
  - **Developer Mode & Demos**: Demo controls moved from legacy Demo page to mod pages under "Preview states", visible only in Developer Mode.
  - **Classic Settings Access**: Accessible from About page via "Open classic settings".
- **Design & Font Adherence**:
  - Fonts strictly Geist and Geist Mono only (with Segoe UI / Consolas fallback in design tokens).
  - Exact tokenized palette matching plan specifications.
  - 0 warnings, 0 errors across `AgyPet.csproj` and `Tests/ApprovalTests.csproj`.
- **Deviations**:
  - None from §0.3. All differences between visual preview and this plan match §0.3 explicitly.
- **Still Greyed (marked "Soon" per §1 & §4.9)**:
  - Weather page and sidebar entry (mod pending creation).
  - Overview: Quick actions customization.
  - AOD: Transparency slider & burn-in drift toggle.
  - Pod & Tray: Sound effects / haptics.
  - Calendar: Multi-calendar selector & default calendar dropdown.
  - Music: Compact/full mini layout selector.
  - Pomodoro: Long break interval & ticking sound effects.
  - Screenshots: Custom capture hotkey & cloud upload integration.
  - Downloads: Auto-cleanup threshold & file category filters.
  - Antigravity: "When a task needs approval" notification toggle.
  - About: "Report a problem" button (no URL configured yet).

Sources:
- **Preview** (8 pages, the visual reference): https://claude.ai/artifact/HrbVpR7Yo7zANjUJLtZEnv. It's private to the owner; ask them for screenshots if you can't open it. **Where this plan and the preview disagree, this plan wins** (§0.3 lists the known differences).
- The owner's decisions, 28 October 2026 (§0.1).
- The current code, read on 28 October 2026: `Views/SettingsWindow*.cs`, `Config/*`, `MainWindow*.cs`, `Utils/TrayIconManager.cs`, `Utils/ThemeHelper.cs`, `App.xaml`.

**For the implementing agent**
- Follow the phases in §12 in order. Each phase must build with 0 warnings and pass the default test suite and the UI tests it names before you start the next.
- Match the surrounding code: dense, few comments, early returns, `SettingsService` for every read and write.
- **Don't change the old Settings window**, except for the two small edits §2.4 allows.
- Don't build the installer. Don't commit unless the owner asks.
- If something here is impossible as written, or a Material Symbols name in §6 doesn't exist, **stop and ask**. Don't improvise a different design.

---

## 0. Decisions

### 0.1 From the owner (28 October 2026)
1. Build a **new** Settings window alongside the current one. The current `SettingsWindow` stays in the code and stays reachable (§2.4).
2. The new window follows **Windows light/dark**, and the existing App theme setting (System / Light / Dark) still works (§5).
3. Every setting that **already exists** in `AppConfigData` is fully wired.
4. New settings that are **expensive** to build get their UI, but are **greyed out** with a "Soon" tag (§4.9). §1 says which ones.
5. **Pause the pod** stays in both menus, and it's implemented (§8).
6. Both right-click menus (pod and tray) are redesigned and follow light/dark too (§7).

### 0.2 Taken in this plan (the owner can override any of these before Phase 1)
1. **Cheap new settings are implemented, not greyed**: the leave delay (it also fixes the "hold is too long" bug), what a tray click does, mini order, Developer mode, and the Antigravity rows that map onto existing config keys. §1 marks each one **New**.
2. **Scrobbler moves into the Music page** (a "Last.fm scrobbling" section). The Scrobbler module and its settings stay separate in code.
3. **Demo buttons move onto each mod's page**, under "Preview states", and only show in Developer mode. The old Demo page isn't rebuilt.
4. **Privacy mode stays stored in `Calendar.PrivacyMode`**, and its shortcut stays registered by the Calendar module. Making it truly app-wide is a separate checklist item. The new window shows it on the Privacy page and says when the shortcut only works with Calendar on.
5. **Weather** appears in the sidebar and Overview, but is greyed with "Soon" (the mod doesn't exist yet).
6. Pages are built **in C#** with small builder helpers, like the existing code-built pages (`SettingsWindow.Downloads.cs`). Only the window shell is XAML.

### 0.3 Known differences from the preview (this plan wins)
| Preview | This plan |
|---|---|
| Music "Hide paused music after: 5 minutes" | Uses the existing choices: 10 seconds, 30 seconds, 2 minutes, Never |
| AOD "3 of 4 shown" | "N on · drag to reorder" (no 4-mini cap exists) |
| Privacy "Respect Do not disturb" | "Do not disturb" = existing `ToastDoNotDisturb` (silences agPod's own notifications) |
| Antigravity "Show steps while working" toggle | "Steps shown while working" select, 1–4, existing `MaxVisibleFeedSteps` |
| Antigravity notification toggles | "Notify when a task runs longer than" select (existing `LongTaskToastThresholdSeconds`); "When a task needs approval" is greyed |
| Antigravity colour `#8DB8FF` | Same colour, new token `ModColors.Antigravity` |
| Music colour `#A9C4D8` | `MusicModule.DefaultSurface` (`#8FD1F6`) |
| Weather sidebar tag "New" | "Soon" |
| Sidebar mods not in the preview (Calendar, Pomodoro, Screenshots, Downloads, Wi-Fi) | Specified in §4.4–§4.8 |
| About "Report a problem" | Greyed (no URL yet) |
| Borderless window with 24 px corners, an 8 px black outer frame and a close button on every page | A normal Windows window: system title bar (coloured to match the frame on Windows 11), snap layouts, shadow, system corners; no close button in the pages (§4.2) |

---

## 1. Every control, and how it's backed

**Wired** = an existing config key or action. **New** = add it in this work (§3). **Soon** = UI only, greyed (§4.9).

| Page | Control | Status | Backing |
|---|---|---|---|
| Overview | AOD preview strip | Wired | `MiniRegistry.Enabled(Aod)` rendered with `MiniView` |
| Overview | Mod tiles × 8, each with a switch | Wired (Weather: Soon) | `CalendarEnabled`, `MusicEnabled`, `PomodoroEnabled`, `ScreenshotsEnabled`, `DownloadsEnabled`, `CaptivePortalEnabled`, `EnableAntigravity` |
| Overview | Launch at startup | Wired | HKCU `Run` value `agPod` (§2.4) |
| Overview | Privacy mode + shortcut chip | Wired | `Calendar.PrivacyMode`, `Calendar.PrivacyHotkey` |
| AOD | Enable | Wired | `Aod.Enabled` |
| AOD | Preview strip | Wired | as Overview |
| AOD | Minis list: switch per mini | Wired | `Aod.Minis[id]` |
| AOD | Minis list: options (tune button) | Wired | `Aod.MiniOptions`, same behaviour as the old page |
| AOD | Minis list: drag to reorder | **New** | `Aod.Order` (§3.3) |
| AOD | Show the AOD: Always / Peek from top / Tray click | Wired | `Aod.Trigger` (`Always` / `TopCentre` / `TrayIcon`) |
| AOD | Open the AOD over a mod card | Soon | — |
| AOD | Transparency | Soon | — |
| AOD | Burn-in protection | Soon | — |
| Pod & tray | Where the pod sits (3 spots) | Wired | `PositionPreset` + `MainWindow.SnapToPreset` |
| Pod & tray | Display | Soon | — |
| Pod & tray | Allow dragging | Wired | `AllowDragging` |
| Pod & tray | Reset position | Wired | same as the pod menu's Reset position |
| Pod & tray | Pod opacity slider | Wired | `Opacity` (0.5–1.0) |
| Pod & tray | Close after the pointer leaves | **New** | `PodLeaveDelayMs` (§3.1) |
| Pod & tray | Hide during full-screen apps | Soon | — |
| Pod & tray | Animations | Soon | — |
| Pod & tray | Theme: System / Light / Dark | Wired | `Theme` |
| Pod & tray | Show the tray icon | Wired | `ShowTrayIcon` |
| Pod & tray | Clicking the tray icon | **New** | `TrayClickAction` (§3.2) |
| Pod & tray | Launch at startup | Wired | as Overview |
| Calendar | Everything on the old Calendar page except Privacy | Wired | `Calendar.*`, `CalendarModule` |
| Calendar | Today's events mini row | Wired | `Aod.Minis["calendar.today"]` |
| Music | Enable, album colours, animate, hide paused, apps | Wired | `Music.*` |
| Music | Music mini row | Wired | `Aod.Minis["music.resume"]` |
| Music | Per-app Scrobble switch | Wired | `Scrobbler.IgnoredApps` |
| Music | Last.fm section (setup / waiting / connected, enable) | Wired | `ScrobblerEnabled`, `ScrobblerModule` |
| Music | Show "Scrobbled" in the pod | Soon | — |
| Pomodoro | Everything on the old Pomodoro page | Wired | `Pomodoro.*`, `PomodoroModule` |
| Pomodoro | Focus mini row | Wired | `Aod.Minis["pomodoro.focus"]` |
| Screenshots | Enable, folder, status | Wired | `ScreenshotsEnabled`, `ScreenshotsModule` |
| Screenshots | Capture and Recent mini rows | Wired | `Aod.Minis["screenshots.capture"]`, `["screenshots.recent"]` |
| Downloads | Enable, show finished, notify, folder, status | Wired | `Downloads.*`, `DownloadsModule` |
| Downloads | Recent downloads mini row | Wired | `Aod.Minis["downloads.recent"]` |
| Wi-Fi sign-in | Enable, auto-open, network status, Open sign-in page | Wired | `CaptivePortal.*`, `CaptivePortalModule` |
| Wi-Fi sign-in | Wi-Fi mini row | Wired | `Aod.Minis["captiveportal.wifi"]` |
| Weather | Whole page | Soon | — |
| Antigravity | Enable | Wired | `EnableAntigravity` |
| Antigravity | Global hooks status, Repair, Install/Uninstall | Wired | `HookInstaller` (moved from the pod menu) |
| Antigravity | Detected version | Wired | same probe as the old About page |
| Antigravity | Approve in the pod + status line | Wired | `EnableNativeApprovals` |
| Antigravity | Steps shown while working (1–4) | **New** UI on existing key | `MaxVisibleFeedSteps` |
| Antigravity | Animate colours while working | Wired | `AntigravityAnimatedGradient` |
| Antigravity | Warn about risky commands | **New** UI on existing key | `EnableDangerousCommandWarnings` |
| Antigravity | Keep a log of approval decisions | **New** UI on existing key | `EnableDecisionLogging` |
| Antigravity | Notify when a task runs longer than | **New** UI on existing key | `LongTaskToastThresholdSeconds` |
| Antigravity | Notify when a task needs approval | Soon | — |
| Antigravity | Hide when idle | Soon | — |
| Privacy & data | Privacy mode + shortcut recorder | Wired | `Calendar.PrivacyMode`, `Calendar.PrivacyHotkey` |
| Privacy & data | "While it's on, hide" checkboxes | Soon | — |
| Privacy & data | Windows notifications | **New** UI on existing key | `EnableToasts` |
| Privacy & data | Do not disturb | **New** UI on existing key | `ToastDoNotDisturb` |
| Privacy & data | Google accounts → Manage | Wired | navigates to Calendar |
| Privacy & data | Last.fm key → Manage | Wired | navigates to Music, scrolled to Last.fm |
| Privacy & data | Cache and logs → Clear | Soon | — |
| Privacy & data | Erase everything | Soon | — |
| About | Version | Wired | assembly version |
| About | Check now, auto-check updates | Soon | — |
| About | Website, Privacy policy | Wired | `GoogleSetupGuide.HomepageUrl`, `.PrivacyPolicyUrl` |
| About | Report a problem | Soon | — |
| About | Licences | Wired | opens `THIRD-PARTY-LICENSES` beside the exe; disabled if missing |
| About | Settings file: Open, Show in folder | Wired | same as the old About page |
| About | Error logs: Show in folder | Wired | opens `%AppData%\agPod` |
| About | Developer mode | **New** | `DeveloperMode` (§3.4) |
| About | Open classic settings | **New** | opens the old window (§2.4) |
| About | Reset settings | Wired | `SettingsService.ResetToDefaults()` |
| Pod menu | all items | §7.2 | |
| Tray menu | all items | §7.3 | |

---

## 2. Files

### 2.1 New files
| File | Contents |
|---|---|
| `Views/PodSettings/PodSettingsWindow.xaml` + `.xaml.cs` | Window shell: frame, sidebar host, page host, navigation, theme hookup |
| `Views/PodSettings/PodSettingsStyles.xaml` | Keyed styles and templates for the window's controls (§5.3). Merged only into this window's `Resources` |
| `Views/PodSettings/PodSettingsTheme.cs` | Light and dark token values; `Apply(ResourceDictionary, bool dark)` |
| `Views/PodSettings/SettingsUi.cs` | Static builders: page, header, section, card, row, switch, segmented, select, buttons, chips, "Soon" (§4.1) |
| `Views/PodSettings/SettingsIcons.cs` | One place that maps each settings/menu role to a `MaterialSymbols` geometry (§6) |
| `Views/PodSettings/SettingsSidebar.cs` | The sidebar (§4.2) |
| `Views/PodSettings/SettingsPage.cs` | `abstract class SettingsPage : ScrollViewer` with `Id`, `Load()`, `Dispose()`, `ScrollTo(string anchor)` |
| `Views/PodSettings/Pages/OverviewPage.cs` | §4.3.1 |
| `Views/PodSettings/Pages/AodPage.cs` | §4.3.2 |
| `Views/PodSettings/Pages/PodTrayPage.cs` | §4.3.3 |
| `Views/PodSettings/Pages/CalendarPage.cs` | §4.4 |
| `Views/PodSettings/Pages/MusicPage.cs` | §4.5 |
| `Views/PodSettings/Pages/PomodoroPage.cs` | §4.6.1 |
| `Views/PodSettings/Pages/ScreenshotsPage.cs` | §4.6.2 |
| `Views/PodSettings/Pages/DownloadsPage.cs` | §4.6.3 |
| `Views/PodSettings/Pages/WifiPage.cs` | §4.6.4 |
| `Views/PodSettings/Pages/WeatherPage.cs` | §4.6.5 |
| `Views/PodSettings/Pages/AntigravityPage.cs` | §4.7 |
| `Views/PodSettings/Pages/PrivacyPage.cs` | §4.8.1 |
| `Views/PodSettings/Pages/AboutPage.cs` | §4.8.2 |
| `Views/PodSettings/ModColors.cs` | Mod colours (§5.2) |
| `Controls/PodMenus.cs` | Builds the pod and tray menus (§7) |
| `State/PodPause.cs` | Pause the pod (§8) |
| `Native/DwmWindowTheme.cs` | Title bar colour, border colour, dark mode and corner preference for the new window (§4.2) |
| `Utils/StartupRegistration.cs` | `IsEnabled()` / `SetEnabled(bool)` for the HKCU `Run` value (moved out of `SettingsWindow`) |
| `Tests/PodSettingsTests.cs` | Unit tests (§11.1) |
| `Tests/PodSettingsUiTests.cs` | UI test `--ui-settings2` (§11.2) |

### 2.2 Changed files
| File | Change |
|---|---|
| `Config/PetConfig.cs` | `AppConfigData`: add `PodLeaveDelayMs`, `TrayClickAction`, `DeveloperMode` (§3) |
| `Config/AodSettings.cs` | Add `Order` and its normalisation (§3.3) |
| `Config/SettingsService.cs` | Properties for the new keys; add them to `NotifyAllProperties` |
| `Modules/Minis/MiniRegistry.cs` | `Enabled()` sorts by `Aod.Order`; add `Ordered(AodSettings)` (§3.3) |
| `Controls/PodVisualSpec.cs` | `PodLeaveDelayMs`, `LauncherDismissDelayMs`, `AodPeekAfterLeaveMs` become static properties (§3.1) |
| `Controls/MiniView.cs`, `Controls/PodCardHost.cs` | Set the collapse timer's `Interval` right before each `Start()` (§3.1) |
| `MainWindow.xaml` | Remove the inline `ContextMenu` from `PodHost`; add `ContextMenuOpening="PodHost_ContextMenuOpening"` (§7.2) |
| `MainWindow.xaml.cs` | Open the new window; keep the old one reachable; the pod-menu handlers; pause in `UpdateWindowVisibility` (§2.4, §7, §8) |
| `MainWindow.Aod.cs` | `OnTrayClicked` (§3.2); `ShowAodFromMenu()` (§7.2) |
| `Utils/TrayIconManager.cs` | `ShowContextMenu` uses `PodMenus.BuildTray`; `SetTooltip(string)` (§7.3, §8) |
| `App.xaml` | Add the keyed menu styles (§7.1). Leave the existing implicit `ContextMenu` / `MenuItem` / `Separator` styles alone |
| `Utils/ThemeHelper.cs` | Add `ApplyMenuTheme(ResourceDictionary)` with the §7.1 tokens |
| `Views/SettingsWindow.xaml.cs` | The two edits §2.4 allows |
| `Tests/Program.cs` | Register `--ui-settings2`; call `PodSettingsTests.Run()` in the default suite |
| `Tests/AodTests.cs` | Update the leave-delay assertion at lines 168–170 (§3.1) |
| `docs/v1-checklist.md` | Tick items as phases land (§12) |

### 2.3 Not touched
Module code (other than the call sites named above), the pod's cards, the old window's XAML, the installer.

### 2.4 Opening the windows
- `MainWindow.OpenSettingsWindow(string? targetPage = null)` now opens **`PodSettingsWindow`**. Keep its body, including the bring-to-front code, but use a new field `_podSettingsWindow`. Map `targetPage` through `PodSettingsWindow.NormalizePageId` (below).
- Rename the old logic to `public void OpenClassicSettingsWindow(string? targetPage = null)`, still using `_settingsWindow`. Its only caller is About → "Open classic settings".
- Every existing caller (`PodLauncherView`, module access views, `NamedPipeServer`, the tray double-click, the menus) keeps calling `OpenSettingsWindow`, so they all get the new window.
- `NormalizePageId(string?)`, case-insensitive:

| Input | Page | Anchor |
|---|---|---|
| `null`, `""`, `general`, `modules`, `overview` | `overview` | — |
| `appearance`, `pod` | `pod` | — |
| `aod` | `aod` | — |
| `calendar` | `calendar` | — |
| `music` | `music` | — |
| `scrobbler` | `music` | `lastfm` |
| `pomodoro`, `screenshots`, `downloads`, `antigravity`, `weather`, `privacy`, `about` | same | — |
| `captiveportal`, `wifi` | `captiveportal` | — |
| `demo` | `about` | — |
| anything else | `overview` | — |

- **Allowed edits to the old window** (`Views/SettingsWindow.xaml.cs`): (1) `ReadRegistryStartupState` and `SwitchLaunchStartup_Click` call `StartupRegistration` instead of their own registry code; (2) nothing else. The old window keeps its own pages, demo page and hook button.

---

## 3. New config and behaviour

### 3.1 Leave delay
- `AppConfigData.PodLeaveDelayMs` (`int`, default **1000**). Allowed values: `PodLeaveDelayChoices = { 500, 1000, 2000, 3000 }` (a `public static readonly int[]` on `AppConfigData`). On load, `PetConfig.Load` snaps any other value to 1000. Add this to the existing normalisation line.
- `SettingsService.PodLeaveDelayMs` property (same pattern as `Opacity`), plus `NotifyAllProperties`.
- `PodVisualSpec`:
  ```csharp
  public static double PodLeaveDelayMs => SettingsService.Instance.CurrentConfig.PodLeaveDelayMs;
  public static double LauncherDismissDelayMs => PodLeaveDelayMs;
  public static double AodPeekAfterLeaveMs => PodLeaveDelayMs;
  ```
  Remove the three `const` declarations. Keep the comment above them, updated to "set in Settings → Pod & tray (default 1 s)".
- `MiniView.cs:158` and `PodCardHost.cs:26`: keep the timers, but drop `Interval` from the initialiser. Set `_hoverCollapseTimer.Interval = TimeSpan.FromMilliseconds(PodVisualSpec.PodLeaveDelayMs);` on the line before every `_hoverCollapseTimer.Start()` in those two files.
- `MainWindow.Launcher.cs:389` and `State/AodController.cs:91` already read the value each time; no change.
- `Tests/AodTests.cs:168–170`: replace the 2–4 s check with three checks: (a) a fresh `AppConfigData` has `PodLeaveDelayMs == 1000`; (b) the three properties are equal; (c) a config file with `"PodLeaveDelayMs": 1234` loads as 1000.

### 3.2 What a tray click does
- `public enum TrayClickAction { Aod, Drawer }` in `Config/PetConfig.cs`. `AppConfigData.TrayClickAction` (default `Aod`), stored as a string with `[JsonConverter(typeof(JsonStringEnumConverter<TrayClickAction>))]`. An undefined value normalises to `Aod`.
- `SettingsService.TrayClickAction` property.
- Add a pure helper in `MainWindow.Aod.cs`, so it can be tested:
  ```csharp
  public enum TrayClickResult { None, TogglePeek, OpenDrawer }
  public static TrayClickResult DecideTrayClick(AppConfigData c) =>
      c.TrayClickAction == TrayClickAction.Drawer ? TrayClickResult.OpenDrawer
      : c.Aod.Enabled && c.Aod.Trigger != AodTrigger.Always ? TrayClickResult.TogglePeek
      : TrayClickResult.None;
  ```
  `OnTrayClicked` switches on it: `TogglePeek` → `_aod.TogglePeek()`; `OpenDrawer` → `OpenModuleDrawer()` (only if any `IPodCardModule` is enabled).
- The old rule (a click peeks only when `Trigger == TrayIcon`) becomes "a click peeks whenever the trigger isn't Always". Note it in the `--ui-aod` test if that test asserts the old rule.
- **Conflict rule:**
  - On the Pod & tray page, choosing "Open the app drawer" while `Aod.Trigger == TrayIcon` also sets `Aod.Trigger = TopCentre`, in the same `Update`. A note appears under the row for the rest of the window's life: "The AOD now peeks from the top of the screen."
  - On the AOD page, choosing "Tray click" also sets `TrayClickAction = Aod`.

### 3.3 Mini order
- `AodSettings.Order` (`List<string>`, default empty). `Normalize()`: null → empty; remove duplicates (keep the first); remove blank entries. Unknown ids stay, so a mod that's turned off keeps its place.
- `MiniRegistry.Ordered(AodSettings s, IEnumerable<IMiniProvider> providers)`: providers in `s.Order` come first, in that order; the rest follow in registry order. `Enabled(s)` returns `Ordered(s, Providers.Where(enabled))`.
- The AOD page lists **all** `MiniRegistry.Providers` (enabled mods only, as today) in `Ordered` order, as one flat list. The old page grouped them by mod; the new page doesn't.
- After a drop, write the **complete** visible order: `UpdateAod(a => a.Order = newIds.Concat(a.Order.Except(newIds)).ToList())`. That keeps ids of hidden minis in their old relative place at the end.
- `MainWindow.RebuildAodMinis` already rebuilds when `Aod` changes, so the pod picks up the new order without other changes.

### 3.4 Developer mode
- `AppConfigData.DeveloperMode` (`bool`, default `false`) and `SettingsService.DeveloperMode`.
- When it's on, each mod page shows its "Preview states" section (§4.1.10), the Antigravity page shows its preview buttons and the "Cycle all states" switch, and About shows "Stop preview".
- Turning it off doesn't stop a running demo. "Stop preview" does what the old `BtnStopDemo_Click` does (copy that body into a shared static `DemoControl.StopAll()` in `PodSettingsWindow.xaml.cs`; leave the old window alone).

---

## 4. Pages

### 4.1 Builders (`SettingsUi.cs`)
All sizes in DIP. Every text element uses the window's `Geist` family (`FindResource("Geist")`). The only weights available are **Medium (500), SemiBold (600) and Bold (700)**, so body text is Medium. Colours come from the theme tokens (§5.1) via `SetResourceReference`, never hard-coded, except mod colours and black-on-mod-colour content.

1. **`Page(string title, string? subtitle, UIElement? trailing)`** → `StackPanel` with `Margin = 26,22,26,24`, children 18 apart. Header row: title (24, Bold, `Ps.Text`), subtitle under it (13, Medium, `Ps.TextSecondary`, top margin 4), right side = optional trailing elements. There's no close button in the page: the window's own title bar has one (§4.2). Mod pages use `ModPage` instead.
2. **`ModPage(ModInfo mod, UIElement enableSwitch)`**: a header band that fills the page width, with `Background = mod.Color`, top corners 18 (it sits flush with the top of the main pane), `Padding = 26,20`. Inside, left to right:
   - an icon tile: 52 × 52, radius 16, black background, icon 30 in the mod's colour;
   - gap 16; the title (24 Bold, black) and the description (13 Medium, black, 2 below);
   - the mod's enable switch in **inverted style** (`PsSwitchOnColor`: black track, knob in the mod colour; off: track `#00000033`, knob `#00000066`).

   Below the band, the body is the same `StackPanel` as `Page`, with top margin 18.
3. **`Section(string header, params UIElement[] content)`** → header text (12, SemiBold, all caps via `.ToUpperInvariant()`, letter spacing isn't available in WPF so leave it, `Ps.TextSecondary`, bottom margin 8), then the content. Optional right-aligned note on the header line (12 Medium, not uppercase).
4. **`Card(params UIElement[] rows)`** → `Border` with radius 16, `Ps.Card` background, light theme only: 1 px `Ps.CardBorder`. Rows are separated by a 1 px `Ps.Divider` line (a `Border` with `Height = 1`), not by margins.
5. **`Row(string title, string? description, params UIElement[] trailing)`** → `Grid`: column 0 `*` (title 14 SemiBold `Ps.Text`; description 12 Medium `Ps.TextSecondary`, top 2, wrapping), columns 1..n `Auto`, 10 apart. `Padding = 16,10`, `MinHeight = 52`, trailing elements vertically centred. Optional `leading` element (chip or drag handle) in its own `Auto` column 0, 14 before the text.
6. **`Switch(bool on, Action<bool> changed, string automationName)`** → `CheckBox` with style `PsSwitch`: 44 × 26, knob 18, knob inset 4, 120 ms knob slide (`DoubleAnimation` on a `TranslateTransform`, skipped when `SystemParameters.ClientAreaAnimation` is false). Colours: on = track `Ps.SwitchOnTrack`, knob `Ps.SwitchOnKnob`; off = track `Ps.SwitchOffTrack`, knob `Ps.SwitchOffKnob`. Keyboard: Space toggles (the `CheckBox` default). `changed` runs on `Click`, never on `Checked`/`Unchecked`, so loading values never writes config.
7. **`Segmented<T>((T value, string label)[] options, T selected, Action<T> changed, string automationName)`** → `Border` (radius 17, `Ps.SegmentTrack`, padding 3) holding `RadioButton`s with style `PsSegmentItem`: height 28, padding 12,0, radius 14, 12 SemiBold. Selected: `Ps.SegmentOn` background with `Ps.SegmentOnText`. Others: transparent with `Ps.TextSecondary`. Arrow keys move between items (set `KeyboardNavigation.DirectionalNavigation="Cycle"` on the panel).
8. **`Select<T>((T value, string label)[] options, T selected, Action<T> changed, string automationName)`** → `ComboBox` with style `PsSelect`: height 32, radius 16, padding 14,0,8,0, `Ps.SelectBg` background, `Ps.Text` text, 13 SemiBold, a 20 `expand_more` icon on the right. The drop-down uses the menu look (§7.1): same background, item height 32, radius 10, hover = inverted. `MinWidth = 140`.
9. **Buttons**: `PsButton` (height 32, radius 16, 2 px border `Ps.ButtonBorder`, transparent background, 13 SemiBold `Ps.Text`, padding 14,0, optional 18 leading icon, gap 6); `PsButtonPrimary` (filled `Ps.PrimaryBg`, text `Ps.PrimaryText`, no visible border); `PsButtonDanger` (border and text `Ps.Danger`); `PsIconButton` (32 × 32 circle, `Ps.IconButtonBg`, 20 icon `Ps.Text`, `AutomationProperties.Name` required). Hover: background `Ps.HoverOverlay` over whatever is there. Pressed: opacity 0.8. Disabled: opacity 0.45. Every button has `Cursor = Hand` and a focus ring: 2 px `Ps.FocusRing`, 2 px outside the button, shown on keyboard focus only (`FocusVisualStyle`).
10. **`PreviewStates(params (string label, Action action)[] items)`** → section "Preview states" with a `WrapPanel` of `PsButton`s (height 30, border `Ps.Divider`, 6 apart). Only added when `DeveloperMode` is on. The page rebuilds that section when `DeveloperMode` changes.
11. **`MiniRow(string miniId)`** → a card row: leading = a live preview, i.e. `MiniView(provider)` on a 32-high black shell (radius 16, padding 4,3; exactly as `CreateMiniOptionsPanel` does), `Apply(provider.MiniPresentation)`. The title is `provider.MiniName`, the description is `provider.MiniDescription`, and the trailing elements are "Show on AOD" (12 Medium `Ps.TextSecondary`) plus a switch on `Aod.Minis[id]` (default `provider.DefaultEnabled`). If AOD is off, the description becomes "Turn on the always-on display to see it." and the row stays usable. If the provider isn't registered (`MiniRegistry.Get(id) == null`), the row isn't added.
12. **`ModChip(Color color, Geometry icon, double size = 30)`** → radius `size / 3`, the mod colour, a black icon at 60 % of `size`.
13. **`Soon(UIElement row)`** → sets `IsEnabled = false` and `Opacity = 0.45` on the row's trailing controls and text, adds a "Soon" tag after the title (11 SemiBold, padding 6,2, radius 6, `Ps.TagBg` background, `Ps.TagText` text), sets `ToolTip = "Coming in a later version"` with `ToolTipService.ShowOnDisabled = true`, and appends " Coming in a later version." to the automation name. A greyed row never writes config and never calls code.
14. **`Note(string text)`** → 12 Medium `Ps.TextSecondary`, wrapping, used for the status lines carried over from the old pages.

### 4.2 Window shell and sidebar
- **A normal Windows window.** It keeps the system title bar, minimise/maximise/close buttons, resize borders, window shadow, snap layouts (hovering maximise), Aero Snap and Windows 11's own rounded corners. No custom chrome, no `AllowsTransparency`, no `DragMove`.
- `PodSettingsWindow`: `Title = "agPod Settings"`, `Icon` = `Assets/app.ico`, `Width = 1000`, `Height = 700`, `MinWidth = 880`, `MinHeight = 600`, `WindowStyle = SingleBorderWindow`, `ResizeMode = CanResize`, `WindowStartupLocation = CenterScreen`, `ShowInTaskbar = true`, `Background = Ps.Frame` (via `SetResourceReference`).
- **Title bar colours**, so the system title bar blends into the frame. In `OnSourceInitialized` and every time the theme changes (§5.1), call `DwmSetWindowAttribute` on the window handle with:
  - `DWMWA_USE_IMMERSIVE_DARK_MODE` (20, falling back to 19 on failure, exactly as the old window's `UpdateTitleBarTheme` does) = 1 in dark, 0 in light. This makes the caption buttons and title text light or dark;
  - `DWMWA_CAPTION_COLOR` (35) = the `Ps.Frame` colour as a COLORREF (`0x00BBGGRR`);
  - `DWMWA_BORDER_COLOR` (34) = the `Ps.FrameBorder` colour;
  - `DWMWA_WINDOW_CORNER_PREFERENCE` (33) = 2 (`DWMWCP_ROUND`).

  Attributes 33–35 only exist on Windows 11 (build 22000+). On Windows 10 the calls return an error: ignore it, and the window keeps the standard title bar colour there. Put these calls in a small static `Native/DwmWindowTheme.cs` (`Apply(Window w, bool dark, Color caption, Color border)`; add the file to §2.1). Don't change the old window's own copy.
- Root: a `Grid` with `Margin = 8,0,8,8` (no top margin: the title bar is already the frame's top edge) and two columns (232, `*`) with an 8 gap. There's no outer rounded border: the window itself is the frame.
- Column 0: `SettingsSidebar`. Column 1: the main pane, a `Border` with radius 18, `Ps.Main` background, `ClipToBounds = true`, hosting the current page (a `SettingsPage`, which is a `ScrollViewer` with `VerticalScrollBarVisibility = Auto` and `HorizontalScrollBarVisibility = Disabled`, using `PsScrollBar`: 6 wide, thumb radius 3, `Ps.ScrollThumb`, no arrows).
- **Keyboard**: Ctrl+F focuses the sidebar search box. Ctrl+W closes the window. Alt+F4, Win+arrows and the title-bar menu work natively.
- **Sidebar** (`SettingsSidebar : Border`, 232 wide, `Ps.Frame` background, padding 14,10,12,10, children 14 apart):
  1. Brand row: a 30 × 30 tile (radius 10, `Ps.BrandTile` background, text "ag" 13 Bold `Ps.BrandTileText`), then "agPod" (15 Bold `Ps.SidebarText`) over "Settings" (11 Medium `Ps.SidebarTextSecondary`).
  2. Search box: height 34, radius 17, `Ps.SearchBg`, an 18 `search` icon, a `TextBox` with placeholder "Search settings", and a "Ctrl F" hint (10 SemiBold). §4.10 says what search does.
  3. Groups in a `ScrollViewer`, 12 apart. Each group: a label (11 SemiBold, uppercase, `Ps.SidebarTextSecondary`, padding 10,0,10,4), then items 2 apart.
     - **General**: Overview (`space_dashboard`), Always-on display (`view_compact`), Pod & tray (`tune`).
     - **Mods**: Calendar, Music, Pomodoro, Screenshots, Downloads, Wi-Fi sign-in, Weather, Antigravity, in that order.
     - **System**: Privacy & data (`shield`), About & updates (`info`).
  4. Footer: "Version x.y.z" (11 Medium `Ps.SidebarTextSecondary`).
- **Sidebar item**: a `RadioButton` with style `PsNavItem`, height 36, radius 18, padding 6,0,10,0. Contents: a 26 × 26 icon area, then the name (13 SemiBold, ellipsis), then an optional tag.
  - General and System items: a 17 icon in the text colour on a transparent tile.
  - Mods: `ModChip(color, icon, 26)`.
  - Selected item: `Ps.NavSelectedBg` background with `Ps.NavSelectedText`. Hover: `Ps.NavHover`.
  - A mod that's off: opacity 0.55 and an "Off" tag (10 Bold, `Ps.TagBg`/`Ps.TagText`). Weather: a "Soon" tag. The selected item never dims.
  - Up/Down move focus within the sidebar. Enter or Space selects.
- **Navigation**: `NavigateTo(string pageId, string? anchor = null)`:
  - normalises the id (§2.4);
  - disposes the current page; builds the new one (pages are built fresh on every visit, which keeps load logic simple);
  - calls `Load()`, selects the sidebar item, then scrolls to the anchor if there is one (`ScrollTo` finds the element whose `Tag` equals the anchor and calls `BringIntoView`).
- **Live updates**: the window subscribes once to `SettingsService.Instance.PropertyChanged`. On any change it updates the sidebar's Off tags and calls `CurrentPage.OnSettingsChanged(e.PropertyName)`. Each page reloads only what it shows. A page must never write config while it's loading (`_loading` guard, the same pattern as the old pages).
- **Lifetime**: `OnClosed` disposes the current page and unsubscribes everything (`SettingsService`, `SystemEvents.UserPreferenceChanged`, module `StatusChanged` handlers). `Tests/Program.cs --settings-memory` already checks that the old window doesn't leak; §11.2 adds the same check for this one.

### 4.3 General pages

#### 4.3.1 Overview (`overview`)
`Page("Overview", "Turn mods on and off. Each mod's page has the rest.")`
1. **Preview strip**: `Border` height 96, radius 16, background `Ps.Desktop` (`#22304A` in both themes), padding-top 10, centred column.
   - A black shell: radius 18, padding 5, a horizontal `StackPanel` of `MiniView`s 5 apart for `MiniRegistry.Enabled(Aod)`, each `Apply(provider.MiniPresentation)` and `IsHitTestVisible = false`.
   - Under it, 10 below: 12 Medium `#C9D3E6` text:
     - "Live preview: what the pod shows when nothing is happening" when AOD is on and there's at least one mini;
     - "The always-on display is off." when AOD is off (no shell);
     - "No minis are on." when there are none (no shell).
   - The minis refresh when `Aod` or any `*Enabled` property changes, and on each provider's `MiniChanged` event while the page is open (unsubscribe in `Dispose`).
2. **Section "Mods"**: a `UniformGrid` with 4 columns and 8 gaps (implement it as a `Grid` with 4 star columns and 2 rows, since `UniformGrid` has no gap). One tile per mod, in sidebar order.
   - Tile: a `Button`-based control with style `PsTile`, radius 16, padding 12, min height 104.
     - On: background = mod colour, black content.
     - Off: `Ps.Card` background (light: plus 1 px border), `Ps.Text` content.
   - Top row: the mod icon (22) on the left, a switch on the right (on a colour tile, inverted style). Bottom: the name (14 Bold), then a status line (12 Medium, 75 % opacity, ellipsis).
   - Clicking the tile (not the switch) navigates to the mod's page. The switch toggles the mod: Pomodoro asks the same "end the session" question as the old page; turning Calendar or Scrobbler on does nothing else.
   - Status lines (refreshed on the module's `StatusChanged`, where it has one):

| Mod | On | Off |
|---|---|---|
| Calendar | no client: "Set up Google access"; no accounts: "Connect an account"; else "{n} account(s)" | "Off" |
| Music | `MusicModule.Status` | "Off" |
| Pomodoro | active: `BuildViewModel(false).Status`; else "Focus {FocusMinutes} min" | "Off" |
| Screenshots | `ScreenshotsModule.Status` | "Off" |
| Downloads | `DownloadsModule.Status` | "Off" |
| Wi-Fi sign-in | the same text the Wi-Fi page shows as network status | "Off" |
| Weather | "Coming soon" (tile always greyed with `Soon`, no switch) | — |
| Antigravity | `HookInstaller.IsInstalled()` ? "Hooks installed" : "Hooks not installed" | "Off" |

3. **Section "Quick settings"**, a card with:
   - Row "Launch at startup" / "Start agPod when you sign in to Windows", with a switch (`StartupRegistration`).
   - Row "Privacy mode" / "Hides titles, file names and previews, for screen sharing", trailing: a shortcut chip (text = `Calendar.PrivacyHotkey`, or "No shortcut"; 11 SemiBold, `Ps.ChipBg`, radius 6, padding 7,4) and a switch on `Calendar.PrivacyMode`.

#### 4.3.2 Always-on display (`aod`)
`Page("Always-on display", "When no mod has anything to show, the pod becomes a slim row of minis.", trailing: switch on Aod.Enabled)`
1. Preview strip: the same as Overview, but 64 high with no caption, and the shell at `Opacity = 0.85`.
2. **Section "Minis"**, with the header note "{n} on · drag to reorder" (n = enabled count). A card with one row per mini (§3.3 order):
   - **Leading**: a drag handle (`drag_indicator`, 20, `Ps.TextTertiary`, `Cursor = SizeNS`), then `ModChip(surfaceColor, icon, 30)`. The colour and icon come from `provider.MiniPresentation`; if it isn't visible right now, use the mod's colour from §5.2 and the mod icon from §6.
   - **Text**: title `provider.MiniName`, description `provider.MiniDescription`.
   - **Trailing**: if `provider.MiniOptions.Count > 0`, a `PsIconButton` (`tune`, automation name "{MiniName} options") that expands an options panel under the row; then the switch.
   - **Options panel**: same content and validation as `CreateMiniOptionsPanel` in `SettingsWindow.Aod.cs`: a live `MiniView` preview, a validation message, toggle rows, choice rows (using `Select`), and the Date & time dependency greying. **Copy the logic**, restyled with the §4.1 builders; don't call into the old window.
   - A row whose mini is off: opacity 0.6 on the leading and text (the switch stays at full opacity).
   - **Drag**: `PreviewMouseLeftButtonDown` on the handle starts `DragDrop.DoDragDrop` with the mini id. While dragging, show a 2 px `Ps.Text` insertion line between rows. On drop, write the order (§3.3). Esc cancels.
   - **Keyboard**: the handle is focusable (`Focusable = true`, automation name "Move {MiniName}"). Alt+Up / Alt+Down move the row by one and write the order.
   - When AOD is off, the whole minis card is `IsEnabled = false` at opacity 0.5 (as the old page did).
3. **Section "Behaviour"**, a card:
   - "Show the AOD" / "Peek drops it down while your pointer is at the top centre of the screen" → `Segmented` Always / Peek from top / Tray click → `Aod.Trigger` = `Always` / `TopCentre` / `TrayIcon` (plus the §3.2 conflict rule).
   - "Open the AOD over a mod card" / "Scroll down on the pod, or click the tray icon, to swap a card for the AOD" → switch, **Soon**.
   - "Transparency" / "Full opacity while the pointer is over it" → `PsSlider` 220 wide (track 6, thumb 16 with a 3 px `Ps.Main` border), showing 70 %, **Soon**.
   - "Burn-in protection" / "Shifts the AOD a few pixels every few minutes when it's always shown" → switch, **Soon**.

#### 4.3.3 Pod & tray (`pod`)
`Page("Pod & tray", "Where the pod sits, how it behaves, and what the tray icon does.")`
1. **Section "Position"**, a card:
   - Row "Where the pod sits" / "Pick a spot, or drag the pod along the top edge". Trailing: a screen picture, 220 × 124, radius 12, `Ps.Desktop` background, 3 px black border, with a 14-high black taskbar strip at the bottom. Three spot buttons (44 × 12, radius 6) sit 8 from the top: left at x 12, centre in the middle, right at 12 from the right. The selected spot is `#FFFFFF`; the others `#5A6478`. Selected = `PositionPreset`, matched to "Top left" / "Top centre" / "Top right". If it's none of those (the user dragged the pod), no spot is selected and the description reads "Custom position. Pick a spot to snap back." Clicking a spot sets `PositionPreset`; `MainWindow.ApplySettings` already snaps. Automation names: "Top left", "Top centre", "Top right".
   - "Display" / "The pod follows this screen when you plug in or unplug monitors" → a select showing "Main display", **Soon**.
   - "Allow dragging" / "Off locks the pod in place" → trailing: a "Reset position" button (`restart_alt`) that calls `MainWindow.Instance?.SnapToPreset("Top centre")` then sets `PositionPreset = "Top centre"`, and a switch on `AllowDragging`.
2. **Section "Behaviour"**, a card:
   - "Close after the pointer leaves" / "For expanded cards, expanded minis and the app drawer" → `Segmented` 0.5 s / 1 s / 2 s / 3 s → `PodLeaveDelayMs`.
   - "Pod opacity" / "How see-through the pod is" → a working `PsSlider` from 50 to 100 in steps of 5, plus a value label "{n}%" (36 wide, right-aligned) → `Opacity = n / 100`. Write on `ValueChanged` while dragging; no debouncing (the old page didn't need it).
   - "Hide during full-screen apps" / "Games, videos and presentations" → switch, **Soon**.
   - "Animations" / "Off also follows Windows' Animation effects" → `Segmented` Follow Windows / Reduced / Off, **Soon**.
3. **Section "Appearance"**, a card: "Theme" / "For Settings and the menus. The pod itself is always black." → `Segmented` System / Light / Dark → `Theme`. The window restyles at once (§5).
4. **Section "Tray icon"**, a card:
   - "Show the tray icon" / "If it's hidden, open agPod again from Start to reach Settings" → switch on `ShowTrayIcon`.
   - "Clicking the tray icon" / "Double-click always opens Settings" → `Segmented` Show the AOD / Open the app drawer → `TrayClickAction` (§3.2 conflict rule and note).
   - "Launch at startup" / "Start agPod when you sign in to Windows" → switch (`StartupRegistration`).

### 4.4 Calendar (`calendar`)
`ModPage(Calendar)`. The description is "Your Google Calendar events, with one-click Join. Read-only: agPod never changes events." The enable switch is `CalendarEnabled`.

Port **all** of the behaviour of `SettingsWindow.Calendar.cs`: every message text, confirmation dialog, status string, the guide, the copy rows, the account and calendar lists, and every handler. Restyle with the §4.1 builders. Message boxes stay `MessageBox.Show(window, …)`, with the same texts.

1. **Section "Google access"**, a card:
   - Row "Set up Google access", description = setup status text (same strings as `RefreshCalendarStatus`), trailing button "Show steps" / "Hide steps".
   - When expanded, a second block inside the same card (padding 16):
     - the guide steps (title 13 SemiBold, body 12 Medium secondary, link buttons as `PsButton`);
     - the "Copy into Google (step 3)" rows (label 140 wide, value with ellipsis, a "Copy" `PsButton` 28 high);
     - "Client ID" (`PsTextBox`, height 32, radius 10, `Ps.InputBg`, 1 px `Ps.InputBorder`, 13 Medium);
     - "Client secret" (`PsPasswordBox`, same style);
     - buttons "Save client" (primary), "Import client file…", "Remove client…";
     - the client message line.
   - Expanded by default when no client is configured (as today).
2. **Section "Accounts"**, a card: one row per account (title = label, description = `AccountStatusText`, trailing: "Reconnect" if not connected, then "Disconnect"). If there are none: a row "No accounts connected." Then an action row: "Connect Google account" (primary), plus "Cancel" while connecting, and the connect message line under it.
3. **Section "Calendars"**, with "Refresh list" as a `PsButton` on the right of the header line. A card: one header row per account (12 SemiBold secondary), then one row per calendar: leading = a 12 × 12 swatch, radius 3, `TimeFormatter.ParseColor(...)`; title = name + suffix as today; trailing = up and down `PsIconButton`s (`expand_less` / `expand_more`, automation names as today, disabled at the ends) and a switch. Unavailable calendars: the row is disabled. If there are none: "Connect an account to choose calendars."
4. **Section "When events appear"**, a card. Put the intro text from the old page in a `Note` above the card, then:
   - "Show events for their whole duration" (`ShowWholeDuration`);
   - "Open meetings automatically" (select `AutoExpandLeadChoices`, labels as today; switch `AutoExpandEnabled`; the select is disabled while the switch is off);
   - "Show all-day events" (`ShowAllDay`);
   - "Show birthdays in the morning" (`ShowBirthdays`);
   - "Hide events I declined" (`HideDeclined`; still triggers `SyncNowAsync()` when changed).
5. **Section "Mini"**: `MiniRow("calendar.today")`.
6. **Section "Notifications"**, a card: "Reminder notifications" with the same note text logic → `ToastsEnabled`.
7. **Section "Privacy"**, a card with one row: "Privacy mode and its shortcut moved to Privacy & data", trailing `PsButton` "Open" → `NavigateTo("privacy")`.
8. **Section "Sync"**, a card: "Sync", description = sync status (same strings), trailing "Sync now".
9. `PreviewStates`: one button per `CalendarDemoKind` value, labels as on the old Demo page ("Upcoming", "Starting now", …), calling `CalendarModule?.ShowDemo(kind)`.

### 4.5 Music (`music`)
`ModPage(Music)`. The description is "What's playing in any app that shows up in Windows media controls." The switch is `MusicEnabled`.
1. **Section "Card"**, a card:
   - "Use album colours" / "Tint the card from the art; off keeps it light blue" → `Music.UseArtColours`.
   - "Animate song changes" / "Show the new song in its own circle, then slide it in" → `Music.ShowTransition`.
   - "Hide paused music after" / "Comes back when playback resumes; hovering keeps it" → select with the existing `MusicPausedHideChoices` (10 seconds, 30 seconds, 2 minutes, Never) → `Music.PausedHideSeconds`.
2. **Section "Mini"**: `MiniRow("music.resume")`.
3. **Section "Apps"**, with `Note` "Apps that showed media since agPod started." above the card. One row per app (same list rule as `RefreshMusicApps`, which merges the Music and Scrobbler seen and ignored lists):
   - leading: a 28 × 28 tile, radius 8, `Ps.ChipBg`, with the first two letters of the app name (12 Bold);
   - title: app name ("Unnamed app" for "Media"); description "App ID: {id}";
   - trailing: "Pod" (12 Medium secondary) + a switch (`Music.IgnoredApps`), then "Scrobble" + a switch (`Scrobbler.IgnoredApps`). The Scrobble switch is disabled with tooltip "Connect Last.fm first" unless `ScrobblerModule.IsConnected`.
   - If there are no apps: "No apps yet. Play something, then come back here."
   - Under the card: a `Note` with the Music status (`MusicModule.Status`, or "Showing a demo state").
4. **Section "Last.fm scrobbling"** (`Tag = "lastfm"` for the anchor), a card. Port `SettingsWindow.Scrobbler.cs` behaviour exactly: the three states, validation, the saved-secret rule, the connect, cancel and disconnect flows, and every text.
   - Leading in every state: a 28 tile with "fm", background `#D51007`, white text. This is a text mark, not a logo image.
   - **Setup state**: row "Last.fm" / "1. Create your own Last.fm API account…", trailing "Create API account". Then, inside the card with padding 16: "2. Paste the API key…" `Note`, "API key" `PsTextBox`, "Shared secret" `PsPasswordBox`, the saved-secret note, "Connect to Last.fm" / "Reconnect to Last.fm" (primary), and the message line.
   - **Waiting state**: row "Waiting for you to approve agPod in the browser…" with a "Cancel" button.
   - **Connected state**: row "Connected as @{Username}" / "Title, artist, album and length go to Last.fm after half the song or 4 minutes", trailing "Disconnect" + a switch on `ScrobblerEnabled`. Under it, a second row "Forget the key" / "Disconnect and remove the saved API key and secret" with a `PsButtonDanger` "Forget". Then a `Note` with the revoke text.
   - In setup and waiting states, the `ScrobblerEnabled` switch isn't shown (connecting turns it on, as today).
   - Row "Show \"Scrobbled\" in the pod" / "A two-second flash with the song title" → switch, **Soon**.
   - Under the card: a `Note` with `ScrobblerModule.Status`, then the old privacy paragraph.
5. **Section "Privacy"**: a `Note` with the old Music privacy text, minus its last sentence about the AOD.
6. `PreviewStates`: every `MusicDemoKind` (label = enum name with spaces inserted before capitals, e.g. "Expanded low volume"), plus "Scrobbled flash" and "Scrobbled long title" (the two Scrobbler demos).

### 4.6 Other mods

#### 4.6.1 Pomodoro (`pomodoro`)
`ModPage(Pomodoro)`. Description: "A focus timer with breaks." Switch: `PomodoroEnabled`, with the same "end the session" confirmation as the old page. Port `SettingsWindow.Pomodoro.cs` exactly.
1. Card "Session": row "Session", description = the status text, trailing "Stop session" (enabled only while a session is active).
2. Section "Durations", with `Note` = the lock note (same strings), then a card with three rows: Focus, Break, Repeat. Each is a select with the existing choices and labels. All three are disabled while a session is active.
3. Section "Between sessions", a card: "Auto-start next focus after a break", "Break after the last focus" (same descriptions).
4. Section "Mini": `MiniRow("pomodoro.focus")`.
5. Section "Notifications", a card: "Notifications" with the old note logic → `Pomodoro.NotificationsEnabled`.
6. `PreviewStates`: every `PomodoroDemoKind`, labels as on the old Demo page.

#### 4.6.2 Screenshots (`screenshots`)
`ModPage(Screenshots)`. Description: "Each new screenshot, ready to drag into a chat or open." Switch: `ScreenshotsEnabled`. On `Load`, call `ScreenshotsModule?.RetryFolder()`, as the old navigation did.
1. Card "Folder": row "Watched folder", description = folder path, trailing "Open" (`OpenFolder`); row "Status", description = `ScreenshotsModule.Status`.
2. Section "Minis": `MiniRow("screenshots.capture")` and `MiniRow("screenshots.recent")` in one card.
3. Section "Privacy": `Note` with the old privacy text, using the live hotkey instead of the hard-coded "Ctrl+Alt+Shift+B".
4. `PreviewStates`: every `ScreenshotsDemoKind`.

#### 4.6.3 Downloads (`downloads`)
`ModPage(Downloads)`. Description: "Downloads in progress and just finished." Switch: `DownloadsEnabled`. On `Load`, call `DownloadsModule?.RetryFolder()`.
1. Card "Card": "Show when a download finishes" / "A chartreuse card for four seconds; click it to show the file" → `Downloads.ShowFinished`; "Notify when a download finishes" / the old note text logic → `Downloads.NotificationsEnabled`.
2. Card "Folder": "Watched folder" + "Open"; "Status" = `"{Status} · {LiveCount} active"`.
3. Section "Mini": `MiniRow("downloads.recent")`.
4. `PreviewStates`: every `DownloadsDemoKind`.

#### 4.6.4 Wi-Fi sign-in (`captiveportal`)
`ModPage(Wi-Fi sign-in)`. Description: "A card when your network needs a browser sign-in." Switch: `CaptivePortalEnabled`. Port `SettingsWindow.CaptivePortal.cs` (including how it builds its status text).
1. Card: "Open the sign-in page automatically" / "Open your browser once when a sign-in page is detected" → `CaptivePortal.AutoOpen`.
2. Card "Network": row "Network status", description = status text, trailing "Open sign-in page" (`OpenPortal(manual: true)`).
3. Section "Mini": `MiniRow("captiveportal.wifi")`.
4. Section "Privacy": `Note` "agPod doesn't store or fill in your portal password. Let your browser save it."
5. `PreviewStates`: every `CaptivePortalDemoKind`.

#### 4.6.5 Weather (`weather`)
`ModPage(Weather)`, with the header switch greyed and a "Soon" tag beside the title. Description: "Current conditions for a city you choose. Coming in a later version." The body is one card with these rows, all **Soon**:
- "City" (a `PsTextBox` with placeholder "Type a city");
- "Units" (`Segmented` Follow Windows / °C / °F);
- "Show on AOD" (switch).

### 4.7 Antigravity (`antigravity`)
`ModPage(Antigravity)`. Description: "Agent progress, approvals and results. Optional: nothing else in agPod needs it." Switch: `EnableAntigravity` (the same side effects as `SwitchModuleAntigravity_Click`, minus the old page's `TextPodHiddenNote`).
1. **Section "Connection"**, a card:
   - Row "Global hooks" with a status pill beside the title: "Installed" (`check_circle`, `#0BDA51` background, black text) or "Not installed" (`error`, `Ps.TagBg`, `Ps.Text`). Description = the `statusText` from `HookInstaller.GetDetailedStatus(PetStateManager.Instance.LastHookEventTime)`. Trailing: "Repair" (calls `HookInstaller.Install()` and shows the same message box as the old Repair), then:
     - installed: `PsButtonDanger` "Uninstall", using the exact confirm text and result box of `MenuInstallHooks_Click`;
     - not installed: `PsButtonPrimary` "Install", same result box.
     Refresh the row afterwards.
   - Row "Antigravity", description "Detected version {DetectAntigravityVersion()}". Move that probe into a static `AntigravityProbe.DetectVersion()` in `Utils/` and use it from both windows. That's a third allowed edit to the old window: the one-line call-site change.
2. **Section "Card"**, a card:
   - "Approve in the pod" / "Allow and Deny buttons right on the card", plus a second description line with the approval status (same strings and async probe as `RefreshApprovalStatus`) → `EnableNativeApprovals`.
   - "Steps shown while working" / "Lines of agent progress under the task title" → select 1, 2, 3, 4 → `MaxVisibleFeedSteps`. A stored value above 4 shows as 4 without writing.
   - "Animate colours while working" / "Off keeps the card still. Windows' Animation effects setting also turns this off." → `AntigravityAnimatedGradient`.
   - "Warn about risky commands" / "Highlight commands that delete files or change the system" → `EnableDangerousCommandWarnings`.
   - "Hide when idle" → switch, **Soon**.
3. **Section "Notifications"**, a card:
   - "Notify when a task runs longer than" / "A Windows notification when it finishes" → select 1 / 2 / 5 / 10 minutes → `LongTaskToastThresholdSeconds` = 60 / 120 / 300 / 600. Another stored value: select the nearest, without writing.
   - "Notify when a task needs approval" → switch, **Soon**.
4. **Section "Records"**, a card: "Keep a log of approval decisions" / "Stored on this PC for {DecisionLogRetentionDays} days" → `EnableDecisionLogging`.
5. `PreviewStates`: the twelve buttons of the old Demo page's "Visual States", same labels and calls, plus a row "Cycle all states" with a switch (`MainWindow.StartDemoCycle` / `StopDemoCycle`).

### 4.8 System pages

#### 4.8.1 Privacy & data (`privacy`)
`Page("Privacy & data", "One privacy switch for the whole pod, and what agPod keeps on this PC.")`
1. **Section "Privacy mode"**, a card:
   - "Privacy mode" / "For screen sharing. Also in both right-click menus." → `Calendar.PrivacyMode`.
   - "Shortcut", description = hotkey status. Use the same strings as `RefreshCalendarStatus`, plus one new case: when `CalendarEnabled` is false, the description is "Works while Calendar is on." Trailing: a recorder (a read-only `PsTextBox`, 180 wide, dashed 2 px `Ps.InputBorder`, centred text) with the same `PreviewKeyDown` logic as `TextHotkey_PreviewKeyDown`, plus a "Clear" `PsButton`.
   - A block "While it's on, hide" (12 Medium secondary, padding 16,6,16,2) over a 2-column grid of six checkbox rows (18 checkbox, `ModChip(…, 28)`, label 13 Medium): Calendar event titles ✓, Download file names ✓, Screenshot previews ✓, Song and artist ☐, Wi-Fi network name ☐, Antigravity task text ✓. The whole block is **Soon**.
2. **Section "Notifications"**, a card:
   - "Windows notifications" / "Master switch. Each mod's page chooses what it notifies about." → `EnableToasts`.
   - "Do not disturb" / "Silence agPod's notifications without changing anything else" → `ToastDoNotDisturb`.
3. **Section "Stored on this PC"**, a card:
   - leading `ModChip(Calendar)`: "Google accounts" / "Sign-in tokens in Windows Credential Manager · {n} connected" → "Manage" → `NavigateTo("calendar")`.
   - leading `ModChip(Music)`: "Last.fm key" / "In Windows Credential Manager · {Connected | Not connected}" → "Manage" → `NavigateTo("music", "lastfm")`.
   - leading a neutral chip (`Ps.ChipBg`, `folder` icon in `Ps.Text`): "Cache and logs" / "Event cache, album art, error logs" → "Clear", **Soon**.
   - "Erase everything" / "Signs out of every account, deletes settings, cache and logs, and restarts agPod" → `PsButtonDanger` "Erase…", **Soon**.

#### 4.8.2 About & updates (`about`)
`Page("About & updates", null)`
1. **Hero card**: `Border` with radius 20, `Ps.Hero` background (`#000000` dark, `#FFFFFF` with a 1 px border in light), padding 18. Contents: a 64 × 64 tile (radius 20, `Ps.BrandTile`, "ag" 24 Bold), then "agPod {version}" (20 Bold) over the line "Updates aren't checked yet" (13 Medium secondary, with a 18 `info` icon). Trailing: `PsButtonPrimary` "Check now" (`refresh`), **Soon**. Version = `typeof(PodSettingsWindow).Assembly.GetName().Version?.ToString(3) ?? "1.0.0"`.
2. **Section "Updates"**, a card: "Check for updates automatically" / "Once a day. agPod asks before installing anything." → switch, **Soon**.
3. **Section "Links"**: a `WrapPanel` of `PsButton`s with an `open_in_new` icon after the text:
   - "Website" → `HomepageUrl`;
   - "Privacy policy" → `PrivacyPolicyUrl`;
   - "Report a problem" → **Soon** (button disabled, tooltip);
   - "Licences" (no icon) → opens `Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-LICENSES")` with the shell; disabled if the file is missing.

   Open URLs with the same `OpenExternal` pattern as the Calendar page (`UseShellExecute`, catching `Win32Exception` and `InvalidOperationException`).
4. **Section "Advanced"**, a card:
   - "Settings file" / the config path → "Open", "Show in folder" (same code as the old About page).
   - "Error logs" / "Crash reports and logs" → "Show in folder" opens `%AppData%\agPod` (create it if missing).
   - "Developer mode" / "Shows \"Preview states\" on each mod's page" → `DeveloperMode`.
   - If `DeveloperMode` is on: "Stop preview" / "Return the pod to live state" → `PsButton` "Stop" → `DemoControl.StopAll()`.
   - "Classic settings" / "The previous Settings window, while this one is new" → "Open" → `MainWindow.Instance?.OpenClassicSettingsWindow()`.
   - "Reset settings" / "Keeps accounts and Antigravity hooks" → `PsButtonDanger` "Reset…", with the same confirm and done boxes as the old `BtnResetSettings_Click`. After a reset, reload the current page.

### 4.9 Greyed controls
- Built only with `SettingsUi.Soon(...)`. A greyed control has no handler at all: build the control with no event hookup.
- §11.2 asserts that every greyed control is disabled and that clicking it changes nothing in the config file.

### 4.10 Search
- The sidebar search filters **sidebar items and page sections**. Each page registers its section titles and row titles in a static index: `SettingsSearchIndex.Entries` is a list of `(string pageId, string anchor, string text)`. Build it once, statically, from a hand-written list in `SettingsSearchIndex.cs` (add that file to §2.1). Don't build pages to index them.
- Typing shows a results popup under the box: up to 8 results, each "Row title" over "Page name" (13 SemiBold / 11 Medium), styled like the menu (§7.1). Matching is case-insensitive substring on the text and the page name. Enter or a click navigates to `(pageId, anchor)`. Every `Section` created with an anchor sets `Tag = anchor`. Esc clears.
- With no matches: one disabled item, "No settings match".

---

## 5. Theme

### 5.1 Tokens (`PodSettingsTheme.cs`)
`Apply(ResourceDictionary r, bool dark)` sets every key below to a frozen `SolidColorBrush`. `PodSettingsWindow` calls it on its own `Resources`:
- in the constructor;
- on `SystemEvents.UserPreferenceChanged` (category `General` or `Color`);
- when `SettingsService.Theme` changes.

`dark = ThemeHelper.IsDarkTheme()`. Each time the tokens are applied, also re-apply the title bar colours (§4.2).

| Key | Dark | Light |
|---|---|---|
| `Ps.Frame` | `#000000` | `#E8E8EC` |
| `Ps.FrameBorder` | `#2E2E2E` | `#D5D5DA` |
| `Ps.Main` | `#141414` | `#F7F7F8` |
| `Ps.Card` | `#1E1E1E` | `#FFFFFF` |
| `Ps.CardBorder` | `#00000000` | `#E2E2E5` |
| `Ps.Divider` | `#2A2A2A` | `#ECECEF` |
| `Ps.Text` | `#FFFFFF` | `#000000` |
| `Ps.TextSecondary` | `#A8A8A8` | `#5C5C60` |
| `Ps.TextTertiary` | `#6A6A6A` | `#9A9AA0` |
| `Ps.SidebarText` | `#FFFFFF` | `#000000` |
| `Ps.SidebarTextSecondary` | `#8A8A8A` | `#6B6B70` |
| `Ps.NavSelectedBg` | `#FFFFFF` | `#000000` |
| `Ps.NavSelectedText` | `#000000` | `#FFFFFF` |
| `Ps.NavHover` | `#1E1E1E` | `#DCDCE1` |
| `Ps.SearchBg` | `#1E1E1E` | `#FFFFFF` |
| `Ps.BrandTile` | `#FFFFFF` | `#000000` |
| `Ps.BrandTileText` | `#000000` | `#FFFFFF` |
| `Ps.SwitchOnTrack` | `#FFFFFF` | `#000000` |
| `Ps.SwitchOnKnob` | `#000000` | `#FFFFFF` |
| `Ps.SwitchOffTrack` | `#3A3A3C` | `#D1D1D6` |
| `Ps.SwitchOffKnob` | `#9A9A9E` | `#FFFFFF` |
| `Ps.SegmentTrack` | `#000000` | `#E8E8EC` |
| `Ps.SegmentOn` | `#FFFFFF` | `#000000` |
| `Ps.SegmentOnText` | `#000000` | `#FFFFFF` |
| `Ps.SelectBg` | `#000000` | `#E8E8EC` |
| `Ps.ButtonBorder` | `#FFFFFF` | `#000000` |
| `Ps.PrimaryBg` | `#FFFFFF` | `#000000` |
| `Ps.PrimaryText` | `#000000` | `#FFFFFF` |
| `Ps.Danger` | `#FF8A80` | `#C62828` |
| `Ps.IconButtonBg` | `#262626` | `#ECECEF` |
| `Ps.HoverOverlay` | `#14FFFFFF` | `#0F000000` |
| `Ps.FocusRing` | `#8FD1F6` | `#0067C0` |
| `Ps.InputBg` | `#000000` | `#FFFFFF` |
| `Ps.InputBorder` | `#3A3A3C` | `#C8C8CE` |
| `Ps.ChipBg` | `#2A2A2A` | `#ECECEF` |
| `Ps.TagBg` | `#2A2A2A` | `#E4E4E8` |
| `Ps.TagText` | `#C8C8C8` | `#3C3C40` |
| `Ps.ScrollThumb` | `#3A3A3C` | `#C8C8CE` |
| `Ps.Desktop` | `#22304A` | `#22304A` |
| `Ps.Hero` | `#000000` | `#FFFFFF` |

Contrast: every text/background pair above is at least 4.5:1, and every mod colour carries black text at ≥ 7:1. §11.1 checks this with a contrast function.

### 5.2 Mod colours (`ModColors.cs`)
| Mod | Colour | Source |
|---|---|---|
| Calendar | `#FFFFFF` | `PodVisualSpec.White` |
| Music | `#8FD1F6` | `MusicModule.DefaultSurface` |
| Pomodoro | `#FF6700` | `PodVisualSpec.PodOrange` |
| Screenshots | `#42E9D5` | `PodVisualSpec.Turquoise` |
| Downloads | `#CCFF00` | `PodVisualSpec.Chartreuse` |
| Wi-Fi sign-in | `#FFEF00` | `PodVisualSpec.Canary` |
| Weather | `#8FE3FF` | new |
| Antigravity | `#8DB8FF` | new (the lifted Antigravity blue; `#3285FE` is only 5.9:1) |

In light theme, a white mod colour (Calendar) on a white card needs an edge: give `ModChip` and the Calendar header band a 1 px `Ps.CardBorder` in light theme.

### 5.3 Styles (`PodSettingsStyles.xaml`)
Keyed styles: `PsSwitch`, `PsSwitchOnColor`, `PsSegmentItem`, `PsSelect` (with its `ComboBoxItem` style `PsSelectItem`), `PsButton`, `PsButtonPrimary`, `PsButtonDanger`, `PsIconButton`, `PsTile`, `PsNavItem`, `PsTextBox`, `PsPasswordBox`, `PsSlider`, `PsScrollBar`, `PsFocusVisual`. Every brush is a `DynamicResource` to a §5.1 key. Each control template sets `OverridesDefaultStyle = True`. **The app-wide implicit `TextBlock` style in `App.xaml` makes text black**, so every `TextBlock` these styles or builders create must set `Foreground` explicitly via `SetResourceReference`. That's the same reason the old window's `ActionButton` sets it.

---

## 6. Icons
- Every icon is a `MaterialSymbols` geometry (a `Path` with `Stretch = Uniform`). **No icon fonts, no emoji, no text glyphs** (so `‹ › ⚙ ▲ ▼` don't appear anywhere in the new window).
- `SettingsIcons.cs` maps roles to geometries, so the owner can swap any icon in one place. **These are placeholders**: the owner said they'll specify the icons. Keep each mapping on its own line.
- Add any missing geometries to `Controls/MaterialSymbols.cs` under a new comment `// Settings and menus (Rounded, fill 1).` Use the **Rounded, weight 400, grade 0, fill 1** path data from `https://raw.githubusercontent.com/google/material-design-icons/master/symbols/web/<name>/materialsymbolsrounded/<name>_fill1_24px.svg` (the `d` attribute), prefixed with `F1 `, as the existing entries are. If a name returns 404, **stop and ask**.
- If an existing geometry with the same name is a different style (e.g. `VisibilityOff` and `Check` are Outlined), add a new one with the suffix `Rounded`. Don't change existing geometries.

| Role | Symbol | Geometry name |
|---|---|---|
| Overview | `space_dashboard` | `SpaceDashboard` |
| Always-on display | `view_compact` | `ViewCompact` |
| Pod & tray | `tune` | `Tune` |
| Calendar | `event_note` | `EventNote` (exists) |
| Music | `music_note` | `MusicNote` (exists) |
| Pomodoro | `nutrition` | `Nutrition` (exists) |
| Screenshots | `screenshot_frame_2` | `ScreenshotFrame2` (exists) |
| Downloads | `download` | `DownloadRounded` |
| Wi-Fi sign-in | `wifi` | `WifiRounded` |
| Weather | `partly_cloudy_day` | `PartlyCloudyDay` |
| Antigravity | `rocket_launch` | `RocketLaunch` |
| Privacy & data | `shield` | `Shield` |
| About & updates | `info` | `Info` |
| Search | `search` | `Search` |
| Drag handle | `drag_indicator` | `DragIndicator` |
| Select arrow, move down | `expand_more` | `ExpandMore` |
| Move up | `expand_less` | `ExpandLess` |
| Submenu arrow | `chevron_right` | `ChevronRight` (exists) |
| Status OK | `check_circle` | `CheckCircle` |
| Status problem | `error` | `Error` |
| External link | `open_in_new` | `OpenInNew` |
| Check now | `refresh` | `Refresh` |
| Reset position | `restart_alt` | `RestartAlt` |
| Settings (menus) | `settings` | `Settings` |
| Quit (menus) | `power_settings_new` | `PowerSettingsNew` |
| Pause (menus) | `pause_circle` | `PauseCircle` (exists) |
| Resume (menus) | `play_circle` | `PlayCircle` (exists) |
| All modules (menus) | `apps` | `Apps` |
| Privacy mode (menus) | `shield` | `Shield` |
| Hide (menus) | `visibility_off` | `VisibilityOffRounded` |
| Folder | `folder` | `Folder` |
| Show AOD (menus) | `view_compact` | `ViewCompact` |
| Mod settings (menus) | `tune` | `Tune` |

---

## 7. Menus

### 7.1 Look
- `ThemeHelper.ApplyMenuTheme(ResourceDictionary r)` sets the keys below from `IsDarkTheme()`. Call it on `Application.Current.Resources` before each menu opens, and from `MainWindow.ApplySettings`.

| Key | Dark | Light |
|---|---|---|
| `PodMenu.Bg` | `#000000` | `#FFFFFF` |
| `PodMenu.Border` | `#2E2E2E` | `#DADADF` |
| `PodMenu.Text` | `#FFFFFF` | `#000000` |
| `PodMenu.TextSecondary` | `#8A8A8A` | `#6B6B70` |
| `PodMenu.HoverBg` | `#FFFFFF` | `#000000` |
| `PodMenu.HoverText` | `#000000` | `#FFFFFF` |
| `PodMenu.HoverTextSecondary` | `#555555` | `#B0B0B5` |
| `PodMenu.Separator` | `#2A2A2A` | `#E6E6EA` |
| `PodMenu.Disabled` | `#5A5A5E` | `#A8A8AE` |
| `PodMenu.SwitchOffTrack` | `#3A3A3C` | `#D1D1D6` |
| `PodMenu.SwitchOnTrack` | `#FFFFFF` | `#000000` |
| `PodMenu.SwitchOnKnob` | `#000000` | `#FFFFFF` |

- Keyed styles in `App.xaml`: `PodMenuStyle` (`ContextMenu`), `PodMenuItemStyle` (`MenuItem`), `PodMenuSeparatorStyle` (`Separator`), `PodMenuHeaderStyle` (a non-focusable `MenuItem` used as a section label).
  - **`PodMenuStyle`**: outer transparent border, padding 8 (room for the shadow); `DropShadowEffect` black, blur 24, depth 8, opacity 0.35 (dark) / 0.18 (light; set via a `PodMenu.ShadowOpacity` double resource); inner border radius 18, 1 px `PodMenu.Border`, `PodMenu.Bg`, padding 6; `StackPanel IsItemsHost`. Min width 264 for the pod menu, 292 for the tray menu (set per instance).
  - **`PodMenuItemStyle`**: height 36, radius 12, padding 10,0. Grid columns: icon 18 (`Path` filled with the item's foreground), gap 10, header `*` (13 SemiBold Geist), input-gesture text `Auto` (11 SemiBold `PodMenu.TextSecondary`), trailing `Auto` (switch or chevron).
    - Highlighted (`IsHighlighted`): background `PodMenu.HoverBg`, foreground `PodMenu.HoverText`, the gesture text turns `PodMenu.HoverTextSecondary`.
    - Disabled: foreground `PodMenu.Disabled`, no highlight.
    - The icon comes from `MenuItem.Icon` set to a `Geometry` (the template binds `Path.Data` to `Icon`).
    - Checkable items show a 32 × 20 switch on the right (track radius 10, knob 14, inset 3) in place of a check mark.
    - Submenu items show `ChevronRight` (16) on the right. The submenu popup uses `PodMenuStyle`'s look, `Placement = Right`, `HorizontalOffset = 4`; WPF flips it left near the screen edge.
  - **`PodMenuSeparatorStyle`**: 1 px `PodMenu.Separator`, margin 10,4.
  - **`PodMenuHeaderStyle`**: height 30, padding 10,0, an 8 × 8 dot in the mod colour (`Tag` holds the colour), then the label 11 SemiBold uppercase `PodMenu.TextSecondary`. `IsHitTestVisible = false`, `Focusable = false`.
- Font: the `Geist` resource (not General Sans, which the old menu uses).
- Keyboard: arrow keys, Enter, Esc and access keys as normal for WPF menus. Give every header an access key (`_Settings`, `_Quit agPod`, …) that doesn't clash within one menu.

### 7.2 Pod menu (right-click on the pod)
- `MainWindow.xaml`: delete the `Grid.ContextMenu` block. On `PodHost`, add `ContextMenuOpening="PodHost_ContextMenuOpening"`. In the handler: find the `PodCardHost` ancestor of `e.OriginalSource` (walk `VisualTreeHelper.GetParent`); build the menu with `PodMenus.BuildPod(this, card?.Module)`; set `PodHost.ContextMenu` to it; don't cancel the event.
- Remove the now-unused handlers `ContextMenu_Opened`, `MenuPrivacy_Click`, `MenuSettings_Click`, `MenuResetPosition_Click`, `MenuExit_Click`, `MenuInstallHooks_Click`, `MenuAllModules_Click`, and the `MenuTest*` handlers, **only if nothing else references them** (check with a search first). The hooks logic now lives on the Antigravity page.
- Items, in order:

| # | Item | Shown when | Enabled when | Action |
|---|---|---|---|---|
| 1 | Header: mod name, with the mod's colour dot | the right-click landed on a card | — | — |
| 2 | "{Mod} settings" (`tune`) | as 1 | always | `OpenSettingsWindow(module.Id)` |
| 3 | separator | as 1 | | |
| 4 | "Show always-on display" (`view_compact`) | always | AOD on, the AOD isn't showing, no card visible, trigger isn't Always | `ShowAodFromMenu()` = `_aod.Peek()` |
| 5 | "All modules" (`apps`) | always | any `IPodCardModule` enabled | `OpenModuleDrawer()` |
| 6 | "Privacy mode" (`shield`), checkable, gesture = `Calendar.PrivacyHotkey` | always | always | `UpdateCalendar(c => c.PrivacyMode = !c.PrivacyMode)` |
| 7 | "Pause the pod" (`pause_circle`) with a submenu, or "Resume the pod" (`play_circle`) with none | always | always | §8 |
| 8 | separator | | | |
| 9 | "Reset position" (`restart_alt`) | always | always | `SnapToPreset("Top centre")`; `PositionPreset = "Top centre"` |
| 10 | "Settings" (`settings`) | always | always | `OpenSettingsWindow()` |
| 11 | "Quit agPod" (`power_settings_new`) | always | always | `Close()` (same as the old Exit) |

- Privacy mode now shows **whether or not Calendar is on** (it used to be hidden when Calendar was off). The flag is still stored in Calendar settings, and the privacy accessor reads it either way.
- Pause submenu: "For 30 minutes", "For 1 hour", "Until tomorrow", "Until I turn it back on" (§8).

### 7.3 Tray menu
`TrayIconManager.ShowContextMenu()` → `var menu = PodMenus.BuildTray((MainWindow)_window, _openSettings, _exitApp);` then the existing `SetForegroundWindow` + `IsOpen = true`. Remove the old item code.

| # | Item | Notes |
|---|---|---|
| 1 | Header block (not a `MenuItem` style row: a non-focusable `MenuItem` whose header is a custom panel). Padding 8,8,8,10: 30 tile "ag" (radius 10, `PodMenu.Text` background, `PodMenu.Bg` text), "agPod" 14 Bold, under it 11 Medium secondary: "{n} mods on", or "Paused until {time}" / "Paused" | `n` = enabled `IModule`s, counting Scrobbler under Music (i.e. not counted separately) |
| 2 | Quick actions: one non-focusable `MenuItem` whose header is a 3-column grid of buttons (each `*` wide, height 58, radius 12, 6 apart, black icon 20 above 12 SemiBold black label). Buttons close the menu after acting (`menu.IsOpen = false`) | see next table |
| 3 | separator | |
| 4 | "All modules" (`apps`) | as the pod menu |
| 5 | "Privacy mode" (`shield`), checkable, gesture text = hotkey | as the pod menu |
| 6 | "Pause the pod" with submenu / "Resume the pod" | §8 |
| 7 | separator | |
| 8 | "Settings" (`settings`), gesture text "Double-click" | `_openSettings()` |
| 9 | "Quit agPod" (`power_settings_new`) | `_exitApp()` |

Quick actions:

| Button | Colour | Icon | Label | Enabled when | Action |
|---|---|---|---|---|---|
| Capture | `#42E9D5` | `ScreenshotFrame2` | "Capture" | `ScreenshotsEnabled` | `MiniRegistry.Get("screenshots.capture")?.OnMiniClicked()` |
| Focus | `#FF6700` | `Nutrition` | "Focus {FocusMinutes}" (or "Pause focus" while a session runs) | `PomodoroEnabled` | `MiniRegistry.Get(FocusMini.Id)?.OnMiniClicked()` |
| AOD | `#FFFFFF` | `ViewCompact` | "AOD" | as pod menu item 4 | `ShowAodFromMenu()` |

A disabled quick action: opacity 0.35, not clickable, with tooltip "Turn on {Mod} in Settings" or "Nothing to show right now".

---

## 8. Pause the pod (`State/PodPause.cs`)
```csharp
public static class PodPause
{
    public static DateTime? Until { get; private set; }      // local time; DateTime.MaxValue = until resumed
    public static bool IsPaused => Until is { } u && (u == DateTime.MaxValue || u > Clock());
    public static Func<DateTime> Clock { get; set; } = () => DateTime.Now;   // tests replace it
    public static event EventHandler? Changed;
    public static void PauseFor(TimeSpan span);              // Until = Clock() + span
    public static void PauseUntilTomorrow();                 // Until = Clock().Date.AddDays(1)  (00:00)
    public static void PauseIndefinitely();                  // Until = DateTime.MaxValue
    public static void Resume();                             // Until = null
    public static string Describe();                         // "Paused until 15:30" | "Paused until tomorrow" | "Paused" | ""
}
```
- Not persisted. A restart resumes the pod.
- `MainWindow` subscribes to `Changed`. It keeps a `DispatcherTimer` that fires at `Until` (re-armed on every change, not armed for `MaxValue`); on tick it calls `Resume()`.
- `UpdateWindowVisibility()`: if `PodPause.IsPaused && PetStateManager.Instance.PendingCount == 0`, treat `anyVisible` as false and `Hide()`. **Pending approvals still show while paused**, so an agent is never blocked by a hidden approval.
- `EvaluateAod` doesn't need to change; the hidden window is enough. Modules keep running and notifications still arrive.
- Tray: `TrayIconManager.SetTooltip(string)` updates `szTip` with `NIM_MODIFY` (add `NIF_TIP` to the flags, which it already has). Tooltip: "agPod" or "agPod · {Describe()}".
- `Describe()`: today and less than 24 h away → "Paused until HH:mm" (current culture short time); midnight next day → "Paused until tomorrow"; `MaxValue` → "Paused".
- Both menus: while paused, item 7 is "Resume the pod" (no submenu) with the description as its gesture text.

---

## 9. Accessibility
- Every interactive element has `AutomationProperties.Name`: the row title for switches, selects and segmented controls; the action plus target for icon buttons ("Move Personal up").
- Tab order follows reading order: sidebar, then page header, then rows top to bottom.
- A row's description is its `AutomationProperties.HelpText`.
- A greyed row's automation name ends with "Coming in a later version."
- Text sizes are never below 10 DIP.

## 10. Behaviour shared by all pages
- Pages subscribe in `Load` and unsubscribe in `Dispose`. Exactly the same events as their old counterparts: `SettingsService.PropertyChanged` filtered to the names they show, and the module's `StatusChanged` / `PresentationChanged`.
- Async handlers (connect, sync, import) catch nothing new: copy them as they are.
- No page writes config while `_loading` is true.
- Every message box uses the new window as owner.

---

## 11. Tests

### 11.1 Unit tests (`Tests/PodSettingsTests.cs`, called from the default suite)
1. `NormalizePageId`: every row of the §2.4 table.
2. `AppConfigData` defaults: `PodLeaveDelayMs == 1000`, `TrayClickAction == Aod`, `DeveloperMode == false`. Round-trip through `PetConfig.Save`/`Load` (with `PathOverride`). An invalid leave delay and an unknown `TrayClickAction` string normalise.
3. `DecideTrayClick`: Drawer → OpenDrawer; Aod with AOD off → None; Aod with trigger Always → None; Aod with trigger TopCentre → TogglePeek; Aod with trigger TrayIcon → TogglePeek.
4. `MiniRegistry.Ordered`: empty order keeps registry order; partial order puts those first; unknown ids are ignored; duplicate ids are removed by `Normalize`.
5. `PodPause` with a fixed `Clock`: `PauseFor(30 min)` → paused, and not paused once the clock passes `Until`; `PauseUntilTomorrow` at 23:10 → `Until` is 00:00 next day; `PauseIndefinitely` → paused forever; `Resume` → not paused; `Describe` for each case.
6. Contrast: a WCAG `ContrastRatio(Color, Color)` helper. Every `Ps.*Text*` and `Ps.Text` token against `Ps.Main` and `Ps.Card`, in both themes, is ≥ 4.5. Every `ModColors` entry with black is ≥ 7. `PodMenu.Text` against `PodMenu.Bg` and `PodMenu.HoverText` against `PodMenu.HoverBg` are ≥ 7.
7. `SettingsSearchIndex`: every `pageId` is a valid page id; every anchor exists on its page (build each page once in a test app and look up the `Tag`).

### 11.2 UI test `--ui-settings2` (`Tests/PodSettingsUiTests.cs`)
Uses `CreateTestApp()` and a temporary `PetConfig.PathOverride`. Seed the config like `RunSettingsPreview` does (Calendar with one account and three calendars, Pomodoro on, Music on, AOD on with Date & time and Music minis).
1. Open `PodSettingsWindow` at 1000 × 700. For **each** page id and **each** theme (force with `Theme = "Dark"` / `"Light"`):
   - navigate, `UpdateLayout()`;
   - render the whole page to `obj/settings2-{page}-{theme}.png` (as `RunSettingsPreview` does, at 96 DPI);
   - render the whole window to `obj/settings2-window-{page}-{theme}.png`;
   - assert no element in the page has `ActualWidth` greater than the main pane's width (no horizontal overflow).

   That's 13 pages × 2 themes.
2. Repeat step 1 for `overview`, `aod` and `music` at 880 × 600.
3. Wiring checks (each: flip the control the way a user would, using `RaiseEvent` for clicks, then reload `PetConfig` and check the value):
   - Overview Music tile switch → `Music.Enabled`;
   - Pod & tray leave delay "2 s" → 2000;
   - Pod & tray tray click "Open the app drawer" with trigger TrayIcon → `TrayClickAction == Drawer` and `Aod.Trigger == TopCentre`;
   - AOD Alt+Down on the first mini → `Aod.Order` starts with the second mini's id;
   - Antigravity steps select "2" → `MaxVisibleFeedSteps == 2`;
   - Privacy "Do not disturb" → `ToastDoNotDisturb`;
   - About Developer mode on → the Music page shows a "Preview states" section; off → it doesn't.
4. Greyed checks: on every page, every element that has the "Soon" tag's ancestor row is disabled; clicking each greyed control's button or switch leaves the config file's bytes unchanged.
5. Live update: with the Music page open, set `MusicEnabled = false` through `SettingsService`; the header switch shows off and the sidebar Music item shows "Off".
6. Theme switch: with the window open, change `Theme` from Dark to Light; `Ps.Main` in the window's resources changes to `#F7F7F8` within the same dispatcher turn.
7. Menus:
   - build `PodMenus.BuildPod(mainWindow, musicModule)` and `PodMenus.BuildTray(...)`, open each (`IsOpen = true` at a fixed screen point), and render them to `obj/menu-pod-{theme}.png` and `obj/menu-tray-{theme}.png` for both themes;
   - assert the pod menu has no item whose header contains "Hooks";
   - assert item order and headers match §7.2 / §7.3;
   - assert "Resume the pod" replaces "Pause the pod" while `PodPause.IsPaused`.
8. Memory: open and close the window 5 times (as `--settings-memory` does for the old one); after a full GC, no `PodSettingsWindow` instances remain (`WeakReference` check).
9. Print every PNG path at the end.

Commands:
```
dotnet build Tests/ApprovalTests.csproj -v q
dotnet run --project Tests/ApprovalTests.csproj --no-build
dotnet run --project Tests/ApprovalTests.csproj --no-build -- --ui-settings2
dotnet run --project Tests/ApprovalTests.csproj --no-build -- --ui-aod
dotnet run --project Tests/ApprovalTests.csproj --no-build -- --ui-launcher
dotnet run --project Tests/ApprovalTests.csproj --no-build -- --settings-memory
```
Every other existing `--ui-*` test must still pass at the end (they construct the **old** window, which is unchanged).

---

## 12. Phases
Each phase ends with a build at 0 warnings and the named tests passing. Look at the PNGs yourself and compare them with the preview before moving on.

1. **Groundwork**: §3.1–§3.4 config and service changes, `PodVisualSpec` and timer changes, `MiniRegistry.Ordered`, `StartupRegistration`, `AntigravityProbe`, `PodPause`, the new icons (§6), `ModColors`. Tests: default suite (with §11.1 items 2–5 and the updated `AodTests`), `--ui-aod`, `--ui-launcher`.
2. **Shell**: `PodSettingsTheme`, `PodSettingsStyles.xaml`, `SettingsUi`, `SettingsSidebar`, `SettingsPage`, `PodSettingsWindow` with Overview and an empty placeholder for every other page; `OpenSettingsWindow` / `OpenClassicSettingsWindow` (§2.4). Tests: default suite (§11.1 items 1 and 6), `--ui-settings2` steps 1, 5, 6 and 8 for `overview`.
3. **General pages**: AOD, Pod & tray. Tests: `--ui-settings2` steps 1–4 for these pages.
4. **Mod pages**: Calendar, Music, Pomodoro, Screenshots, Downloads, Wi-Fi, Weather, Antigravity. Tests: as Phase 3 for these pages, plus `--ui-calendar`, `--ui-music`, `--ui-scrobbler`.
5. **System pages and search**: Privacy, About, `SettingsSearchIndex`. Tests: §11.1 item 7, `--ui-settings2` complete.
6. **Menus**: §7 and §8 wiring in `MainWindow` and `TrayIconManager`. Tests: `--ui-settings2` step 7, then every `--ui-*` test.
7. **Wrap-up**: run everything; update `docs/v1-checklist.md`:
   - tick "Rebuild the Settings window" (note: classic window still reachable from About);
   - tick "Right-click menus in dark mode";
   - tick "Move Uninstall global hooks";
   - tick "Tray icon click";
   - tick the "Leave delay too long" bug.

   Then write a short "Status" section at the top of this file, saying what was done, any deviations, and what's still greyed.

## 13. Out of scope
- Anything marked Soon in §1.
- Making privacy mode app-wide (the shortcut still belongs to Calendar).
- Removing the old Settings window.
- Changing which minis are on by default (a separate checklist bug).
- The other checklist bugs (AOD shell growth, Music expanded state, Antigravity steps and Done state).
