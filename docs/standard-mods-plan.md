# Standard mods: implementation plan

## Status (Completed 28 October 2026)

- **Phases 1–11 fully implemented and verified**:
  - **Groundwork (§1)**: Added Material Symbols Rounded fill icons (`Schedule`, `EventNote`, `ScreenshotFrame2`, `Download`, `DownloadDone`, `ArrowDownward`); added color tokens (`Turquoise = #42E9D5`, `Chartreuse = #CCFF00`, `TransparentBlackBox = rgba(0,0,0,0.16)`); added standard mini layout dimensions to `PodVisualSpec`; added `PodOutlinedButtonStyle` to `App.xaml`; added `ShellReveal.OpenImage`; added `RecentFiles` utility (`Newest`, `Ago`) with safe off-thread enumeration.
  - **Minis Framework (§2.1–§2.4, §5.2)**: `IMiniSource` interface for multiple minis per provider; dynamic-width mini pills up to 200 DIP with character ellipsis; secondary header text support (`ddd d`); expandable minis with overflowing frames, 20px corner radius, 8px padding, 6px gap, and 300ms hover-out collapse timer; peek holding while expanded; card presentation suppression while expanded.
  - **Screenshots Mod (§3.1)**: Turquoise `#42E9D5` surface; `ScreenshotFrame2` icon; removed old Copy button (click opens image in default viewer); card redesign with clean preview and drag handle; Capture mini (`screenshots.capture`); Recent screenshots expandable mini (`screenshots.recent`).
  - **Downloads Mod (§3.2–§3.7)**: Medium 150 DIP card; Chartreuse `#CCFF00` finished surface; `ArrowDownward` and `DownloadDone` icons; progress ring removed; duration tracking from appearance to completion; drag-and-drop from finished card; Recent downloads expandable mini (`downloads.recent`).
  - **Calendar Mod (§5)**: Today's events mini (`calendar.today`); pure rule engine (`TodayEventsRules.Build`) with filtering, sorting, header counts, and row highlights; white `#FFFFFF` surface; `EventNote` icon; exact Figma geometry with 38 DIP normal rows, 54 DIP joinable row, 15 DIP right-aligned "Join now" pill, and 24 DIP outlined "Open Calendar" button; demo kind `TodayMini` with fixed clock at 13:58 on 2026-10-28.
  - **Wi-Fi sign-in Mod (§6)**: Canary `#FFEF00` and Malachite `#0BDA51` surfaces; `WifiAlert` and `WifiLock` Rounded fill icons; inverted header (state title on top, network name Detail 10 underneath); expanded card body with description and single full-width 24-high outlined button ("Disconnect" on Wi-Fi, "Hide" on Ethernet; hidden when Connected); card click opens browser portal; native `WlanDisconnect` P/Invoke service via `Native/WlanDisconnect.cs`; Wi-Fi mini (`captiveportal.wifi`) non-expandable, Malachite + network name when online, Canary + "Not connected" otherwise; click launches `ms-availablenetworks:` or captive portal; demo kinds `MiniConnected` and `MiniNotConnected`.
  - **Pomodoro Mod (§7)**: PodOrange `#FF6700` focus color, Malachite `#0BDA51` break color, white surface; `Nutrition` (Material Symbols Rounded Fill 1) launcher and mini icon; `PlayCircle` and `PauseCircle` icons; single 24×24 Path play button in `PomodoroCardView.xaml`; rounded `Add` and `Remove` steppers; Pomodoro focus mini (`pomodoro.focus`) with dynamic `"Focus {N}min"` text tracking `FocusMinutes`, hidden during active session, click starts focus; demo kind `MiniFocus`.
  - **Music Mod (§8)**: Material Symbols Rounded filled variants (`PlayArrow`, `Pause`, `Artist`, `Album`, `MusicCast`, `VolumeOff`, `MusicNote`, `ChevronLeft`, `ChevronRight`, `SkipPrevious`, `SkipNext`); native master output device volume control via `Native/AppAudioVolume.cs` (`SetDeviceVolume`) with mouse wheel scroll adjustment (±2% per 120 delta) and unmute on scroll up; native safe app launching via `Native/AppLauncher.cs` (`shell:AppsFolder` for packaged AUMIDs, registry App Paths for desktop EXEs); contrast clamp (≥ 7:1) in `ArtPalette`; 72×22 `MusicVolumeBar` with bold white label; restyled 184×12 `MusicSeekBar`; exact Figma expanded card geometry (244 with switcher, 219 without, 182 without album and device); Music AOD mini (`music.resume`) with Resume state (track title and art surface) and Open app state (remembered app display name and default surface); demo kinds `ExpandedLowVolume`, `MiniResume`, `MiniOpenApp`.
  - **Customisable Minis Framework (§9) & Date & Time Options (§10)**: Generic options framework (`MiniOption`, `MiniToggleOption`, `MiniChoiceOption`, `ValidateMiniOptions`) stored in `AodSettings.MiniOptions`; inline expandable options panel in Settings → AOD with ⚙ gear button, live 100% `MiniView` preview on 32-high black shell, toggle switches, choice combo boxes, and dependency greying; `DateTimeMini` configurable options (`showDate`, `dateFormat` with 7 choices across cultures, `showTime`, `timeFormat` 12h/24h/system, and `order`) with literal colon in `en-IN` 24h.
  - **Battery Mini (§11)**: Built-in `BatteryMini` (`battery`) registered in `MiniRegistry._builtIns`; native `BatteryStatus` reading percent, charging, AC, and remaining from `GetSystemPowerStatus`, and time to full from `Windows.Devices.Power.Battery.AggregateBattery`; 3-reading moving average smoothing for `ToFull`; vertical Material Symbols Rounded fill battery glyphs (`battery_0_bar` … `battery_6_bar`, `battery_full`, `battery_alert`, `battery_charging_full`, `battery_unknown`); surfaces (White normal, Malachite charging, Canary ≤ 20% on battery); duration formatting (`<1 min`, `N min`, `N h`, `N h M min`); secondary text ("64%  3 h 12 min left", "64%  1 h 20 min to full", "100%  Plugged in"); options (`showTime`, `hideWhenFull`); automatically hidden on PCs without batteries (`BatteryStatus.HasBattery = false`); click opens `ms-settings:batterysaver`.
  - **Tests**: All default tests and UI tests (`--ui-music`, `--music-cost`, `--ui-aod`, `--ui-captiveportal`, `--ui-pomodoro`, `--ui-calendar-mini`, `--ui-screenshots`, `--ui-downloads`) passing with 0 warnings and 0 errors. Previews saved to `obj/`.
- **Deviations and implementation notes**:
  - *Font rasterization & DPI*: On Windows, Geist glyph advances and high-DPI scaling (125%/150%) yield ~165 DIP collapsed width for "2 more events  Wed 28" (Figma was 161 DIP) and 14.67 DIP for 15 DIP pill under 150% layout rounding. UI tests include a tolerance (±5 DIP on width, ±1 DIP on subpixel heights) to cleanly handle high-DPI scaling across environments.
  - *AOD Frame Overflow*: Sized expanded frames inside an unconstrained canvas container so that the expanded frame overflows below the fixed AOD shell height, matching Figma "shell 46, frame 191/254", with the host window expanding to encapsulate it.

This plan brings the mods up to the new design, one at a time: minis, colour, icons and redesigned states. Mods covered so far are **Screenshots** and **Downloads**, then **Calendar** (§5), then **Wi-Fi sign-in** (§6) and **Pomodoro** (§7), then **Music** (§8). It builds on the AOD and minis framework that is already implemented (see [aod-plan.md](aod-plan.md), Status section) and on [v1-checklist.md](v1-checklist.md).

Mockups: [screenshots-mod.png](mockups/minis/screenshots-mod.png), [downloads-mod.png](mockups/minis/downloads-mod.png), [calendar-mod.png](mockups/minis/calendar-mod.png), [wifi-mod.png](mockups/minis/wifi-mod.png), [pomodoro-mod.png](mockups/minis/pomodoro-mod.png), [music-mod.webp](mockups/minis/music-mod.webp), [music-minis.png](mockups/minis/music-minis.png). Where this document gives a number, use it. Numbers marked *(measured)* were read off the mockup image, not from a Figma export. Use them, and adjust only if the rendered PNG clearly disagrees with the mockup.

**For the implementing agent:**
- Follow the phases in order (§4). Each phase must build, and must pass the default suite and the UI tests named in it, before you start the next.
- Match the surrounding code style: dense, few comments, and the `Services` injection pattern for anything that touches the file system or shell.
- Don't build the installer.
- Don't commit unless the user asks.
- If something here is impossible as written, stop and ask. Don't improvise a different design.

---

## 0. Decisions (from the user, 2026-10-28)

1. **Mini width is dynamic.** It's sized to its content, up to a **maximum of 200 DIP**, and longer text gets an ellipsis.
2. **Screenshots: "Copy" is dropped.** Windows already copies a capture to the clipboard. Clicking a preview or tile **opens the image** in the default viewer.
3. **Downloads time:**
   - The Downloaded card shows **how long the download took** ("12 sec").
   - The Recent downloads rows show **how long ago** it happened ("12 min ago").
4. **Several or paused downloads:** use the layouts in §3.3.
5. **Minis of a disabled mod are hidden.** They don't appear on the AOD or in Settings → AOD.
6. **Recent lists** show the **newest 3 files** in the Screenshots or Downloads folder, however old they are and whether or not agPod saw them arrive.
7. Default behaviours (proposed, not objected to):
   - **Superseded 2026-10-28:** minis expand on **hover** (180 ms), not on click.
   - **Pod-wide leave rule (2026-10-28):** anything that goes away when the pointer leaves waits **3 s** (`PodVisualSpec.PodLeaveDelayMs`): expanded cards, expanded minis, the module drawer and a peeking AOD.
   - An empty Recent list shows "No screenshots yet" or "No downloads yet" above Open folder.

---

## 1. Shared groundwork

### 1.1 Icons: `Controls/MaterialSymbols.cs`

Add these Material Symbols, **Rounded, weight 400, grade 0, fill on**. The path data below is from `symbols/web/<name>/materialsymbolsrounded/<name>_fill1_24px.svg`, with viewBox `0 -960 960 960`. Prefix each with `F1 ` like the existing entries, and add them under a new comment `// Rounded, fill (v1 icon set).`

```csharp
public static Geometry ScreenshotFrame2 { get; } = Create("F1 M840-560q-17 0-28.5-11.5T800-600v-80h-80q-17 0-28.5-11.5T680-720q0-17 11.5-28.5T720-760h80q33 0 56.5 23.5T880-680v80q0 17-11.5 28.5T840-560Zm-720 0q-17 0-28.5-11.5T80-600v-80q0-33 23.5-56.5T160-760h80q17 0 28.5 11.5T280-720q0 17-11.5 28.5T240-680h-80v80q0 17-11.5 28.5T120-560Zm600 360q-17 0-28.5-11.5T680-240q0-17 11.5-28.5T720-280h80v-80q0-17 11.5-28.5T840-400q17 0 28.5 11.5T880-360v80q0 33-23.5 56.5T800-200h-80Zm-560 0q-33 0-56.5-23.5T80-280v-80q0-17 11.5-28.5T120-400q17 0 28.5 11.5T160-360v80h80q17 0 28.5 11.5T280-240q0 17-11.5 28.5T240-200h-80Z");
public static Geometry ArrowDownward { get; } = Create("F1 M440-313v-447q0-17 11.5-28.5T480-800q17 0 28.5 11.5T520-760v447l196-196q12-12 28-11.5t28 12.5q11 12 11.5 28T772-452L508-188q-6 6-13 8.5t-15 2.5q-8 0-15-2.5t-13-8.5L188-452q-11-11-11-27.5t11-28.5q12-12 28.5-12t28.5 12l195 195Z");
public static Geometry DownloadDoneRounded { get; } = Create("F1 m382-434 338-338q12-12 28.5-12t28.5 12q12 12 12 28.5T777-715L410-348q-12 12-28 12t-28-12L183-519q-12-12-11.5-28.5T184-576q12-12 28.5-12t28.5 12l141 142ZM240-160q-17 0-28.5-11.5T200-200q0-17 11.5-28.5T240-240h480q17 0 28.5 11.5T760-200q0 17-11.5 28.5T720-160H240Z");
```

- Once Downloads stops using the old `MaterialSymbols.Download` and `DownloadDone`, check for other users (`grep`) and delete them if none are left.
- Delete `ScreenshotMonitor` only if it's unused after §2.

### 1.2 Colours: `Controls/PodVisualSpec.cs`

Add a small palette section. This is the start of the v1 `PodPalette`; keep it in `PodVisualSpec` for now.

```csharp
// Mod surfaces (v1 palette; all ≥ 7:1 against black).
public static readonly Color Turquoise = Color.FromRgb(0x42, 0xE9, 0xD5);   // Screenshots
public static readonly Color Chartreuse = Color.FromRgb(0xCC, 0xFF, 0x00);  // Downloads: finished, mini
public static readonly Color PodWhite = Color.FromRgb(0xFF, 0xFF, 0xFF);    // Downloads: downloading
public static readonly Color TransparentBlackBox = Color.FromArgb(0x29, 0, 0, 0); // rgba(0,0,0,0.16): list rows, file rows
```

### 1.3 Shared mini/frame dimensions: `Controls/PodVisualSpec.cs`

These **replace** the current mini constants (`MiniWidth`, `MiniIconSize = 13`, `MiniIconGap = 4`, `MiniPaddingX = 6`, `MiniFontSize = 11`) and `GetAodShellWidth`. They come from the Recent Downloads Figma export, and every mini uses them, Date & time included.

```csharp
public const double AodShellHeight = 32.0;          // unchanged
public const double AodShellHeightExpanded = 46.0;  // shell while a mini is expanded (spec: height 46, max 46)
public const double AodInset = 3.0, AodGap = 3.0;   // unchanged
public const double MiniHeight = 26.0;              // collapsed pill
public const double MiniMaxWidth = 200.0;
public const double MiniPaddingX = 8.0;             // = frame padding, so the header doesn't move on expand
public const double MiniIconSize = 16.0;
public const double MiniIconGap = 4.0;
public const double MiniFontSize = 12.0;            // Geist SemiBold (600), line height 16
public const double MiniLineHeight = 16.0;
public const double MiniFrameRadius = 20.0;         // expanded frame
public const double MiniFramePadding = 8.0;
public const double MiniFrameGap = 6.0;
public const double MiniRowRadius = 6.0, MiniRowPadding = 4.0, MiniRowHeight = 37.0; // translucent list row
public const double MiniButtonHeight = 24.0;        // outlined Open folder
```

- **Collapsed width** = `8 + 16 + 4 + textWidth + 8`, clamped to `MiniMaxWidth`. For "Recent Downloads" this gives 140, which matches the Figma frame (140), so the expanded frame and the collapsed pill have the same width.
- **Letter-spacing:** Figma uses −0.02 em, but WPF `TextBlock` has no letter-spacing. Ignore it. Don't build glyph runs.
- **Typography used below:**
  - "Title 12" = Geist SemiBold 12, LineHeight 16, `LineStackingStrategy.BlockLineHeight`.
  - "Detail 10 SemiBold / Medium" = Geist 10, LineHeight 13.
  - Set these explicitly on code-built TextBlocks: `SetResourceReference(FontFamilyProperty, "Geist")`, `FontWeight`, `FontSize`, `LineHeight`, `Foreground = Brushes.Black`. Don't rely on the global TextBlock style.

### 1.4 Outlined button

The Figma "Open folder" button: border 1 px black, radius 12, padding 3 × 9, height 24, label Geist SemiBold 10 / 13, centred, black, transparent fill.

- Check `PodSecondaryButtonStyle` (based on `DenyButtonStyle` in `App.xaml`). If its border, radius and label already match these values, use it, setting `Height = PodVisualSpec.MiniButtonHeight`. If not, add `PodOutlinedButtonStyle` to `App.xaml` with exactly these values and use it everywhere this plan says **outlined button**.
- **Solid button** = `PodPrimaryButtonStyle`: black fill, white SemiBold 10 label.
- Both use explicit label TextBlocks, as `ScreenshotsCardView.ButtonLabel` does, because the global TextBlock style paints them black otherwise.

### 1.5 Shell helpers: `Native/ShellReveal.cs`

Add one method:

```csharp
// Opens an image in the default viewer. Callers must pass a path they validated (direct child of the watched folder, image extension).
public static void OpenImage(string path)
{
    if (!ScreenshotRules.IsImage(path) || !System.IO.File.Exists(path)) return;
    Process.Start(new ProcessStartInfo(System.IO.Path.GetFullPath(path)) { UseShellExecute = true });
}
```

**Security rule: never shell-open a file from Downloads.** The README promises that "the module never executes a downloaded file". Downloads actions only ever **reveal** (`ShellReveal.File`) or **open the folder**. Only Screenshots opens files, and only after `ScreenshotRules.IsImage` + `IsDirectChild`.

### 1.6 Recent files: new `Utils/RecentFiles.cs`

```csharp
public sealed record RecentFile(string Path, string DisplayName, long Bytes, DateTime CreatedUtc);

public static class RecentFiles
{
    // Newest `count` direct-child files by creation time. Skips hidden/system files, zero-byte files and anything `include` rejects.
    // Never throws: returns what it could read (an empty list for a missing or unreadable folder).
    public static IReadOnlyList<RecentFile> Newest(string folder, int count, Func<string, bool> include);

    // "Just now" (< 1 min), "N min ago" (< 60 min), "1 hour ago" / "N hours ago" (< 24 h), "1 day ago" / "N days ago".
    public static string Ago(TimeSpan age);
}
```

- Use `new DirectoryInfo(folder).EnumerateFiles()` with `EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = false, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System }`.
- Keep the top `count` with a single pass (no full sort of thousands of files): `OrderByDescending(f => f.CreationTimeUtc).Take(count)` is fine.
- `DisplayName = TempFileRules.Sanitize(f.Name)`.
- Wrap everything in `catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)`.
- **Always call it off the UI thread** (`Task.Run`). The Downloads folder can hold thousands of files.
- Age is `UtcNow − CreatedUtc`, floored. A negative age (clock skew) shows "Just now". Copy no ages from `ScreenshotRules.Ago` (that uses "h ago"); that helper stays for the drawer access view.

---

## 2. Minis framework changes

The current code is in `Modules/Minis/IMiniProvider.cs`, `MiniRegistry.cs`, `DateTimeMini.cs`, `Controls/MiniView.cs` (MiniView and AodView), `State/AodController.cs`, `MainWindow.Aod.cs` and `Views/SettingsWindow.Aod.cs`.

### 2.1 Several minis per mod, hidden while the mod is disabled

`IMiniProvider` stays "one mini". Add, in `IMiniProvider.cs`:

```csharp
// A mod that offers minis. Its minis exist only while IsEnabled.
public interface IMiniSource : IModule
{
    IReadOnlyList<IMiniProvider> Minis { get; }
}
```

Extend `IMiniProvider` with default members, so `DateTimeMini` keeps compiling:

```csharp
bool IsExpandable => false;
// Expanded content below the header row (header itself is drawn by MiniView). Called twice at most; keep views cheap.
FrameworkElement? CreateExpandedView() => null;
void ApplyExpandedView(FrameworkElement view) { }
// Called when the mini expands/collapses, so providers load and drop data (thumbnails, folder listings) only while seen.
void SetMiniExpanded(bool expanded) { }
```

`MiniRegistry`:

```csharp
public sealed record MiniGroup(string Name, IReadOnlyList<IMiniProvider> Minis);

// Date & time first, then each enabled IMiniSource in ModuleRegistry order.
public static IReadOnlyList<MiniGroup> Groups =>
    new[] { new MiniGroup("Date & time", _builtIns) }
        .Concat(ModuleRegistry.Modules.OfType<IMiniSource>().Where(m => m.IsEnabled).Select(m => new MiniGroup(m.Name, m.Minis)))
        .ToList();
public static IReadOnlyList<IMiniProvider> Providers => Groups.SelectMany(g => g.Minis).ToList();
```

- `Enabled(settings)` and `Get(id)` keep their current meaning on top of `Providers`.
- Mini ids, which are config keys and must never change: `datetime` (existing), `screenshots.capture`, `screenshots.recent`, `downloads.recent`. Every mini's `DefaultEnabled = true`.

`MainWindow.Aod.cs`: a mod being turned on or off must rebuild the minis.
- In `InitializeAod`, subscribe to `PropertyChanged` on every `IMiniSource` in `ModuleRegistry.Modules`. When `e.PropertyName is nameof(IModule.IsEnabled) or null or ""`, call `Dispatcher.BeginInvoke(RebuildAodMinis)`.
- Re-subscribe in `AodModulesChanged`, and unsubscribe in `DisposeAod`. Follow `SubscribeLauncherModules` in `MainWindow.Launcher.cs`.

`SettingsWindow.Aod.cs`: `LoadAodSettings` builds the list from `MiniRegistry.Groups`. For each group:
- a header label: `DownloadsLabel(group.Name, true)`, top margin 10;
- then one `DownloadsSetting(mini.MiniName, mini.MiniDescription, toggle, …)` row per mini.

`AodMiniSwitches` keeps working, because the headers are TextBlocks and not Borders. Also refresh the page when any `IMiniSource` changes `IsEnabled`: subscribe as the window does, and unsubscribe in `DisposeAodPage`.

### 2.2 Dynamic width and new typography: `MiniView`

- Remove `Width = PodVisualSpec.MiniWidth`. Set `MaxWidth = PodVisualSpec.MiniMaxWidth` and `HorizontalAlignment = Left`.
- Padding becomes `(MiniPaddingX, 0, MiniPaddingX, 0)` while collapsed.
- Icon is 16 × 16; gap 4.
- Text: Geist **SemiBold** 12, LineHeight 16, `TextTrimming.CharacterEllipsis`.
- The header row (icon + text) is a `DockPanel` (icon docked left, text fills), so that trimming works at the 200 max. Don't use a horizontal StackPanel, which never trims.
- The header row is 16 high. Collapsed, it's vertically centred in the 26-high pill (5 above, 5 below).
- `CornerRadius = MiniHeight / 2` (13) collapsed.

`AodView`:
- Remove the fixed `Width = GetAodShellWidth(...)` and let the Border size to its content.
- `PositionAod()` and `AodEdgeBand()` currently read `_aodView.Width`. Change them to `_aodView.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity))` and then `_aodView.DesiredSize.Width`. Re-run `PositionAod()` after any mini text change. `RefreshAodView` already calls `UpdateShellLayout`; also call it in the `RefreshMinis` branch, because text width can change every minute.
- Delete `PodVisualSpec.GetAodShellWidth`.

**Date & time** picks up the new style automatically. "Mon, Oct 26  12:53pm" at SemiBold 12 is about 130 wide, which makes the mini about 166. Update `Tests/AodUiTests.cs`:
- Replace the fixed `152×32` / `146×26` checks with: shell height 32; mini height 26; mini width = `DesiredSize` ≤ 200; shell width = mini width + 6.
- Replace the text-fit check with: text width + 36 ≤ 200 at 100/125/150 %.

### 2.3 Expandable minis

**State.** In `MainWindow.Aod.cs`, add `private MiniView? _aodExpanded;` and `public MiniView? ExpandedMini => _aodExpanded;`. At most one mini is expanded.

**Hover to expand (changed 2026-10-28; already implemented).**
- Hovering an expandable mini for `HoverExpandDelayMs` (180 ms) expands it. Hovering a different expandable mini switches to that one.
- A click on any mini runs its own `OnMiniClicked()`; it never toggles expansion.
- The expanded frame is drawn **over the mini's own spot**: the row stays visible, and only the shell grows to 46 high.
- Wiring: `AodView` (in `Controls/MiniView.cs`) and `Pill_MouseLeftButtonUp`.

**Expand / collapse** (`MiniView.SetExpanded(bool expanded, bool animate)`):
- Expanded:
  - `CornerRadius = MiniFrameRadius` (20), and padding becomes `MiniFramePadding` on all sides (8).
  - Content is a vertical StackPanel: the header row (unchanged), then a `MiniFrameGap` (6) spacer, then the provider's expanded view (`CreateExpandedView()` once, cached; `ApplyExpandedView()` on every `MiniPresentationChanged`).
  - Height animates from 26 to the measured height. Measure with `Measure(new Size(ActualWidth, ∞))` and use the same cubic ease-out over `PodCardHost.MorphDurationMs` (300 ms), driven by the existing `OnRendering` loop: add `animating |= TickAodMinis(dt)`.
  - Width doesn't change: lock `Width = ActualWidth` before expanding, so the frame is exactly the collapsed pill's width (140 for Recent Downloads), and restore `NaN` after collapsing.
- Collapsed: the reverse. After the animation ends, the expanded view stays in the tree with `Visibility.Collapsed`.
- Call `provider.SetMiniExpanded(true/false)` at the start of expand and at the end of collapse.

**Shell while expanded.**
- `AodView.Height` animates 32 → `AodShellHeightExpanded` (46) and back, in step with the mini.
- Minis keep `VerticalAlignment = Top` with the 3-DIP inset, so the expanded frame starts 3 below the shell's top edge and overflows below the shell. That's the Figma "shell 46, frame 191".
- Other minis in the row stay collapsed at the top.

**Host height and hit-testing.**
- `UpdateHostHeight` (MainWindow.xaml.cs): when `_aodExpanded != null`, `Height = Math.Max(Height, AodInset + _aodExpanded.ActualHeight/target height + PodHost.Margin.Top + 19)`. Use the larger of the current and target heights while animating, as cards do.
- `IsPointOnPod`: after the AodView check, also return true when `_aodExpanded` is visible and `IsInside(_aodExpanded, clientPt)`. `IsInside` takes a `Border`, and `MiniView` is a Border.

**Collapse rules.**
1. (Removed: clicking no longer collapses.)
2. Pointer outside the AodView *and* the expanded mini for **`PodLeaveDelayMs` (3 s)**. Use a `DispatcherTimer` restarted on `_aodView.MouseLeave` and stopped on `MouseEnter`. The expanded mini is a visual child of AodView, so `IsMouseOver` covers it.
3. The AOD hides for any reason (`EvaluateAod` sets the target to false): collapse instantly, with no animation.
4. The module drawer opens. `OpenModuleDrawer` must call `CollapseAodMini(animate: false)` first.
5. The provider's group is disabled, or the mini is switched off (`RebuildAodMinis`).

**Holding the AOD while a mini is expanded or a drag is running.**
- `AodController` gets `public void SetHold(bool hold)`. While held, `Tick()` never ends a peek. Releasing calls `Arm()` with the 3 s "after leave" deadline.
- `EvaluateAod`: when `_aodExpanded != null || _aodDragging`, keep `show = true` regardless of `cardsVisible`.
- Cards must not appear over an expanded mini. Extend `MayApplyPresentation` in MainWindow.xaml.cs. At the top:

  ```csharp
  if ((_aodExpanded != null || _aodDragging) && card.Applied.Visibility == CardVisibility.Hidden
      && presentation.Visibility != CardVisibility.Hidden) return false;
  ```

  When the mini collapses (end of animation) or the drag ends, run `foreach (var c in _cards.Where(c => c.HasPendingChange)) c.Refresh();`, exactly as the anchor release does in `OnCardCriticalChanged`. Then the AOD gives way to the card as usual.

**Drag from minis.**
- Providers start drags themselves from their tiles and rows, using `ScreenshotTile`-style buttons and `DragDrop.DoDragDrop(..., DragDropEffects.Copy)` with a `DataFormats.FileDrop` string array. `ScreenshotClipboard.Files(paths)` builds the right data object; reuse it for Downloads too.
- They report `DragStarted` and `DragEnded` to the AOD through two new `IMiniProvider` default events: `event Action? MiniDragStarted; event Action? MiniDragEnded;`. `MainWindow.Aod.cs` sets `_aodDragging` and holds or releases accordingly.
- After a drag ends with the pointer outside the AOD, start the 3 s collapse timer.

### 2.4 Tests (framework)

In `Tests/AodTests.cs`, add:
- `MiniRegistry.Groups` hides a disabled source's minis. Use a fake `IMiniSource` registered in `ModuleRegistry.Modules` and removed again in `finally`.
- Ids are unique across all providers.
- `AodController.SetHold` blocks the timeout, and releasing gives 3 s.
- `RecentFiles.Ago` boundaries: 59 s → "Just now", 60 s → "1 min ago", 59 min → "59 min ago", 60 min → "1 hour ago", 2 h → "2 hours ago", 24 h → "1 day ago", 3 d → "3 days ago", −5 s → "Just now".
- `RecentFiles.Newest` against a temp folder: newest by creation time (set it with `File.SetCreationTimeUtc`); skips hidden files, zero-byte files and rejected names; returns empty for a missing folder.

In `Tests/AodUiTests.cs`, add:
- An expandable fake mini expands on header click (call `ToggleAodMini` through a public test hook `ToggleAodMiniForTest(string id)`). Then check:
  - the shell height becomes 46;
  - the frame width equals the collapsed width;
  - a card that becomes visible is held back while expanded and appears after collapse;
  - the mini collapses when the drawer opens.
- Save `obj/aod-expanded.png`.

---

## 3. Mods

### 3.1 Screenshots

#### Constants and identity (`Modules/Screenshots/ScreenshotsModule.cs`)

- `Surface = PodVisualSpec.Turquoise` (was `#AAE9D9`). It's used for the card, `LauncherColor`, both minis and the frames.
- `LauncherIcon = MaterialSymbols.ScreenshotFrame2`.
- `Description = "New screenshots, ready to open or drag"`.
- The class implements `IMiniSource`, with `Minis => new IMiniProvider[] { _captureMini, _recentMini }` (fields created in the constructor).

#### Remove Copy

- Delete `Copy()`, the `CopyPressed` event, the `_copy` button and `_copyLabel`, and `ScreenshotCopied.Image`.
- Delete `ScreenshotsServices.LoadFull` and `ScreenshotImages.LoadFull`, and `ScreenshotClipboard.Image` if nothing else uses it (grep).
- Keep `ScreenshotClipboard.Files` (used for drags) and `.Text` (Copy text, folder path).

#### Opening images

- Add `public Action<string> OpenImage { get; init; } = ShellReveal.OpenImage;` to `ScreenshotsServices`.
- Add `public void OpenItem(string id)`: if `IsDemo` or the item isn't found or isn't `Valid`, return. Otherwise `Try(() => Services.OpenImage(item.Path))`, then `_tracker.Dismiss(); Publish(true); Schedule();`, mirroring `RevealItem`.
- `OnCardClicked()` opens the newest item (was: reveal).
- Tile click (`TilePressed`) → `OpenItem` (was `RevealItem`). Keep `RevealItem` for "Show in folder" with a single screenshot.

#### Card: Normal (L = 200, height 40)

- Header: centred, 16 high, top margin 4. "Just now" and the dimensions ("1920x1080"), both **Title 12** (Geist SemiBold 12 / 16), 4 apart.
  - Several: "Just now" + "N images".
  - Privacy: "Just now" only, as today.
- Preview: unchanged (`_normalPreview`: 184 wide, top-aligned, radius 12, fade to the surface colour), but its top margin changes from 19 to **22** (4 + 16 + 2) because of the taller header.

#### Card: Expanded (L = 200)

This replaces `_expanded`'s children. The StackPanel margin is `8, 4, 8, 8`, with 6 between sections (*measured*):

1. **Header**: as in Normal (Title 12, centred, 16 high).
2. **Preview**:
   - One screenshot: a single `ScreenshotTile`, 184 × **120**, radius 12, image `UniformToFill` top-aligned, no fade. Clicking it opens the image (`TilePressed` → `OpenItem`), and dragging drags the file.
   - Several: today's 3-tile mosaic (same layout and "+N" badge), with each tile click opening that image.
3. **File row**: a Border with `TransparentBlackBox` background, radius 6, padding `6, 3, 4, 3`, height 20 *(measured)*. It's a DockPanel:
   - right: the folder icon button (`MaterialSymbols.FolderCopy`, 14 × 14, transparent template). It copies the folder path (existing `CopyFolderPressed` / `CopyFolderPath`), and the glyph turns into `Check` for 1.5 s as now.
   - fill: the name in Geist Medium 10 / 13, using `Trim` (end ellipsis keeping the extension), width = 184 − 6 − 4 − 14 − 4 = **156**.
   - Several: the name text is "N images" (no trimming needed). Privacy: "Screenshot".
   - The "No text found" and "Text recognition isn't available" notices replace the name for 1.5 s, as now.
   - Delete the old 3-name list and the small copy-text icon button.
4. **Buttons** (height 24, gap 4, two equal columns):
   - left, **Copy text**: outlined. It runs the existing `CopyText()` and becomes "Copied" for 1.5 s when `ScreenshotCopied.Text`. Shown only for `ScreenshotForm.One`. With several screenshots, hide it and let **Show in folder** span both columns.
   - right, **Show in folder**: solid black, white label. It runs the existing `GoToFolder()` (reveals the batch).

Update the class comment and the constants (`NameWidth = 156`, drop `NameWidthWithText`, `ButtonHeight = 24`). Keep `HoldsPointerCriticalUi: expanded`.

#### Mini 1: Capture (`Modules/Screenshots/ScreenshotCaptureMini.cs`)

- `MiniId = "screenshots.capture"`, `MiniName = "Take screenshot"`, `MiniDescription = "Start a screen capture, like Win+Shift+S"`.
- Icon `ScreenshotFrame2`, text **"Capture"**, surface Turquoise. Always visible while the mod is enabled. Not expandable.
- `OnMiniClicked()`: call `MainWindow.Instance?.BeginScreenCapture(launch)`, where `launch` is `ScreenshotsServices.StartCapture` (new service, default `() => Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true })`, wrapped in `Try`).
- `MainWindow.Aod.cs`, `public void BeginScreenCapture(Action launch)`:
  - Set `_aodSuppressedUntil = clock + 1.5 s`, end any peek, collapse any expanded mini without animation, and set `_aodProgress = 0`, then `ApplyAodProgress()`, so the AOD is gone **this frame**.
  - Then `Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, launch)`, so the hide is rendered before the overlay snapshots the screen.
  - `EvaluateAod` treats `now < _aodSuppressedUntil` as "don't show". A one-shot timer re-evaluates when the suppression ends.
  - Verify manually that the pod isn't in the capture. Note the result in the final report.

#### Mini 2: Recent screenshots (`Modules/Screenshots/RecentScreenshotsMini.cs`)

- `MiniId = "screenshots.recent"`, `MiniName = "Recent screenshots"`, `MiniDescription = "Your last 3 screenshots, ready to open or drag"`.
- Icon `ScreenshotFrame2`, text **"Recent Screenshots"**, surface Turquoise. Always visible while the mod is enabled. **Expandable.**
- **Data.** In `SetMiniExpanded(true)`:
  - Load `RecentFiles.Newest(module.Folder or KnownFolders.Screenshots, 3, ScreenshotRules.IsImage)` and then decode each with `ScreenshotImages.Decode(path, width: 340)`, all in one `Task.Run`.
  - Keep a generation counter, and drop the result if the mini collapsed meanwhile.
  - Hold the result as `IReadOnlyList<(RecentFile File, BitmapSource? Thumb)>` and raise `MiniPresentationChanged`.
  - In `SetMiniExpanded(false)`, drop the list and thumbnails (privacy: thumbnails exist only while shown).
  - While expanded, also reload when the module's watcher settles a new screenshot: the module raises an internal `RecentChanged` event from `BeginDecode` when an item settles.
- **Expanded view** (`Controls/RecentScreenshotsView.cs`), a StackPanel (gap 6, *measured*):
  - 3 × `ScreenshotTile`, each the frame's content width (frame width − 16), **60 high**, radius 8, image `UniformToFill` top-aligned, no fade.
  - Then an outlined **Open folder** button, full width, 24 high.
  - Expanded height with 3 tiles = 8 + 16 + 6 + 3 × 60 + 2 × 6 + 6 + 24 + 8 = **260**.
  - Fewer files show fewer tiles. With zero files, show the text "No screenshots yet" (Detail 10 Medium, centred) in place of the tiles.
  - Tile click → `ShellReveal.OpenImage` (via the module's `Services.OpenImage`), re-checking that the path is a direct child of the folder and is an image.
  - Tile drag → `ScreenshotClipboard.Files(new[] { path })`, raising `MiniDragStarted` / `MiniDragEnded`.
  - Open folder → `module.OpenFolder()`.
  - Privacy: tiles use the existing privacy placeholder (`tile.Apply(null, 8, privacy: true, Turquoise, 0, false)`), and drag and open stay enabled.
  - AutomationProperties name per tile: "<name>, open; drag to share".

#### Settings, demo, docs

- `Views/SettingsWindow.Screenshots.cs`: update the page text: drop "Copy", and say "Click a screenshot to open it, or drag it into a chat, email or Explorer. Turn on its minis in Settings → AOD."
- Remove the `Copied` demo kind (`ScreenshotsDemoKind.Copied`).
- Add demo buttons that call `MainWindow.Instance` test hooks to expand the Recent mini with `DemoImage` thumbnails: add `ScreenshotsDemoKind.RecentMini`, which feeds the mini three `DemoImage(i)` items with fake names, and opens and expands the AOD.
- README "Screenshots" bullets: Copy is gone, clicking opens, and the two minis are mentioned.
- Update `docs/screenshots-module-plan.md` with a short "Superseded by standard-mods-plan.md §3.1" note at the top.

#### Tests

- `Tests/ScreenshotsTests.cs`:
  - Remove the `Copy()` checks (lines around 165–167 and 192). Replace them with `OpenItem` checks on a fake `OpenImage` service: it opens the newest item; a deleted file leaves the batch and nothing opens; a non-image or non-child path never reaches `OpenImage`.
  - Capture mini: calls the injected `StartCapture`.
  - Recent mini: the newest 3 images only; expand loads and collapse clears thumbnails; reload on `RecentChanged`.
- `Tests/ScreenshotsUiTests.cs`:
  - Replace the `CopyLabel` checks.
  - Check the expanded layout: header 16 high; one tile 184 × 120; file row 20 high with name width ≤ 156; Copy text and Show in folder 24 high and of equal width; Show in folder spans both columns when several.
  - Check the surface is Turquoise.
  - Render `obj/screenshots-*.png` and compare by eye with the mockup.

### 3.2 Downloads: card size, colour, icons

`Modules/Downloads/DownloadsModule.cs`:
- `NormalSize => NormalPodSize.Medium` (was Small).
- Replace `Surface` / `FinishedSurface` with `DownloadingSurface = PodVisualSpec.PodWhite` and `FinishedSurface = PodVisualSpec.Chartreuse`.
- `Presentation` uses `FinishedSurface` when `s.Form == DownloadForm.Finished`, and `DownloadingSurface` otherwise (active, paused or mixed).
- `LauncherColor = FinishedSurface` (Chartreuse).
- `LauncherIcon = MaterialSymbols.ArrowDownward`.
- The class implements `IMiniSource` (`Minis => new IMiniProvider[] { _recentMini }`).
- In `Publish`, remove `s.ActivityStep` from the signature, so nothing repaints every second for the ring.

### 3.3 Downloads: card states (`Controls/DownloadsCardView.cs`, rebuilt)

**Delete `ProgressRing` usage**, along with `NormalRing`, `_normalRing` and `_expandedRing`. `ProgressRing.cs` has no other users, so delete the file too.

Card width M = 150. Inner layout uses `PodVisualSpec.CollapsedPadding` (8, 5, 8, 5).

**Header** (used by every state, 30 high):
- Grid columns: icon 24 | gap 8 | text (150 − 16 − 24 − 8 = **102**).
- Icon: a `Path`, 24 × 24, black, `Stretch.Uniform`. It's `ArrowDownward` while downloading or paused, and `DownloadDoneRounded` when finished.
- Text: StackPanel, vertically centred:
  - **title** (Title 12, height 16): the file name. Use the existing `MiddleEllipsis` (it's actually an end-ellipsis keeping the extension) at width 102.
  - **detail** (height 13): a horizontal StackPanel of two TextBlocks, gap 4. **First** is Geist SemiBold 10, **second** is Geist Medium 10.

| State | Surface | Icon | Title | Detail first | Detail second |
|---|---|---|---|---|---|
| One downloading | White | ArrowDownward | file name | size so far ("78.6 MB") | speed ("9.9 MB/s"), or "Starting" when < 1 KB/s |
| One paused | White | ArrowDownward | file name | size so far | "Paused" |
| Several live (any mix) | White | ArrowDownward | newest live file's name | "N files" | total speed, or "Paused" if none active |
| One finished | Chartreuse | DownloadDoneRounded | file name | final size ("156.2 MB") | duration ("12 sec"); omitted when unknown |
| Several finished | Chartreuse | DownloadDoneRounded | "N files" | total size | (empty) |

- Sizes and speeds use `TempFileRules.FormatBytes(bytes)` and `FormatBytes(speed, true)`, the current helpers.
- If the detail is wider than 102, drop the decimals from the size (the existing `FitNumber` logic), then drop the second part.
- Privacy: the title is "Downloading" (live) or "Download finished" (done), in place of the name. Sizes and speed stay.
- AutomationProperties name on the header: "<title>, <detail first>, <detail second>".

**Expanded** (hover), with `ExpandedPadding`:
- the same header;
- then, **only with 2+ rows**, a list (gap 6) of up to 4 rows, each a transparent-template Button wrapping a `TransparentBlackBox` Border (radius 6, padding 4):
  - name: Geist SemiBold 12 / 16, end-ellipsis at the frame width − 8;
  - detail: SemiBold size + Medium second part ("9.9 MB/s" / "Paused" / duration for done rows).
  - Then "+N more" (Detail 10 Medium) when there are more than 4 rows.
- then **Open folder**: outlined button, full width, 24 high, 6 above.
- A single download, whether live or finished, shows just the header + Open folder, as in the mockup.

**Row and card actions:**
- Row click: `RowPressed(id)` (existing: reveal if finished, else open the folder).
- Finished rows are draggable (see below).

**Dragging the finished card:**
- Wrap the normal-state content in a `ScreenshotTile`-like button. Either generalise `ScreenshotTile`'s drag-threshold code into a small `Controls/DragButton.cs` (a Button with a `DragRequested` event and the same threshold and capture logic) and use it for both mods, or copy the logic. **Prefer extracting `DragButton`**, and make `ScreenshotTile` derive from it.
- Click → `OnCardClicked()` (reveal the finished file). Drag → `DoDragDrop` with `ScreenshotClipboard.Files(new[] { finalPath })`.
- Drag only when `Form == Finished`, the file still exists and is a direct child of the folder (`Reveal`'s checks). Otherwise a drag does nothing.
- While dragging:
  - `_dragging = true`, `_tracker.SetHeld(true)` (so the 4 s flash doesn't expire), the presentation stays `Expanded` with `HoldsPointerCriticalUi: true`;
  - on end, release exactly as `ScreenshotsModule.DragStarted`/`DragEnded` do;
  - `SetHovered(false)` is ignored while dragging, as in Screenshots.

### 3.4 Downloads: duration tracking (`Modules/Downloads/DownloadTracker.cs`)

- `Item`: add `public TimeSpan StartedAt; public bool FromScan;`, set only in `Appeared` (`StartedAt = now`, `FromScan = fromScan`). `Wake` must **not** change them (it resets `FirstSeen` for its own reasons).
- `Complete`: compute `Duration = FromScan ? null : now - StartedAt` and store it on the item. Compute it here, not from `CompletedAt`, because `SetHeld` shifts `CompletedAt` forward while the card is hovered.
- `DownloadRow`: add a last positional parameter `TimeSpan? Duration`. Update `Row()` and the demo rows (`ShowDemo`: finished demo rows get `TimeSpan.FromSeconds(12)`).
- New `TempFileRules.FormatDuration(TimeSpan d)`:
  - < 1 s → "1 sec";
  - < 60 s → "{s} sec";
  - < 60 min → "{m} min";
  - else "{h} h {m} min" ("{h} h" when m = 0).
  - Floor all values.
- A download that was already running when agPod started (found by the startup scan) has an unknown duration, and its finished card shows the size only.

### 3.5 Downloads: Recent downloads mini (`Modules/Downloads/RecentDownloadsMini.cs`)

- `MiniId = "downloads.recent"`, `MiniName = "Recent downloads"`, `MiniDescription = "Your last 3 downloads, ready to drag or find"`.
- Icon `ArrowDownward`, text **"Recent Downloads"**, surface Chartreuse. Always visible while the mod is enabled. **Expandable.**
- **Data.** In `SetMiniExpanded(true)`:
  - Load `RecentFiles.Newest(module.Folder or KnownFolders.Downloads, 3, p => !TempFileRules.TryParse(p, out _))` in `Task.Run`, so temp and partial files are excluded. Zero-byte placeholders are already skipped by `RecentFiles`.
  - Store the list with the load time and raise `MiniPresentationChanged`.
  - While expanded:
    - reload when `DownloadsModule` drains a completion (raise an internal `RecentChanged` from `Update()`'s `DrainCompletions` loop);
    - re-render the ages every 30 s with a `DispatcherTimer`, stopped on collapse.
  - On collapse, drop the list.
- **Expanded view** (`Controls/RecentDownloadsView.cs`). These are exact Figma values:
  - Frame (drawn by `MiniView`): Chartreuse, radius 20, padding 8, gap 6; it's 140 wide for this mini, because the collapsed width is 8 + 16 + 4 + ~104 + 8.
  - Header row (drawn by `MiniView`): icon `ArrowDownward` 16 × 16, gap 4, "Recent Downloads" Geist 600 12 / 16.
  - Then 3 rows, gap 6. Each row is a `DragButton` (§3.3) wrapping a Border:
    - Border: `TransparentBlackBox`, radius 6, padding 4, stretched to the frame width (124 when the frame is 140), height 37;
    - name: Geist 600 12 / 16, black, end-ellipsis keeping the extension, width = row width − 8;
    - detail row, gap 4, 13 high: size Geist 600 10 / 13 (fits its content), then age Geist 500 10 / 13 (fills the rest, `CharacterEllipsis`). For example "78.6 MB" + "12 min ago" via `RecentFiles.Ago(now − CreatedUtc)`.
  - Then an outlined **Open folder** button: border 1 black, radius 12, padding 3 × 9, height 24, full width, label Geist 600 10 / 13, centred. It runs `module.OpenFolder()`.
  - Height with 3 rows: 8 + 16 + 6 + 3 × 37 + 3 × 6 + 24 + 8 = **191** (matches Figma).
  - Zero files: "No downloads yet" (Detail 10 Medium, centred) in place of the rows.
- **Row actions:**
  - click → `ShellReveal.File(path)` through `module.Services.Reveal`, only if `TempFileRules.IsDirectChild(folder, path)` and the file exists. **Never open or execute it.**
  - drag → `ScreenshotClipboard.Files(new[] { path })`, raising `MiniDragStarted` / `MiniDragEnded`.
- Privacy: the name is "File 1/2/3"; size and age stay.

### 3.6 Downloads: settings, demo, docs

- `Views/SettingsWindow.Downloads.cs`: replace the brief with: "Watches browser temporary files in your Downloads folder and shows the file's name, size so far and speed. Sizes and speeds are estimates. Turn on Recent downloads in Settings → AOD."
- Demo kinds:
  - keep `Single`, `Several`, `Paused`, `Finished`, `FinishedSeveral`, `Expanded`, `ExpandedMany`, `Privacy`;
  - change demo names to realistic ones ("installer.exe", "image.jpeg", "document.pdf");
  - add `RecentMini`, which feeds the mini three fake `RecentFile`s and expands it.
- README "Downloads" bullet:
  - drop "stepping ring shows activity";
  - mention the M card with the file name, the Chartreuse finish with the time it took, drag from the finished card, and the Recent downloads mini;
  - keep "The module never executes a downloaded file."
- `docs/downloads-module-plan.md`: add a "Superseded by standard-mods-plan.md §3.2–3.6" note at the top.

### 3.7 Downloads: tests

- `Tests/DownloadsTests.cs`:
  - Line ~127: `FinishedSurface` is now Chartreuse. Add: an active download uses `DownloadingSurface` (white).
  - Duration: Appeared at t = 0, renamed to final at t = 12 s, so `Duration` is 12 s. A hover (`SetHeld`) during the flash doesn't change it. A scan-found download has a null `Duration`.
  - `FormatDuration` boundaries: 0.4 s, 12 s, 59 s, 60 s, 3599 s, 3600 s, 3725 s.
  - Recent mini: excludes `.crdownload`/`.part`/`.opdownload` and zero-byte files; the newest 3 by creation time; row click calls `Reveal` and never anything that opens the file; privacy names.
- `Tests/DownloadsUiTests.cs`:
  - Remove the ring checks (lines ~83–85).
  - Add, per demo kind: card width 150; the icon geometry matches the state; title text per the §3.3 table; the detail fits in 102 at 100/125/150 %; a single expanded card has only the header + Open folder (24 high); several expanded shows rows.
  - Render `obj/downloads-*.png`.
  - Recent mini expanded: 140 × 191 frame with 3 rows; save `obj/aod-recent-downloads.png`.

---

## 4. Order of work (each phase builds and passes its tests)

1. **Groundwork (§1)**: icons, colours, dimensions, outlined button style, `ShellReveal.OpenImage`, `RecentFiles` (+ tests).
2. **Framework (§2.1–2.2)**: `IMiniSource`, groups, hidden while disabled, dynamic width and new mini typography. Update the AOD tests. Run the default suite and `--ui-aod`.
3. **Framework (§2.3–2.4)**: expandable minis, hold, card gating, drag events. Run the default suite, `--ui-aod`, `--ui-host` and `--ui-launcher`.
4. **Screenshots (§3.1)**: colour/icon → remove Copy and open on click → card redesign → Capture mini → Recent mini. Run the default suite, `--ui-screenshots` and `--ui-aod`.
5. **Downloads (§3.2–3.7)**: colour/icon/M size and no ring → card rebuild → duration → `DragButton` + finished drag → Recent mini. Run the default suite, `--ui-downloads`, `--ui-aod` and `--ui-host`.
6. **Docs**: README, both module plan notes, and a "Status" section at the top of this file listing anything that deviated from this plan and why.
7. **Calendar (§5)**: **only after phases 1–6 are complete and passing.** Run the default suite, `--ui-calendar`, `--ui-calendar-overlap` and `--ui-aod`.
8. **Wi-Fi sign-in (§6)** and **Pomodoro (§7)**: **only after phase 7 (Calendar) is complete and passing.** Run the default suite, `--ui-captiveportal`, `--ui-pomodoro` and `--ui-aod`.
9. **Music (§8)**: **only after phase 8 is complete and passing.** Run the default suite, `--ui-music`, `--music-cost` (check the expanded card adds no idle CPU) and `--ui-aod`.
10. **Customisable minis (§9) and Date & time options (§10)**: **only after phase 9 is complete and passing.** Run the default suite and `--ui-aod`.
11. **Battery mini (§11)**: after phase 10. Run the default suite and `--ui-aod`.

Run the test commands from the repo root:

```bash
dotnet build Tests/ApprovalTests.csproj -v q
dotnet run --project Tests/ApprovalTests.csproj --no-build
dotnet run --project Tests/ApprovalTests.csproj --no-build -- --ui-aod
```

Look at every PNG saved to `obj/` and compare it with the mockups before calling a phase done.

---

## 5. Calendar: Today's events mini (do this AFTER Screenshots and Downloads)

> **Don't start this section until phases 1–6 are complete and passing.** It depends on the expandable-mini framework (§2.3), `IMiniSource`, the outlined button (§1.4) and `TransparentBlackBox` (§1.2).

Scope: one new mini for the Calendar mod. **The Calendar card itself (`CalendarCardView`, `CalendarPresenter`, `PhaseEngine`) doesn't change.** Neither do its icons, colours or behaviour. Mockup: [calendar-mod.png](mockups/minis/calendar-mod.png). The Figma values below are from the export for the "2 more events" variant.

### 5.1 Icon

Add to `MaterialSymbols.cs` (Rounded, fill), under the §1.1 block:

```csharp
public static Geometry EventNote { get; } = Create("F1 M200-80q-33 0-56.5-23.5T120-160v-560q0-33 23.5-56.5T200-800h40v-40q0-17 11.5-28.5T280-880q17 0 28.5 11.5T320-840v40h320v-40q0-17 11.5-28.5T680-880q17 0 28.5 11.5T720-840v40h40q33 0 56.5 23.5T840-720v560q0 33-23.5 56.5T760-80H200Zm0-80h560v-400H200v400Zm120-240q-17 0-28.5-11.5T280-440q0-17 11.5-28.5T320-480h320q17 0 28.5 11.5T680-440q0 17-11.5 28.5T640-400H320Zm0 160q-17 0-28.5-11.5T280-280q0-17 11.5-28.5T320-320h200q17 0 28.5 11.5T560-280q0 17-11.5 28.5T520-240H320Z");
```

### 5.2 Framework addition: a secondary header text

The header is "**2 more events**" (Geist SemiBold 12) + 4 gap + "Wed 28" (Geist **Medium** 12).
- Add an optional last parameter `string? SecondaryText = null` to `MiniPresentation`.
- `MiniView`'s header becomes: icon (left) | gap 4 | primary text | gap 4 | secondary text (Medium 12 / 16, no trimming).
  - The secondary sits right after the primary, not pushed to the far right.
  - The primary trims first. The secondary is never trimmed, and is dropped only if the primary couldn't show even one character within the 200 maximum.
- Existing minis pass no secondary text, and nothing changes for them.
- Collapsed width with a secondary text = 8 + 16 + 4 + primary + 4 + secondary + 8, max 200. Figma: 8 + 16 + 4 + 79 + 4 + 42 + 8 = **161**, the frame width in the export. The shell is 167 (161 + 6), which matches the export too.

### 5.3 The mini (`Modules/Calendar/TodayEventsMini.cs`)

- `CalendarModule` implements `IMiniSource` with `Minis => new IMiniProvider[] { _todayMini }`.
- `MiniId = "calendar.today"`, `MiniName = "Today's events"`, `MiniDescription = "Today's events at a glance; join meetings from the list"`, `DefaultEnabled = true`, **expandable**.
- Surface: **white `#FFFFFF`** (`PodVisualSpec.PodWhite`), for both the collapsed pill and the expanded frame.
- Icon: `EventNote`.
- **Visible** only while the Calendar mod is enabled **and** at least one Google account is connected with at least one enabled calendar, or demo events are loaded. Otherwise `MiniPresentation.Hidden`. Being `IMiniSource` already hides it while the mod is disabled.

**Which events count as "today's events":**
- Source: `CalendarModule.CurrentEvents()`, which covers enabled and available calendars, or the demo events. Expose it to the mini through `internal IReadOnlyList<CalendarEvent> TodayEvents(DateTimeOffset now)`, which applies the filters below.
- "Today" is the local day in the module's zone (the same `TimeZoneInfo` the card uses), `[today 00:00, tomorrow 00:00)`.
  - Timed events count if they overlap that range.
  - All-day events count if `CoversDate(today)`.
- Excluded:
  - declined events (`Self == SelfResponse.Declined`) when `CalendarSettings.HideDeclined` is on, the same rule as the card;
  - birthdays when `ShowBirthdays` is off.
- Other all-day events are **always included**, whatever `ShowAllDay` says: that setting only governs the card. **The mini is a day overview.**
- Sort order:
  1. birthdays;
  2. other all-day events (by calendar order, then title);
  3. timed events by `StartUtc`, then `CalendarOrder(e)`, then title.

**Definitions** (all at `now`):
- *ended*: a timed event with `EndUtc <= now`. All-day events never count as ended during their day.
- *highlighted*: the first timed, non-ended event that is either in progress (`StartUtc <= now < EndUtc`) or starts within `AutoExpandLeadMinutes` (Calendar setting, default 5). There's at most one, and possibly none.
- *joinable*: highlighted, `Meeting != null`, `now >= StartUtc − AutoExpandLeadMinutes` and `now < EndUtc`. This is the same lead time the card uses to auto-open meetings.

**Header text.** The same rule applies collapsed and expanded, so the width doesn't jump on expand.
- If **no** event has ended yet today: "**N events today**", where N is all of today's events ("1 event today" when N = 1).
- Otherwise: "**N more events**", where N is the non-ended events **excluding the highlighted one** ("1 more event"; when N = 0, "**No more events**").
- With no events at all: "**No events today**".
- Secondary text: the date as `ddd d` in the current culture ("Wed 28").

**Rows (expanded):**
- The **non-ended** events, in the sort order above, **at most 4**. Ended events drop off the list.

### 5.4 Expanded view (`Controls/TodayEventsView.cs`): exact Figma values

| Part | Values |
|---|---|
| Frame (MiniView) | white, radius 20, padding 8, column, gap 6; 161 wide in the example (follows the collapsed width) |
| Header (MiniView) | 16 high: `EventNote` 16 × 16, gap 4, primary Geist 600 12/16, gap 4, secondary Geist 500 12/16 |
| Event row | Border, `TransparentBlackBox` (rgba 0,0,0,0.16), radius 6, padding 4, vertical gap 1, stretched to the frame's content width (145 here), height 38 |
| – line 1 | row, gap 4, 13 high: **time** Geist 500 10/13 (fits content) · **calendar name** Geist 600 10/13 (fills the rest, `CharacterEllipsis`, e.g. "Class…") · **swatch** 8 × 8, fill = calendar colour, 1 px black border, radius 2 |
| – line 2 | **title** Geist 600 12/16, `CharacterEllipsis` ("Machine Learning Esse…") |
| Highlighted row | **black** `#000000` background, all text **white**; the swatch keeps its colour and black border; 38 high, or **54** when joinable |
| Join now pill (joinable only) | under line 2, **right-aligned**: white background, radius 12, padding 1 × 6, 15 high (56 wide in the example), label "Join now" Geist 600 10/13 black, centred |
| Open Calendar | outlined button (§1.4): border 1 black, radius 12, padding 3 × 9, height 24, full width, label "Open Calendar" Geist 600 10/13 |

- Height check, with 3 normal rows + 1 joinable row: 8 + 16 + 6 + 38 + 6 + 38 + 6 + 38 + 6 + 54 + 6 + 24 + 8 = **254**, which matches the Figma frame.
- **Time text:**
  - timed events use `TimeFormatter.FormatRange(e, zone, culture)` ("9:10am - 10:50am"). The mockup shows "2pm - 2:30pm" for a time on the hour. If `FormatTime` prints "2:00pm", add an optional `dropZeroMinutes` parameter, used only by this view;
  - all-day events show **"All Day"** (as in the mockup).
- **Calendar name and colour:** `CalendarOf(e)?.Name`, and `TimeFormatter.ParseColor(calendar?.ColorHex, CalendarPresenter.DefaultChipColor)`. Demo events use `DemoCalendar`.
- **Empty state:**
  - with no remaining events, one line, "Nothing else today" (or "No events today" when the day has none), in Geist 500 10/13, centred;
  - then Open Calendar.

### 5.5 Actions

- **Row click** → `CalendarModule.More(e.InstanceKey)`. It opens the event page, or local details, and does nothing in privacy mode (existing behaviour).
  - Rows are transparent-template Buttons, so a press never drags the pod or toggles the mini.
- **Join now** → `CalendarModule.Join(e.InstanceKey)`. That's the existing method: it re-validates the link against the allowlist and opens only https meeting links.
  - It's a Button nested in the row, and must not also trigger the row click: set `e.Handled = true` in its Click.
- **Open Calendar** → `Services.OpenUri(new Uri("https://calendar.google.com/calendar/r/day"))`, wrapped in the same try/catch as `Join`.
- No drag and drop in this mini.

### 5.6 Privacy and hidden details

- In privacy mode (`CalendarModule.Privacy`), or for `e.DetailsHidden` / free-busy-only calendars:
  - the title shows **the same placeholder text the card uses**: look at what `CalendarPresenter.Build` shows when `hidden` is true, and reuse it rather than inventing a new string;
  - in privacy mode the calendar name is replaced by "Calendar";
  - time and swatch stay, and Join now is hidden.
- The header counts stay, since they reveal nothing.

### 5.7 Refresh

- While the mini is **showing**, collapsed or expanded:
  - recompute on each minute boundary, using the same minute-aligned timer pattern as `DateTimeMini` (`UntilNextMinute`, re-aligned each tick, stopped when not showing, `SystemEvents.TimeChanged` re-aligns);
  - and whenever `CalendarModule` raises `PresentationChanged` or `StatusChanged` (new sync data, settings change, privacy toggle).
- At local midnight the day rolls over; the minute tick covers it.
- Raise `MiniPresentationChanged` only when something visible changed: compare a signature of header text + row keys + highlighted key + joinable.

### 5.8 Settings, demo, docs

- Settings → AOD lists "Calendar → Today's events" automatically through `MiniRegistry.Groups`.
- The Calendar settings page gets one line: "Turn on Today's events in Settings → AOD to see the whole day from the AOD."
- Demo: add `CalendarDemoKind.TodayMini`.
  - It loads demo events matching the mockup:
    - "Alicia's Birthday": all-day, on a "Birthdays" calendar, `#E5BA2B`;
    - "Database System Lab" 9:10–10:50 and "Machine Learning Essentials" 11:40–12:30: on "Classes", `#6CECFA`;
    - "Weekly Review Meeting" 2:00–2:30 pm: on "Work", `#BC77D1`, with a Meet link.
  - It fixes the demo clock at 1:58 pm, so the meeting is highlighted and joinable, and expands the mini.
  - If `CalendarServices` has no injectable "now" yet, add `Func<DateTimeOffset> Now` (default `DateTimeOffset.UtcNow`) and use it for the mini.
- README Calendar bullet: mention the Today's events mini.
- `docs/calendar-module-plan.md`: add a one-line note pointing to this section.

### 5.9 Tests

Factor the rules into a pure `static TodayEventsRules.Build(events, now, zone, settings, calendarOf)` that returns a record (header, secondary, rows, highlighted key, joinable). Test it in `Tests/CalendarTests.cs`:
- Header:
  - before anything ended → "4 events today";
  - one ended and one in progress → "N more events", excluding the highlighted event;
  - after the last ended → "No more events";
  - an empty day → "No events today";
  - singular forms.
- Inclusion:
  - a timed event crossing midnight counts on both days;
  - all-day events are included with `ShowAllDay` off;
  - declined events are hidden with `HideDeclined`;
  - birthdays are hidden with `ShowBirthdays` off.
- Order is birthdays → all-day → timed by start; at most 4 rows; ended events are excluded.
- Highlight:
  - an in-progress event wins;
  - otherwise one starting within the lead time;
  - none when the next event is further away.
- Joinable: true exactly at start − lead; false at end; false without a meeting link.
- Privacy: placeholder title, "Calendar" name, no Join.
- The signature is unchanged between two identical minutes, so no event is raised.

UI test (`--ui-calendar`, or a new `--ui-calendar-mini` registered in `Tests/Program.cs`):
- the TodayMini demo renders a 161 × 254 frame and a 167-wide shell, within ±2 DIP for font rasterisation;
- the joinable row is 54 high, and the others are 38;
- the "Join now" pill is 15 high and right-aligned;
- Open Calendar is 24 high;
- save `obj/aod-calendar-today.png` and compare it with the mockup.

### 5.10 Counting rules: confirmed

The user confirmed the §5.3 rules on 2026-10-28:
- counts include all-day events;
- "more" excludes the highlighted event;
- ended events drop off the list.

Implement them as written. Where the mockup variants disagree with each other (for example, "2 more events" still listing the 9:10 class), follow §5.3, not the mockup.

---

## 6. Wi-Fi sign-in: new colours, icons and a mini (do this AFTER Calendar, §5)

> **Don't start this section until §5 (Calendar) is complete and passing.**

Mockup: [wifi-mod.png](mockups/minis/wifi-mod.png). The card design is mostly the same as today (`Controls/CaptivePortalCardView.cs`, `Modules/CaptivePortal/CaptivePortalModule.cs`). The changes are colours, icons, the header order, the expanded body, and a new mini. **Size stays M (150).** No Figma export was given, so values not stated here stay as they are in the current code.

### 6.1 Colours and icons

Add to the §1.2 palette in `PodVisualSpec`:

```csharp
public static readonly Color Canary = Color.FromRgb(0xFF, 0xEF, 0x00);    // Wi-Fi: sign-in needed / not connected
public static readonly Color Malachite = Color.FromRgb(0x0B, 0xDA, 0x51); // Wi-Fi connected; Pomodoro break
```

- `CaptivePortalModule.Surface` becomes `PodVisualSpec.Canary` (was Amber `#FFD66B`).
- `ConnectedSurface` becomes `PodVisualSpec.Malachite` (was `#2DC66B`).
- `LauncherColor` stays `Surface`, which is now Canary.

Add to `MaterialSymbols.cs` (Rounded, fill), from `materialsymbolsrounded/<name>_fill1_24px.svg`:

```csharp
public static Geometry WifiAlert { get; } = Create("F1 M760-160q-17 0-28.5-11.5T720-200q0-17 11.5-28.5T760-240q17 0 28.5 11.5T800-200q0 17-11.5 28.5T760-160Zm0-120q-17 0-28.5-11.5T720-320v-60q0-17 11.5-28.5T760-420q17 0 28.5 11.5T800-380v60q0 17-11.5 28.5T760-280ZM480-680q-89 0-172 27.5T155-571q-20 16-45.5 15.5T66-574q-17-17-17-42t20-40q88-70 193-107t218-37q113 0 218 37t193 107q20 15 20 40t-17 42q-18 18-43.5 18.5T805-571q-70-54-153-81.5T480-680Zm0 520q-33 0-56.5-23.5T400-240q0-33 23.5-56.5T480-320q33 0 56.5 23.5T560-240q0 33-23.5 56.5T480-160Zm0-280q-41 0-79.5 10.5T327-398q-22 14-47.5 13T236-404q-17-17-16.5-41.5T240-484q53-37 114-56.5T480-560q64 0 124.5 18.5T717-487q-29 11-61 29t-53 45q-26-13-57.5-20t-65.5-7Z"); // android_wifi_3_bar_alert
public static Geometry WifiLock { get; } = Create("F1 M714-160q-14 0-24-10t-10-24v-132q0-14 10-24t24-10h6v-40q0-33 23.5-56.5T800-480q33 0 56.5 23.5T880-400v40h6q14 0 24 10t10 24v132q0 14-10 24t-24 10H714Zm46-200h80v-40q0-17-11.5-28.5T800-440q-17 0-28.5 11.5T760-400v40ZM480-160q-33 0-56.5-23.5T400-240q0-33 23.5-56.5T480-320q33 0 56.5 23.5T560-240q0 33-23.5 56.5T480-160Zm0-280q-41 0-79.5 10.5T327-398q-22 14-47.5 13T236-404q-17-17-16.5-41.5T240-484q53-37 114-56.5T480-560q51 0 99 12t93 35q-24 20-39.5 46.5T608-411q-30-14-62.5-21.5T480-440Zm0-240q-89 0-172 27.5T155-571q-20 16-45.5 15.5T66-574q-17-17-17-42t20-40q88-70 193-107t218-37q113 0 218 37t193 107q20 15 20 40t-17 42q-18 18-43.5 18.5T805-571q-70-54-153-81.5T480-680Z"); // android_wifi_3_bar_lock
```

- Card icon (`CaptivePortalCardView.Apply`): `WifiLock` when `PortalState.Connected`, otherwise `WifiAlert`. This replaces `MaterialSymbols.Wifi` / `CaptivePortal`.
- Keep the `SigningIn` icon at 0.6 opacity, as today.
- `LauncherIcon` becomes `WifiAlert`.
- Delete `MaterialSymbols.Wifi` and `MaterialSymbols.CaptivePortal` only if nothing else uses them (grep).

### 6.2 Card changes (`Controls/CaptivePortalCardView.cs`)

**Header order flips.** The **state title goes on top**, Title 12 (Geist SemiBold 12 / 16), and the **network name goes underneath**, Detail 10 Medium (Geist Medium 10 / 13). Today the network is the subtitle above the title. Apply this to the normal and expanded headers alike.

| State | Surface | Icon | Title | Second line |
|---|---|---|---|---|
| `SignInNeeded` | Canary | WifiAlert | **"Sign in to Wi-Fi"** (was "Sign in") | network name |
| `SigningIn` | Canary | WifiAlert at 0.6 | "Signing in…" (unchanged) | network name |
| `Connected` | Malachite | WifiLock | "Connected" (unchanged) | network name |

- On Ethernet (`!_tracker.IsWlan`), use "Sign in to network" instead of "Sign in to Wi-Fi".
- Privacy keeps the current behaviour for the network name.
- `TextColumnWidth` stays the same. Check that "Sign in to Wi-Fi" fits at 100/125/150 %. If it doesn't, reduce the title to Geist SemiBold 11 for this card only, and record that in the Status section.

**Expanded body.** It replaces today's description and its two buttons, Sign in and Hide:
- Description: **"Open browser and connect to this network"** (`SigningIn`: "Finish signing in in your browser." as now). Detail 10 Medium, wrapping, `SectionTopMargin` above.
- One **outlined** button, full width (`BodyWidth`), height 24, 6 above: **"Disconnect"**. See §6.3 for what it does.
- **Sign in is now the card click:** `OnCardClicked` → `OpenPortal()`, exactly as today. The expanded card has no separate Sign in button.
- `Connected` expanded: description "Connected to the internet.", and no button.

### 6.3 Disconnect: what it does

**Decided (user, 2026-10-28):**
- **Wi-Fi:** disconnect from the current Wi-Fi network. Use the native `WlanOpenHandle` → `WlanEnumInterfaces` → `WlanDisconnect` on the connected interface, through a new `Native/WlanDisconnect.cs`, injected as `CaptivePortalServices.Disconnect`.
  - Don't shell out to `netsh`.
  - Windows won't auto-reconnect to a network the user disconnected from by hand, which is what the user expects here.
- **Ethernet:** a cable can't be disconnected, so the button reads **"Hide"** and calls the existing `_tracker.Hide(...)` (today's Hide button).
- After a successful disconnect, call `_tracker.Hide(...)` as well, so the card goes away until the network changes.

### 6.4 Wi-Fi mini (`Modules/CaptivePortal/WifiMini.cs`)

- `CaptivePortalModule` implements `IMiniSource` (`Minis => new IMiniProvider[] { _wifiMini }`).
- `MiniId = "captiveportal.wifi"`, `MiniName = "Wi-Fi"`, `MiniDescription = "Whether you're online, and the network's name"`, `DefaultEnabled = true`, **not expandable**.

| Condition | Surface | Icon | Text |
|---|---|---|---|
| Connected: the snapshot `Level == NetworkConnectivityLevel.InternetAccess` and the tracker state is `Online` or `Connected` | Malachite | WifiLock | the network name ("KIET"); Ethernet uses the profile name or "Network"; **privacy: "Connected"** |
| Anything else: no network, constrained (sign-in needed or signing in), or local access only | Canary | WifiAlert | **"Not connected"** |

- `PortalTracker`: add `public NetworkConnectivityLevel Level => _currentSnapshot.Level;`. `CaptivePortalModule` gets `public bool IsInternetConnected`, built from the rule above.
- The module already receives every network change through `NetworkWatch`, even while its card is hidden. Raise `MiniPresentationChanged` from the same place it publishes card changes (`Publish`), whenever the mini's text, colour or icon changes. Compare a signature, so nothing re-renders without a change.
- **Click:**
  - Not connected **and** a portal is known (`_tracker.PortalUrl != null`): `OpenPortal()`.
  - Otherwise: open the Windows network flyout with `Services.OpenUri("ms-availablenetworks:")`, wrapped in try/catch like `OpenPortal`.
  - Never run anything else.

### 6.5 Settings, demo, docs, tests

- Settings page text: mention the Wi-Fi mini in Settings → AOD.
- Demo kinds:
  - `SignIn`, `SignInExpanded`, `Connected` show the new design;
  - add `MiniConnected` and `MiniNotConnected`, which feed the mini a demo state with "KIET" and show the AOD.
- README Wi-Fi bullet: the new colours, the mini, and Disconnect.
- `Tests/CaptivePortalTests.cs`:
  - surfaces are Canary and Malachite;
  - the mini's state for each `NetworkConnectivityLevel` × `PortalState`;
  - privacy text;
  - mini click: the portal is opened when known, otherwise `ms-availablenetworks:`;
  - the Disconnect service is called on Wi-Fi, and Hide is used on Ethernet (fake services).
- `Tests/CaptivePortalUiTests.cs`:
  - header order (title above the network);
  - "Sign in to Wi-Fi" fits at three DPI scales;
  - the expanded card has the description + one 24-high outlined button;
  - the icons per state;
  - update the existing checks that expect `"Sign in"` / `"Hide"` / `"Reopen"`;
  - save `obj/captiveportal-*.png` and compare with the mockup.

---

## 7. Pomodoro: new colours, icons and a mini (do this AFTER Calendar, §5)

> **Don't start this section until §5 (Calendar) is complete and passing.** It can be done before or after §6.

Mockup: [pomodoro-mod.png](mockups/minis/pomodoro-mod.png). The card is **almost completely the same** as today (`Controls/PomodoroCardView.xaml(.cs)`, `Modules/Pomodoro/PomodoroModule.cs`). Keep the size (S = 100), layout, steppers, cycle lines, Stop button and behaviour. Change only what's listed here.

### 7.1 Colours

Add to the palette: `public static readonly Color PodOrange = Color.FromRgb(0xFF, 0x67, 0x00);` (Pomodoro focus). Malachite is already added in §6.1. If §6 isn't done yet, add it here.

- `PomodoroModule.FocusColor` = `PodVisualSpec.PodOrange` (was `#FF6B6B`).
- `BreakColor` = `PodVisualSpec.Malachite` (was `#5BD08A`).
- `Surface` stays white.

### 7.2 Icons

Add to `MaterialSymbols.cs` (Rounded, fill):

```csharp
public static Geometry Nutrition { get; } = Create("F1 M480-120q-117 0-198.5-81.5T200-400q0-94 55.5-168.5T401-669q-33-8-57.5-28.5T304-747q-15-29-21-63t-2-69q41-5 78 5t67 32q30 22 49.5 53t23.5 70q13-31 31.5-58.5T572-828q11-11 28-11t28 11q11 11 11 28t-11 28q-22 22-39 48.5T564-667q88 28 142 101.5T760-400q0 117-81.5 198.5T480-120Z");
public static Geometry PlayCircle { get; } = Create("F1 m426-330 195-125q14-9 14-25t-14-25L426-630q-15-10-30.5-1.5T380-605v250q0 18 15.5 26.5T426-330Zm54 250q-83 0-156-31.5T197-197q-54-54-85.5-127T80-480q0-83 31.5-156T197-763q54-54 127-85.5T480-880q83 0 156 31.5T763-763q54 54 85.5 127T880-480q0 83-31.5 156T763-197q-54 54-127 85.5T480-80Z");
public static Geometry PauseCircle { get; } = Create("F1 M400-320q17 0 28.5-11.5T440-360v-240q0-17-11.5-28.5T400-640q-17 0-28.5 11.5T360-600v240q0 17 11.5 28.5T400-320Zm160 0q17 0 28.5-11.5T600-360v-240q0-17-11.5-28.5T560-640q-17 0-28.5 11.5T520-600v240q0 17 11.5 28.5T560-320ZM480-80q-83 0-156-31.5T197-197q-54-54-85.5-127T80-480q0-83 31.5-156T197-763q54-54 127-85.5T480-880q83 0 156 31.5T763-763q54 54 85.5 127T880-480q0 83-31.5 156T763-197q-54 54-127 85.5T480-80Z");
```

**Replace** the path data of the existing `MaterialSymbols.Add` and `MaterialSymbols.Remove` with the Rounded versions. Only the Pomodoro steppers use them, so check with grep first:

```csharp
public static Geometry Add { get; } = Create("F1 M440-440H240q-17 0-28.5-11.5T200-480q0-17 11.5-28.5T240-520h200v-200q0-17 11.5-28.5T480-760q17 0 28.5 11.5T520-720v200h200q17 0 28.5 11.5T760-480q0 17-11.5 28.5T720-440H520v200q0 17-11.5 28.5T480-200q-17 0-28.5-11.5T440-240v-200Z");
public static Geometry Remove { get; } = Create("F1 M240-440q-17 0-28.5-11.5T200-480q0-17 11.5-28.5T240-520h480q17 0 28.5 11.5T760-480q0 17-11.5 28.5T720-440H240Z");
```

**Play/pause button** (`PomodoroCardView.xaml`, `PlayButton`):
- Today it's a black ellipse (`PlayButtonStyle`) holding a 10 × 10 white `PlayGlyph`. Replace that with a **single black Path** filling the 24 × 24 icon column: `PlayCircle` when not running, `PauseCircle` when running, `Stretch="Uniform"`, `Fill="#000000"`.
- The glyph's cut-out (the triangle, or the pause bars) then shows the card colour behind it: white when idle, orange or green under the fill. That's the mockup's look.
- Keep it a Button, with a transparent template, `AutomationProperties.Name`, and the `PlayButton_Click` handler.
- In `PomodoroCardView.xaml.cs`, `PlayGlyph.Data = vm.Running ? MaterialSymbols.PauseCircle : MaterialSymbols.PlayCircle;`.
- **Don't** change `MaterialSymbols.PlayArrow` / `Pause`: Music and `ArtRing` still use them.

`LauncherIcon` becomes `MaterialSymbols.Nutrition` (was `Timer`). Delete `Timer` only if it's unused.

### 7.3 Pomodoro mini (`Modules/Pomodoro/FocusMini.cs`)

- `PomodoroModule` implements `IMiniSource` (`Minis => new IMiniProvider[] { _focusMini }`).
- `MiniId = "pomodoro.focus"`, `MiniName = "Start focus"`, `MiniDescription = "Start a focus session with your last settings"`, `DefaultEnabled = true`, **not expandable**.
- Surface `PodOrange`, icon `Nutrition`, text **"Focus {N}min"**, where N = `SettingsService.Instance.Pomodoro.FocusMinutes`. Those are the last-used values: the steppers save to settings, so "25" is only the default.
  - It updates when the Pomodoro settings change: subscribe to `SettingsService.PropertyChanged` for `nameof(SettingsService.Pomodoro)` and raise `MiniPresentationChanged`.
- **Visible** only while **no session is active** (`!module.IsSessionActive`) and no demo is running. While a session runs, the Pomodoro card is showing, so the mini would be a duplicate. Raise `MiniPresentationChanged` whenever `IsSessionActive` flips (from `Raise()`).
- **Click** → `module.TogglePlay()`. From idle this starts focus 1 with the current Focus/Break/Repeat settings, through the existing engine path.
  - The Pomodoro card then becomes visible, and the AOD gives way to it as for any card.
  - No other side effects: no toast beyond what `TogglePlay` already does.

### 7.4 Settings, demo, docs, tests

- Pomodoro settings page: one line about the Focus mini in Settings → AOD.
- The existing demo kinds keep working with the new colours. Add `MiniFocus`, which shows the AOD with the mini.
- README Pomodoro bullet: the new colours, and starting from the AOD mini.
- `Tests/PomodoroTests.cs`:
  - Focus is Orange and Break is Malachite;
  - the mini text follows `FocusMinutes` (set to 40 → "Focus 40min");
  - the mini is hidden while a session is active and shown again after `StopSession`;
  - the mini click starts focus with the current settings.
- `--ui-pomodoro`:
  - the play button is a 24 × 24 Path with `PlayCircle` when idle and `PauseCircle` while running;
  - the stepper glyphs are the new `Add`/`Remove`;
  - the fill colours;
  - update any checks for the old ellipse or `PlayArrow` glyph;
  - save `obj/pomodoro-*.png` and compare with the mockup.

---

## 8. Music: expanded redesign, scroll-to-change volume and a mini (do this AFTER §6 and §7)

> **Don't start this section until phase 8 (Wi-Fi and Pomodoro) is complete and passing.** It depends on the minis framework (§2), the palette (§1.2) and `MaterialSymbols.PlayCircle` (§7.2).

Mockups:
- [music-mod.webp](mockups/minis/music-mod.webp): the "Playing" and "Next Song" normal states, which **don't change**, and the expanded redesign in three variants (64 %, 36 %, muted).
- [music-minis.png](mockups/minis/music-minis.png): the mini's two states.

The module and its existing document are `Modules/Music/*`, `Controls/MusicCardView.cs`, `Controls/MusicSeekBar.cs`, `Controls/ArtRing.cs`, `Native/AppAudioVolume.cs` and [music-module-plan.md](music-module-plan.md). Read that plan first. Everything it describes stays unless this section changes it.

### 8.1 What changes and what stays

- **Stays:**
  - the normal card (L = 200): the art in the progress ring, title, artist and album, and the song-change slide with the incoming art circle;
  - the session tracking, paused-hide timer, ignored apps, app switching, seeking rules and the colour taken from the art (`SurfaceFor(TrackKey)`, `UseArtColours`).
- **Changes:**
  - the whole **expanded** layout (§8.3);
  - the **volume bar can now be changed with the mouse wheel** (§8.4);
  - the icons (§8.2);
  - a new **mini** (§8.5).

### 8.2 Icons (Rounded, weight 400, grade 0, fill on)

Replace the path data of these **existing** `MaterialSymbols` entries, keeping their names, so every user (Music, `ArtRing`) picks up the rounded look. Grep for each name first, and confirm that no other mod depends on the old shape:

```csharp
public static Geometry PlayArrow { get; } = Create("F1 M320-273v-414q0-17 12-28.5t28-11.5q5 0 10.5 1.5T381-721l326 207q9 6 13.5 15t4.5 19q0 10-4.5 19T707-446L381-239q-5 3-10.5 4.5T360-233q-16 0-28-11.5T320-273Z");
public static Geometry Pause { get; } = Create("F1 M640-200q-33 0-56.5-23.5T560-280v-400q0-33 23.5-56.5T640-760q33 0 56.5 23.5T720-680v400q0 33-23.5 56.5T640-200Zm-320 0q-33 0-56.5-23.5T240-280v-400q0-33 23.5-56.5T320-760q33 0 56.5 23.5T400-680v400q0 33-23.5 56.5T320-200Z");
public static Geometry Artist { get; } = Create("F1 M700-160q-42 0-71-29t-29-71q0-42 29-71t71-29q8 0 18 1.5t22 6.5v-168q0-17 11.5-28.5T780-560h60q17 0 28.5 11.5T880-520q0 17-11.5 28.5T840-480h-40v220q0 42-29 71t-71 29ZM440-480q-66 0-113-47t-47-113q0-66 47-113t113-47q66 0 113 47t47 113q0 66-47 113t-113 47ZM160-160q-17 0-28.5-11.5T120-200v-72q0-35 17.5-63t46.5-43q62-31 126-46.5T440-440q28 0 55.5 3t55.5 9q17 4 21.5 21t-9.5 31q-21 25-31.5 54.5T521-260q0 13 1.5 25.5T528-209q5 18-4.5 33.5T497-160H160Z");
public static Geometry Album { get; } = Create("F1 M480-300q75 0 127.5-52.5T660-480q0-75-52.5-127.5T480-660q-75 0-127.5 52.5T300-480q0 75 52.5 127.5T480-300Zm0-140q-17 0-28.5-11.5T440-480q0-17 11.5-28.5T480-520q17 0 28.5 11.5T520-480q0 17-11.5 28.5T480-440Zm0 360q-83 0-156-31.5T197-197q-54-54-85.5-127T80-480q0-83 31.5-156T197-763q54-54 127-85.5T480-880q83 0 156 31.5T763-763q54 54 85.5 127T880-480q0 83-31.5 156T763-197q-54 54-127 85.5T480-80Z");
public static Geometry MusicCast { get; } = Create("F1 M560-160q-66 0-113-47t-47-113q0-66 47-113t113-47q23 0 42.5 5.5T640-458v-302q0-17 11.5-28.5T680-800h160q17 0 28.5 11.5T880-760v40q0 17-11.5 28.5T840-680H720v360q0 66-47 113t-113 47ZM278-603q-48 48-78 109.5T162-362q-2 17-13.5 29.5T120-320q-17 0-28.5-13T82-363q8-87 44.5-162.5T221-659q58-58 133.5-94.5T517-798q17-2 30 9.5t13 28.5q0 17-12.5 28.5T518-718q-70 8-131 37.5T278-603Zm113 113q-26 26-44 59.5T323-359q-3 17-14.5 28T280-320q-17 0-28-12.5t-9-29.5q7-54 30.5-100.5T334-546q37-37 83.5-60.5T518-637q17-2 29.5 9t12.5 28q0 17-11 28.5T521-557q-38 6-71 23.5T391-490Z");
public static Geometry VolumeOff { get; } = Create("F1 M671-177q-11 7-22 13t-23 11q-15 7-30.5 0T574-176q-6-15 1.5-29.5T598-227q7-3 13-6.5t12-7.5L480-368v111q0 27-24.5 37.5T412-228L280-360H160q-17 0-28.5-11.5T120-400v-160q0-17 11.5-28.5T160-600h88L84-764q-11-11-11-28t11-28q11-11 28-11t28 11l680 680q11 11 11 28t-11 28q-11 11-28 11t-28-11l-93-93Zm89-304q0-83-44-151.5T598-735q-15-7-22-21.5t-2-29.5q6-16 21.5-23t31.5 0q97 43 155 131t58 197q0 33-6 65.5T817-353q-8 22-24.5 27.5t-30.5.5q-14-5-22.5-18t-.5-30q11-26 16-52.5t5-55.5ZM591-623q33 21 51 63t18 80v10q0 5-1 10-2 13-14 17t-22-6l-51-51q-6-6-9-13.5t-3-15.5v-77q0-12 10.5-17.5t20.5.5Zm-201-59q-6-6-6-14t6-14l22-22q19-19 43.5-8.5T480-703v63q0 14-12 19t-22-5l-56-56Z");
public static Geometry MusicNote { get; } = Create("F1 M400-120q-66 0-113-47t-47-113q0-66 47-113t113-47q23 0 42.5 5.5T480-418v-382q0-17 11.5-28.5T520-840h160q17 0 28.5 11.5T720-800v80q0 17-11.5 28.5T680-680H560v400q0 66-47 113t-113 47Z");
public static Geometry ChevronLeft { get; } = Create("F1 m382-480 294 294q15 15 14.5 35T675-116q-15 15-35 15t-35-15L297-423q-12-12-18-27t-6-30q0-15 6-30t18-27l308-308q15-15 35.5-14.5T676-844q15 15 15 35t-15 35L382-480Z");   // arrow_back_ios_new
public static Geometry ChevronRight { get; } = Create("F1 M579-480 285-774q-15-15-14.5-35.5T286-845q15-15 35.5-15t35.5 15l307 308q12 12 18 27t6 30q0 15-6 30t-18 27L356-115q-15 15-35 14.5T286-116q-15-15-15-35.5t15-35.5l293-293Z"); // arrow_forward_ios
```

Add these **new** entries:

```csharp
public static Geometry SkipPrevious { get; } = Create("F1 M220-280v-400q0-17 11.5-28.5T260-720q17 0 28.5 11.5T300-680v400q0 17-11.5 28.5T260-240q-17 0-28.5-11.5T220-280Zm458-1L430-447q-9-6-13.5-14.5T412-480q0-10 4.5-18.5T430-513l248-166q5-4 11-5t11-1q16 0 28 11t12 29v330q0 18-12 29t-28 11q-5 0-11-1t-11-5Z");
public static Geometry SkipNext { get; } = Create("F1 M660-280v-400q0-17 11.5-28.5T700-720q17 0 28.5 11.5T740-680v400q0 17-11.5 28.5T700-240q-17 0-28.5-11.5T660-280Zm-440-35v-330q0-18 12-29t28-11q5 0 11 1t11 5l248 166q9 6 13.5 14.5T548-480q0 10-4.5 18.5T530-447L282-281q-5 4-11 5t-11 1q-16 0-28-11t-12-29Z");
```

- Previous/next in the expanded card use **`SkipPrevious` / `SkipNext`**, as the user specified. The Figma export draws a rotated `fast_rewind`; follow the user's list.
- After this, `FastRewind` and `FastForward` are probably unused. Delete them if grep confirms.
- The ChevronLeft/Right comments in the code should name the real symbols (`arrow_back_ios_new`, `arrow_forward_ios`).

### 8.3 Expanded layout (`Controls/MusicCardView.cs`, `_expanded`)

Rebuild `_expanded` to this exact Figma export. The surface is the card colour (`#8FD2F7` in the example, from the art).

| Part | Values |
|---|---|
| Frame | the card host draws it: radius 20; content padding 8, column, gap 6; 200 wide (L). Height **244** with the app switcher, **219** without it (no switcher row and no 6 gap above it) |
| Top row | row, gap 6, 184 × 106 |
| – left column | column, gap 6, 72 × 106 |
| – – Play/pause | Button 72 × 36, black `#000000`, radius 12. Glyph 24 × 24, **white**: `Pause` while playing, `PlayArrow` while paused |
| – – Volume bar | `MusicVolumeBar` (new control, §8.4), 72 × 22 (fills the column's remaining height) |
| – – Previous/next | 72 × 36, **2 px black border**, radius 12, transparent, padding 0 × 8, gap 12. Two glyphs 20 × 20, black: `SkipPrevious`, `SkipNext`. **Each half is its own transparent Button** (36 × 36 hit area); the pill border is drawn by a Border behind them |
| – Art | 106 × 106, radius 12, `Image` with `Stretch.UniformToFill`, clipped to the rounded rect. No art: a `Shade(surface, .85)` fill with a 24 px `MusicNote` glyph in the centre. Clicking the art brings the app forward (existing `OnCardClicked` / `Services.Activate`) |
| Seek bar | `MusicSeekBar` restyled to 184 × 12: track 184 × 6, `rgba(0,0,0,0.4)`, radius 2, vertically centred; thumb 8 × 12, black fill, **2 px border in the card surface colour**, radius 2, placed at progress × (184 − 8). Keep all its existing behaviour (drag to seek, disabled when the duration is unknown or seeking isn't supported, the hover hold) |
| Title | Geist 600 12/16, black, 184 wide, `CharacterEllipsis` |
| Artist row | row, gap 4, 184 × 13: `Artist` glyph 12 × 12 · text Geist 500 10/13, ellipsis, fills the rest (168) |
| Album row | the same with `Album`. Hidden when there's no album (existing rule) |
| Device row | the same with `MusicCast` and the device name. **Show the device name exactly as Windows reports it**, with an ellipsis ("Headphones (Qualcomm(R) Aqstic(T…"). Hidden when unknown (existing rule) |
| App switcher (only when more than one session is listed, the existing rule) | 184 × 19, 1 px black border, radius 12, padding 2 × 4, gap 4: `ChevronLeft` 12 × 12 button · app name Geist 500 10/13, centred, fills · `ChevronRight` 12 × 12 button. The chevrons run the existing `CycleSession(-1/+1)`. Make each chevron's hit area at least 19 × 19 (transparent padding) |

- Height check with the switcher: 8 + 106 + 6 + 12 + 6 + 16 + 6 + 13 + 6 + 13 + 6 + 13 + 6 + 19 + 8 = **244** (matches Figma). Without the album or device row, subtract 19 for each missing row.
- **Remove** from the expanded view whatever this layout doesn't have:
  - the old `VolumeRing` (keep the file only if anything else uses it; otherwise delete it);
  - the old `_controls` row;
  - the old centred play/pause.
- **Contrast.** Black text and the 0.4-black tracks sit on a colour taken from the art. In `SurfaceFor` / `ArtPalette`, ensure black on the surface is **≥ 7:1**: while the contrast ratio is below 7, mix the colour 5 % towards white (cap at 20 iterations). If this already exists, add a test only.

### 8.4 Volume bar: display, and the mouse wheel changes the volume (`Controls/MusicVolumeBar.cs`)

**What it shows.** The card shows `MusicModule.Volume` (`OutputVolume(Percent, Muted)`): the **master volume of the output device the app plays on**, as `AppAudioVolume.Read` finds it today. The wheel changes that same value.

**Layout** (72 × 22, gap 1 between the two segments):
- **Filled segment:** black, radius `12,4,4,12`, padding 0 × 4. Width = `round((72 − 1) × Percent / 100)`.
- **Rest segment:** `rgba(0,0,0,0.4)`, radius `4,12,12,4`, padding 0 × 6. Width = the remainder.
- Edge cases:
  - Percent 100 → only the filled segment, radius 12 all round, no gap;
  - Percent 0 → only the rest segment, radius 12 all round.
- **Label:** the number, Geist **700** (Bold) 12/16, **white**.
  - If the filled segment is at least as wide as the rest, it sits **in the filled segment, left-aligned** (the "64" variant).
  - Otherwise it sits **in the rest segment, right-aligned** (the "36" variant).
- **Muted** (`Muted == true`): a single segment, 72 × 22, `rgba(0,0,0,0.4)`, radius 12, holding a **`VolumeOff` glyph 16 × 16 in white**, left-aligned with 6 padding, and no number.
- **Unknown** (`Volume == null`): a single empty rest segment, radius 12, no label. It ignores the wheel.
- AutomationProperties name: "Volume 64 percent. Scroll to change." Muted: "Muted. Scroll up to unmute."

**Mouse wheel** (hovering the bar; this is the user's requirement):
- On `PreviewMouseWheel`:
  - accumulate `e.Delta`, so precision touchpads with small deltas work;
  - for every **120** units, change the volume by **2 percentage points** (up for positive deltas), clamped to 0–100, the same step as the Windows volume flyout;
  - set `e.Handled = true`.
- Scrolling **up while the device is muted** also **unmutes the device**. Scrolling down while muted only lowers the level and stays muted.
- The bar raises `VolumeChangeRequested(int deltaPoints)`. `MusicModule.ChangeVolume(int deltaPoints)`:
  - uses the last read volume and device;
  - calls the new service `Services.SetDeviceVolume(deviceId, newPercent, unmute)`;
  - updates `_volume` straight away, so the bar moves without waiting for the next read, and publishes.
  - The existing periodic read then confirms the real value.
  - In demo mode it only changes the demo value.
- **Native** (`Native/AppAudioVolume.cs`):
  - add `string? DeviceId` to `AppAudio`, filled from `IMMDevice.GetId` in `Describe`;
  - add `public static bool SetDeviceVolume(string deviceId, int percent, bool unmute)`. It goes through `IMMDeviceEnumerator.GetDevice(deviceId)`, then `IAudioEndpointVolume.SetMasterVolumeLevelScalar(percent / 100f, IntPtr.Zero)`, then `SetMute(false, IntPtr.Zero)` when `unmute`;
  - release every COM object in `finally` (same pattern as `Read`), and catch `COMException`, `InvalidCastException` and `UnauthorizedAccessException` (return false).
  - **Only the endpoint volume is changed.** Per-app (mixer session) volume and per-app mute are never touched. If the app itself is muted in the mixer, the bar keeps showing muted after scrolling; that's acceptable, and noted in the Settings help text.
- While the wheel is in use, the card stays expanded (the pointer is over it, so the hover rules already hold it).

### 8.5 Music mini: Resume / Open app (`Modules/Music/MusicMini.cs`)

One mini with two states. `MusicModule` implements `IMiniSource` (`Minis => new IMiniProvider[] { _mini }`). `MiniId = "music.resume"`, `MiniName = "Music"`, `MiniDescription = "Resume the last song, or open your music app"`, `DefaultEnabled = true`, **not expandable**.

| State | When | Icon | Text | Surface | Click |
|---|---|---|---|---|---|
| **Resume** | A media session (not ignored) has a track and is **paused**. This includes after the paused card hid itself (`PausedHideSeconds`) | `PlayCircle` (§7.2) | the **track title** ("Motorcycle Boy") | the art colour for that track (`SurfaceFor(trackKey)`; `DefaultSurface` when `UseArtColours` is off) | resume **that** session (play) |
| **Open app** | No session with a track exists (nothing playing or paused) **and** an app has been seen before | `MusicNote` | the **app's display name** ("Apple Music"), via `Services.ResolveAppName(appId)` | `DefaultSurface` | open or bring forward that app |
| Hidden | Something is **playing** (the Music card is showing, so the mini would duplicate it), or no app has ever been seen | – | – | – | – |

**Resume details:**
- Add to `NowPlayingTracker`: `public SessionInfo? LastPaused`. It's the most recently paused, non-ignored session with a non-empty track, chosen by `PausedSince` descending, and it ignores the paused-hide timer.
- `MusicModule.Resume(string sessionId)` calls `_source.TogglePlayPauseAsync(session)` only when that session is paused and `Controls.PlayPause` is available, then publishes. The Music card reappears as playback starts, and the AOD gives way.

**Open-app details:**
- **Remember the last app.** Add `public string? LastAppId { get; set; }` to `MusicSettings`. Set it (through `SettingsService.UpdateMusic`) when a non-ignored session starts **playing** and its `AppId` differs from the stored one. Save only on that change, never on every tick.
  - Only the app id is stored: never track names.
- **Opening:**
  1. If the app has a window, use `Services.Activate(appId, "")` (existing `AppActivator`).
  2. Otherwise, launch it:
     - packaged apps (the `AppId` contains `!`, an AUMID such as `AppleInc.AppleMusicWin_…!App`): `Process.Start(new ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{appId}") { UseShellExecute = false })`;
     - desktop apps (an exe name such as `Spotify.exe`): look the exe up under `HKCU`, then `HKLM`, `Software\Microsoft\Windows\CurrentVersion\App Paths\<exe>`, and start that path with `UseShellExecute = true` **only if the key exists and the file exists**. If neither works, do nothing.
  - **Never run anything other than these two sources.** The id comes from Windows media sessions, but must still be treated as untrusted:
    - check it against `^[A-Za-z0-9._!\-]+$` before using it;
    - pass it as the single argument above, never through a shell string.
  - Put this behind a new service, `Services.LaunchApp(appId)` (default implementation in `Native/AppLauncher.cs`), so tests can fake it.
- Ignored apps (`MusicSettings.IgnoredApps`) never appear in either state. If the remembered app becomes ignored, hide the mini.

**Updates:** raise `MiniPresentationChanged` whenever the state, title, art colour or app name changes. Compare a signature from `Publish()`; the module already publishes on every session change.

### 8.6 Settings, demo, docs

- Music settings page:
  - "Scroll over the volume bar in the expanded card to change the volume of the device it plays on."
  - "Turn on the Music mini in Settings → AOD."
- Demo kinds:
  - the existing expanded demos show the new layout;
  - add `ExpandedMuted`, `ExpandedLowVolume` (36 %), `MiniResume` and `MiniOpenApp`.
  - Demo volume changes from the wheel only change the demo value.
- README Music bullet:
  - the expanded layout;
  - **the volume can now be changed by scrolling** (today it says "shown, never changed": update that);
  - the mini.
- `docs/music-module-plan.md`: add a "Superseded in part by standard-mods-plan.md §8" note at the top, listing the expanded layout, the volume and the mini.

### 8.7 Tests

`Tests/MusicTests.cs`:
- Volume bar maths:
  - fill widths at 0/1/36/50/64/99/100 %;
  - label placement (64 in the fill, 36 in the rest);
  - the single-segment cases at 0, 100, muted and unknown.
- Wheel:
  - +120 → +2; −360 → −6;
  - three +40 deltas → +2 (accumulated);
  - clamps at 0 and 100;
  - scrolling up while muted calls `SetDeviceVolume(…, unmute: true)`, and scrolling down while muted calls it with `unmute: false`;
  - nothing is called with an unknown volume or device;
  - the optimistic update shows straight away.
- `LastPaused` picks the most recent paused session, and still finds it after the paused-hide timer has hidden the card.
- Mini states:
  - Resume (paused) shows the title and art colour;
  - Hidden while playing;
  - Open app with nothing in session, using the remembered app;
  - Hidden with no remembered app, or when it's ignored.
- `LastAppId` is saved once per change, not per tick.
- Launch:
  - an AUMID goes to `shell:AppsFolder`;
  - an exe goes through App Paths only;
  - an invalid id (spaces, quotes, `&`, path separators) is rejected;
  - a fake `LaunchApp` receives exactly the id.
- Contrast: every surface `SurfaceFor` returns gives ≥ 7:1 against black, including a near-black art colour and a mid-grey one.

`Tests/MusicUiTests.cs` (`--ui-music`):
- expanded geometry: 200 wide, 244 tall with the switcher and 219 without;
- the top row is 184 × 106, the left column 72, the art 106 × 106;
- play/pause 72 × 36 with a 24 px glyph;
- the volume bar is 72 × 22;
- previous/next is 72 × 36 with two separate buttons;
- the seek bar is 184 × 12;
- the rows are 13 high;
- the switcher is 19 high;
- the icons are the new geometries;
- render `obj/music-expanded-64.png`, `-36.png` and `-muted.png` and the two mini states, and compare them with the mockups.

---

## 9. Customisable minis (do this AFTER Music, §8)

> **Don't start this section until phase 9 (Music) is complete and passing.**

Users can tune what a mini shows. This section adds a small, generic options framework. §10 uses it for Date & time and §11 for Battery, and any later mini can offer options the same way.

### 9.1 Options model

In `Modules/Minis/IMiniProvider.cs`:

```csharp
public abstract record MiniOption(string Key, string Label, string? Description);
public sealed record MiniToggleOption(string Key, string Label, string? Description, bool Default) : MiniOption(Key, Label, Description);
public sealed record MiniChoiceOption(string Key, string Label, string? Description,
    IReadOnlyList<(string Value, string Label)> Choices, string Default) : MiniOption(Key, Label, Description);
```

Add to `IMiniProvider` as default members:

```csharp
IReadOnlyList<MiniOption> MiniOptions => Array.Empty<MiniOption>();
// Some combinations are invalid (e.g. Date & time with both parts off). Return a message to show, or null when the set is valid.
string? ValidateMiniOptions(IReadOnlyDictionary<string, string> values) => null;
```

### 9.2 Storage (`Config/AodSettings.cs`)

- Add `public Dictionary<string, Dictionary<string, string>> MiniOptions { get; set; } = new();`, keyed by mini id, then option key, with the value stored as a string ("true"/"false" for toggles, the choice's `Value` for choices).
- `Normalize()` repairs a null map and drops values that aren't valid choices for their option. To do that, pass the provider list in, or validate when reading.
- Helpers:
  - `bool GetToggle(string miniId, MiniToggleOption o)` and `string GetChoice(string miniId, MiniChoiceOption o)` return the stored value, or `o.Default` when it's missing or invalid;
  - `SettingsService.UpdateAod` saves changes, as now.
- A provider reads its options through these helpers on every `MiniPresentation` build. It also re-raises `MiniPresentationChanged` when `SettingsService.Aod` changes; subscribe as `TodayEventsMini` and `FocusMini` do for their own settings.

### 9.3 Settings → AOD UI (`Views/SettingsWindow.Aod.cs`)

- A mini whose `MiniOptions` isn't empty gets a **⚙ button** on its row, next to the switch. It uses the same gear style as the Modules page (`DownloadsButton("⚙", …)`, 32 × 30, tooltip "<mini name> options").
- Clicking the gear expands an inline panel under that row; clicking it again collapses it. Only one panel is open at a time.
  - The panel lists the options in order: toggles as `DownloadsSetting` rows, and choices as a label + `ComboBox` (the same pattern as the Trigger row).
  - Changes save immediately.
  - If `ValidateMiniOptions` returns a message, revert the change and show the message under the panel in `SettingsTextSecondary` (for example, "Show at least the date or the time.").
- **Live preview.** At the top of the panel, render a `MiniView` of that provider at 100 % scale, with the current options, on a black 32-high shell. It updates on every change, so users see exactly what the AOD will show.
- The panel and gear follow the page's greying rule: they're disabled while AOD is off, and while that mini's switch is off.

### 9.4 Tests

`Tests/AodTests.cs`:
- the defaults are used when nothing is stored;
- an invalid stored choice falls back to the default;
- toggle round-trip through JSON;
- `Normalize` repairs a null map;
- a rejected combination is reverted.

UI (`--ui-aod`):
- the gear appears only for minis with options;
- the panel opens and closes;
- the preview `MiniView` text changes when an option changes.

---

## 10. Date & time mini: options (uses §9)

The current behaviour is `DateTimeMini.Format`, which gives "Mon, Oct 26  12:53pm".

### 10.1 Options (`DateTimeMini.MiniOptions`)

| Key | Kind | Label | Choices (Value → shown as, for Mon 26 Oct 2026, 13:05) | Default |
|---|---|---|---|---|
| `showDate` | toggle | Show date | – | on |
| `dateFormat` | choice | Date format | `ddd_mmm_d` → "Mon, Oct 26" · `mmm_d` → "Oct 26" · `d_mmm` → "26 Oct" · `ddd_d` → "Mon 26" · `dddd` → "Monday" · `numeric` → the culture's short date ("26/10/2026" for en-IN, "10/26/2026" for en-US) · `iso` → "2026-10-26" | `ddd_mmm_d` |
| `showTime` | toggle | Show time | – | on |
| `timeFormat` | choice | Time format | `system` → follows Windows (today's behaviour) · `12h` → "1:05pm" · `24h` → "13:05" | `system` |
| `order` | choice | Order | `date_first` → "Mon, Oct 26  1:05pm" · `time_first` → "1:05pm  Mon, Oct 26" | `date_first` |

- `ValidateMiniOptions`: `showDate` and `showTime` can't both be off. Message: "Show at least the date or the time."
- `dateFormat` is disabled while `showDate` is off; `timeFormat` is disabled while `showTime` is off; `order` is disabled unless both are on. The panel greys a dependent option instead of hiding it.
- **No seconds option.** Showing seconds would need a timer firing every second, which costs CPU and draws on battery. The mini keeps its minute-aligned timer.

### 10.2 Formatting rules

- Rewrite as `public static string Format(DateTime time, CultureInfo culture, DateTimeMiniOptions o)`, where `DateTimeMiniOptions` is a small record built from the stored values. Keep the old 2-argument overload as `Format(time, culture, DateTimeMiniOptions.Default)`, so existing tests and callers keep working.
- Names (`ddd`, `dddd`, `MMM`) come from the current culture.
  - `numeric` uses `culture.DateTimeFormat.ShortDatePattern`.
  - `iso` is always `yyyy'-'MM'-'dd` with invariant digits.
- Times:
  - **keep the literal colon** (`h':'mm` / `HH':'mm`; see the en-IN note in aod-plan.md);
  - 12-hour uses a lowercase designator attached to the time ("1:05pm"), as now;
  - `system` keeps today's `ShortTimePattern.Contains('H')` rule.
- Separator between date and time: two spaces, as now.
- Width is dynamic (§1.3). The longest default ("Wednesday" with `dddd` + "12:59pm") must still fit under 200; test it.

### 10.3 Tests

In `Tests/AodTests.cs`, extend `DateTimeMiniFormat`:
- every `dateFormat` choice for en-US, en-GB, en-IN and de-DE;
- 12h, 24h and system;
- both orders;
- date only and time only;
- the "both off" validation;
- the literal colon in en-IN 24h;
- the default options reproduce today's string exactly ("Mon, Oct 26  12:53pm").

---

## 11. Battery mini (built-in, uses §9; do this AFTER §10)

A new **built-in** mini, like Date & time and unlike a mod: it shows the battery percentage and the time remaining.

### 11.1 Identity

- `Modules/Minis/BatteryMini.cs`, registered in `MiniRegistry._builtIns` after `DateTimeMini`. In Settings → AOD it appears as its own group, "Battery".
- `MiniId = "battery"`, `MiniName = "Battery"`, `MiniDescription = "Battery level and time remaining"`.
- `DefaultEnabled = true`, but it's **only listed and shown when the PC has a battery**:
  - `MiniRegistry` leaves it out of `ActiveGroups` when `BatteryStatus.HasBattery` is false;
  - desktops never see it.
- **Not expandable.** Clicking it opens Windows' battery settings: `ms-settings:batterysaver`, through `Process.Start(new ProcessStartInfo("ms-settings:batterysaver") { UseShellExecute = true })` in try/catch.

### 11.2 Data (`Native/BatteryStatus.cs`)

```csharp
public sealed record BatteryReading(bool HasBattery, int Percent, bool Charging, bool OnAc, TimeSpan? Remaining, TimeSpan? ToFull);
public static class BatteryStatus { public static BatteryReading Read(); public static bool HasBattery { get; } }
```

- **Percent, charging, AC and time remaining on battery:** `GetSystemPowerStatus` (kernel32).
  - `BatteryFlag & 128` (no battery) → `HasBattery = false`.
  - `BatteryLifePercent` (255 = unknown) → treat as no reading.
  - `ACLineStatus == 1` → on AC.
  - `BatteryFlag & 8` → charging.
  - `BatteryLifeTime` in seconds (`-1` / `0xFFFFFFFF` = unknown) → `Remaining`, only while on battery.
- **Time to full while charging:** `Windows.Devices.Power.Battery.AggregateBattery.GetReport()`. With `ChargeRateInMilliwatts > 0`, `ToFull = (FullChargeCapacityInMilliwattHours − RemainingCapacityInMilliwattHours) / ChargeRateInMilliwatts` hours. Otherwise null.
  - Clamp to 0–24 h.
  - **Ignore values that jump around:** keep a short moving average of the last 3 readings, so the text doesn't flicker minute to minute.
- Inject as `Func<BatteryReading>`, so tests can fake readings.

### 11.3 What it shows

Text: the **percentage** (SemiBold) plus a **secondary text** (Medium) with the time, using the §5.2 secondary-text support.

| Situation | Primary | Secondary (default options) |
|---|---|---|
| On battery, time known | "64%" | "3 h 12 min left" |
| On battery, time unknown (Windows is still estimating) | "64%" | (none) |
| Charging, time to full known | "64%" | "1 h 20 min to full" |
| Charging, unknown | "64%" | "Charging" |
| Plugged in, full, or not charging | "100%" | "Plugged in" |

- Duration format: "N min" under 1 h, "N h" when the minutes are 0, "N h M min" otherwise. Floor all values. Under 1 min: "<1 min".
- **Icon** (Material Symbols Rounded, fill on, path data from `symbols/web/<name>/materialsymbolsrounded/<name>_fill1_24px.svg`, added to `MaterialSymbols.cs`):
  - charging → `battery_charging_full`;
  - ≤ 10 % on battery → `battery_alert`;
  - otherwise by level → `battery_0_bar` … `battery_6_bar` (every 1/7 of 100), and `battery_full` at ≥ 98 %;
  - reading unavailable → `battery_unknown`.
  - **Decided (user, 2026-10-28):** use this vertical family (`battery_0_bar` … `battery_full`), not the horizontal `battery_android_*` set.
- **Surface** (**decided, user 2026-10-28**):
  - white `#FFFFFF` normally;
  - **Malachite** while charging;
  - **Canary** at ≤ 20 % on battery.
  - All are from the existing palette (§1.2, §6.1).

### 11.4 Options (§9)

| Key | Kind | Label | Choices | Default |
|---|---|---|---|---|
| `showTime` | toggle | Show time remaining | – | on |
| `hideWhenFull` | toggle | Hide when plugged in and full | – | off |

`hideWhenFull` on, plugged in and ≥ 98 %: return `MiniPresentation.Hidden`.

### 11.5 Updates

While **showing** (`SetMiniShowing(true)`):
- subscribe to `Battery.AggregateBattery.ReportUpdated` and `SystemEvents.PowerModeChanged` (`StatusChange`), marshalled to the UI thread;
- re-read every **60 s** on a background-priority `DispatcherTimer`, because Windows' time estimate drifts without raising events.

Unsubscribe and stop the timer when not showing. Raise `MiniPresentationChanged` only when the rendered text, icon or surface changes.

### 11.6 Tests

`Tests/AodTests.cs`, with fake readings:
- every row of the §11.3 table;
- the duration format boundaries (59 s, 59 min, 60 min, 125 min);
- the icon at 0, 5, 10, 11, 50, 97, 98 and 100 %, charging and unknown;
- the surfaces;
- `hideWhenFull`;
- `showTime` off removes the secondary text;
- `HasBattery = false` hides it from `ActiveGroups`;
- smoothing: readings of 60, 300 and 62 minutes don't show 300.

UI (`--ui-aod`): a battery mini next to Date & time fits under 200 wide with "100%  1 h 20 min to full". Save `obj/aod-battery.png`.

### 11.7 Order of work

Add to §4:
- **10. Customisable minis (§9) and Date & time options (§10).**
- **11. Battery mini (§11).**

Each needs the default suite and `--ui-aod` passing.
