# Downloads module: implementation plan

> **Superseded by [standard-mods-plan.md](standard-mods-plan.md) §3.2–3.6** (Medium 150 DIP card, Chartreuse `#CCFF00` finish with duration, `ArrowDownward` and `DownloadDone` icons, no progress ring, drag-and-drop from finished card, and Recent downloads expandable mini).

14 October 2026. Implemented in the working tree (D0–D4 code; validation notes below). Sources:
- `main` at `6a4eda4` (Pomodoro committed)
- [generic-pod-visual-spec.md](generic-pod-visual-spec.md), [pomodoro-module-plan.md](pomodoro-module-plan.md) (the pattern this module follows)
- the owner's brief on 14 October 2026: watch the Downloads folder for browser temp files, show progress, and keep it **cheap to build and light on system resources**
- the owner's answers on 14 October 2026: a progress indicator around the icon (D-01), width S (D-02), the green finished flash (D-03), Calendar's privacy flag (D-08)

**Legend**
- **[V]**: verified in the repo.
- **[A]**: an assumption to check during implementation.
- **[D-nn]**: a decision. §13 lists the decided ones and the ones still open.

**Implementation notes (14 October 2026)**
- The module is off by default and uses folder observation only. The ring is an activity indicator, not a percentage. Browser extensions and extra watched folders remain out of scope.
- Normal and expanded views are implemented as `Controls/DownloadsCardView.cs`; the Settings page is in `Views/SettingsWindow.Downloads.cs`, built with the existing shared WPF styles.
- Download glyphs are locally drawn outlined vectors. Fetching upstream SVG source was unavailable, so no unverified upstream path data is attributed to Google.
- The detector requires a nonempty final file for the deletion-based completion heuristic, avoiding Firefox/Zen's empty final-name placeholder on cancellation. An explicit temp-to-final rename can still complete a zero-byte download.
- The generic drawer's access view supports stacked actions so Open folder and Settings fit the Small preset.
- The expanded header uses “Files” when “Downloads” would clip at the current font/DPI. Rows measure with display-mode text metrics and a small rounding gutter; middle-trimmed file names are not subsequently end-trimmed by WPF.
- Shared hover collapse is allowed while the drawer/corner suppresses expansion, so leaving a completed card still releases its held flash.
- Filename events handle only the affected file and do not re-probe the active catalogue. Scheduling preserves an existing earlier deadline instead of postponing it during event bursts; the activity step is limited to once per monotonic second.
- Privacy documentation is added to README. The hosted privacy page has no source in this checkout and has not been changed remotely.
- New checks live in `Tests/DownloadsTests.cs` and `Tests/DownloadsUiTests.cs` (`--ui-downloads`), with rendered previews under `obj/downloads-*.png`.
- A full real-browser matrix (especially Zen/Firefox temp placement and preallocation) and the one-hour Process Explorer resource benchmark remain manual validation. CPU/memory targets in §6 are targets, not measured results.
- Automated checks passed: the default approval/Calendar/Pomodoro/Downloads suite; Downloads, launcher, Calendar, Pomodoro and host UI modes. Downloads checks include real watcher events, exclusive writers, long paths, opaque toast routing, idle timer shutdown, privacy, S geometry, one/four/many-row heights and text measurements at 100/125/150% DPI.

---

## 1. Summary

A card that appears **only while something is downloading** into the user's Downloads folder, at width **S (100 DIP)**:
- Normal: the download glyph inside a **progress ring**, the speed (`8.3 MB/s`) and the size so far (`142 MB`).
- Hover expands to a list of every active download, with file names, plus **Open folder**.
- When a download finishes, the ring closes and the card turns green for 4 s ("Done"); a click shows the file in Explorer.
- Nothing is shown, polled or animated while no download is running.

It works by watching the folder for the temp files browsers write (`.crdownload`, `.part`, `.opdownload`) and reading their size once a second. No browser extension, no network, no files written by the module.

**What it can't show:** the total size. The temp file only says how much has arrived, so there's no percentage or time remaining in v1. The ring is therefore an **activity** indicator: its arc steps round once per second while bytes arrive, freezes when the download stalls, and closes when it finishes [D-01]. With a known total (§12), the same ring becomes a real percentage.

## 2. What exists in the repo

| # | Finding | Evidence |
|---|---|---|
| R1 | Card modules implement `IPodCardModule` (Hidden/Mini/Normal/Expanded, content view, hover, click), optionally `IModuleLifecycle` (`Start`/`Stop` at pod window load/close) and `IPodModuleAccess` (drawer). | [V] `Modules/PodCardModule.cs`, `Modules/PodModuleAccess.cs`, `MainWindow.xaml.cs:361,417` |
| R2 | The S preset: card 100 × 40, shell 106 × 46. Normal text column 52 wide from x = 40; expanded body 84 wide; a single full-width button 84 × 24. Pomodoro already ships at S, with a 24 px circle at (8, 8). | [V] `Controls/PodVisualSpec.cs`, generic spec, `PomodoroCardView` |
| R3 | `ModuleAccessView` renders icon / subtitle / title / detail / secondary buttons for the drawer. Calendar and Antigravity use it. | [V] `Controls/ModuleAccessView.cs` |
| R4 | Settings: nested objects on `AppConfigData` (`Calendar`, `Pomodoro`), `SettingsService.UpdatePomodoro`-style mutators, `ResetToDefaults` keeps module settings. Module pages are partial classes `Views/SettingsWindow.<Module>.cs`. | [V] `Config/*`, `Views/SettingsWindow.Pomodoro.cs` |
| R5 | Generic toasts: `ShowModuleToast(module, key, …, moduleAllows)`, `RemoveModuleToast`, `SubscribeModule` (buffers activations that launch the app). Toasts carry only an opaque key, never content to act on. | [V] `Notifications/ToastNotificationService.cs` |
| R6 | The pod window is **layered** (`AllowsTransparency="True"`), and `CompositionTarget.Rendering` runs only while a morph is in progress. A looping animation would repaint the whole window every frame. Pomodoro's precedent: 1 Hz in-place updates, with ticking values kept out of `ContentKey` so they don't cross-fade. | [V] `MainWindow.xaml:10`, `MainWindow.xaml.cs:539-552`, `PomodoroModule.Presentation` |
| R7 | `PodCardHost` marshals `PresentationChanged` onto the UI thread, but modules keep their state single-threaded on the UI thread. `FileSystemWatcher` raises events on thread-pool threads. | [V] `Controls/PodCardHost.cs:79-83` |
| R8 | The window's maximum width is the sum of every card module's normal preset. | [V] `MainWindow.xaml.cs:205-212` |
| R9 | Testability pattern: a `…Services` record of replaceable delegates (clock, paths, toasts, system events) swapped in with `UseServices` before `Start`. | [V] `PomodoroServices`, `CalendarServices` |
| R10 | Test harness: default suite (`Tests/Program.cs` → `PomodoroTests.Run()` etc.) and UI modes (`--ui-pomodoro`, `--ui-calendar`, `--ui-launcher`) writing previews to `obj/`. | [V] `Tests/Program.cs:39-51` |
| R11 | Privacy mode exists only in Calendar: `CalendarSettings.PrivacyMode`, hotkey `Ctrl+Alt+Shift+B`. | [V] `Config/CalendarSettings.cs:20-21` |
| R12 | Calendar listens to `SystemEvents.PowerModeChanged` (resume), behind a `UseSystemEvents` service flag. | [V] `Modules/Calendar/CalendarModule.cs:163-170,267` |
| R13 | The Downloads path is hard-coded as `%USERPROFILE%\Downloads` in the client-file import dialog. That's wrong when the user has moved the folder. | [V] `Views/SettingsWindow.Calendar.cs:442` |
| R14 | Material Symbols live in `Controls/MaterialSymbols.cs` (Apache-2.0, licence already shipped). There's no `download` glyph yet. | [V] |

## 3. Behaviour

### 3.1 What counts as a download

Only files **directly inside** the watched folder (no subfolders) whose name ends with a known temp suffix, case-insensitive [D-10]:

| Suffix | Written by | Final name |
|---|---|---|
| `.crdownload` | Chrome, Edge, Brave, Vivaldi (Chromium) | name without the suffix |
| `.part` | Firefox; also yt-dlp | name without the suffix |
| `.opdownload` | Opera | name without the suffix |

Special names:
- **`Unconfirmed 123456.crdownload`** (Chromium, before the name is decided): displayed as "Download". A later rename to `photo.jpg.crdownload` is the *same* download.
- **`.part-Frag12`, `.ytdl`** (yt-dlp fragments and metadata): ignored; only the exact suffixes above count.
- **Firefox's zero-byte placeholder** with the final name: not a temp file, so ignored.

Anything else in the folder is ignored, including a download saved to another folder via "Save as" (§8).

### 3.2 Life of one download (tracker states)

| State | Entered when | Shown in pod | Probed |
|---|---|---|---|
| **Pending** | A temp file is created, or found by a scan | No | every 1 s, for up to 10 s |
| **Active** | Pending/Paused/Dormant and the size grew, and the item is ≥ 1 s old | Yes | every 1 s |
| **Paused** | Active with no growth for **10 s** | Yes, "Paused" | every 1 s |
| **Dormant** | Paused for **10 min**, or Pending for 10 s with no growth | No | every 30 s, plus a wake hint (§5.4) |
| **Completed** | The temp file is renamed to a non-temp name, or deleted while the final file exists | Green flash for **4 s** (held while hovered) | no |
| *(dropped)* | Deleted with no final file, or vanished from a rescan | No; disappears silently [D-06] | no |

Thresholds are constants in the tracker [D-05].

Why Pending/Dormant exist:
- A download that finishes in under a second (a small PDF) never becomes Active, so the pod doesn't flash an "in progress" card. It goes straight to Completed.
- Old `.crdownload` files left behind by a crashed browser are common. A startup scan finds them Pending, sees no growth, and parks them Dormant without ever showing them.
- A paused browser download stays visible as "Paused" for 10 minutes and then gets out of the way. It reappears if the user resumes it.

### 3.3 What the card shows

At S the 52 DIP text column has no room for a file name, so the normal card shows numbers only and names appear in the expanded list.

| Situation | Visibility | Surface | Ring (§4) | Subtitle (SemiBold 10) | Title (SemiBold 12) |
|---|---|---|---|---|---|
| Nothing visible | Hidden | — | — | — | — |
| One active | Normal | `#EDEDED` | arc stepping, `download` glyph | `8.3 MB/s` | `142 MB` |
| One paused | Normal | `#EDEDED` | arc frozen, dimmed | `Paused` | `142 MB` |
| Several active | Normal | `#EDEDED` | arc stepping | `3 files` | `11 MB/s` (combined) |
| Just finished (no other active) | Normal, 4 s | `#2DC66B` [D-03] | full ring, `download_done` | `Done` | `1.2 GB` |
| Several finished together | Normal, 4 s | `#2DC66B` | full ring, `download_done` | `Done` | `3 files` |
| Hovered | Expanded (§4) | as above | as above | | |

- The speed is the combined speed over the last 5 s. Before 2 samples, or below 1 KB/s, the subtitle reads `Starting` (one active) or keeps `3 files`.
- If something finishes while other downloads are still active, the card stays in the active form. The finished file shows as a "Done" row in the expanded list for 4 s.
- **Number widths:** a value of 1000 or more in a unit moves to the next unit (`1010 MB` → `0.99 GB`), so sizes and speeds never exceed four digits plus the unit. At SemiBold 12, `0.99 GB` should fit 52 DIP [A: measure at 100/125/150 %; fallback: drop the decimal].

### 3.4 Interaction

- **Hover:** expands after the shared 180/300 ms delays. While hovered, completion flashes don't expire.
- **Card background click** [D-07]:
  - active → open the watched folder
  - completion flash → **show the file selected in Explorer** and end the flash
- **Expanded row click:** a Done row → show in Explorer; an active row → open the folder (selecting a `.crdownload` is pointless).
- **Open folder** button in the expanded card.
- **There are no Pause/Cancel controls.** The pod can't control a browser's download; it only observes files.
- The module **never opens or runs a downloaded file**. Every action is "show in folder" (§5.11).

### 3.5 Notifications

- **Optional toast, off by default** [D-04]: "Download complete · Pod" — `ubuntu-24.04.iso · 5.8 GB`, with a **Show in folder** button. Browsers already notify on completion; the card flash covers the in-pod case.
- It respects the global toasts and Do-not-disturb switches plus the module toggle (the existing `moduleAllows` predicate).
- The key is `done-<id>`. The id→path map lives only in memory. If the toast launches the app after a restart, the key is unknown and **Show in folder** opens the Downloads folder instead.

## 4. Visual specification (S = 100, generic tokens unless noted)

**Normal (100 × 40):**
- Padding 8/5.
- **Progress ring** (the 24 × 24 icon slot at (8, 8)) [D-01]:
  - Track: a full circle, diameter 24 with a 2 DIP stroke drawn inside the slot (radius 11), black at 15 %.
  - Arc: black, 2 DIP stroke, round caps, **90° long**.
  - Glyph: Material Symbols `download` / `download_done` (outlined, weight 400), **14 DIP**, centred in the ring [A: path data copied from the upstream repo, like the existing glyphs].
- **How the ring moves:**

  | State | Arc |
  |---|---|
  | Active (any download grew this tick) | Start angle advances **30°** per tick, one turn every 12 s |
  | Active but no growth this tick | Holds its position |
  | Paused | Frozen, drawn at 40 % opacity |
  | Finished flash | Full 360° ring, `download_done` glyph, on the green surface |
  | Future, with a known total (§12) | Determinate: sweep = fraction downloaded, starting at 12 o'clock |

  - The arc **steps without a tween** [D-14]. A tween would start the pod's render loop for part of every second; on the layered window that's the one thing that costs real CPU (R6).
  - So the ring only moves when bytes actually arrive, and a stall is visible at a glance.
- **Text column** from x = 40, 52 wide: the generic compact stack (13-high subtitle, 1 gap, 16-high title), holding the numbers from §3.3. Tabular figures or fixed-width digit cells, as Pomodoro does, so the text doesn't jitter each second.
- **Updates:** once a second the arc angle and the text change in place. There's no morph. A state change (first download, paused, finished, count change) cross-fades as usual.
- **Accessibility:** the ring's automation name reads "Downloading, 142 MB, 8.3 MB/s" (or "Paused" / "Done").

**Expanded (100 × measured height):**
- **Header (26 high):** the same ring at y = 1, then subtitles "Downloads" (SemiBold 10) and `2 active` (Medium 10) in the 52 DIP column [A: "Downloads" fits 52 at SemiBold 10].
- **Rows** (section gap 6, then 6 between rows), up to 4, then `+N more`. Each row, 84 wide:
  - line 1: file name (Medium 10) with a **middle ellipsis** that keeps the extension: `ubunt….iso`
    - WPF only trims at the end, so `DownloadsCardView` measures with `FormattedText` and cuts the stem.
    - That matters for usability and for safety: the real extension must stay visible (§5.11).
  - line 2 (Medium 10): `142 MB · 8.3 MB/s`, falling back to `8.3 MB/s` when that doesn't fit 84 DIP (measured); `Paused · 142 MB`; or `Done · 1.2 GB`

  Rows are buttons, so a press never starts a pod drag.
- **Action:** **Open folder**, secondary style, full body width 84 × 24.
- **Padding** 8/5/8. Heights: 1 row = 5 + 26 + 6 + 26 + 6 + 24 + 8 = **101**; 4 rows = **197**; 4 rows + `+N more` (13 high, 6 gap) = **216**.

**Drawer:** the plain `download` glyph (no ring) on `#EDEDED`.

**Privacy mode** [D-08]: the normal card shows no names anyway. Expanded rows read "File 1", "File 2"…, and toasts say "A download finished"; sizes and speed stay.

## 5. Architecture

```
ModuleRegistry ─► DownloadsModule : IPodCardModule, IPodModuleAccess, IModuleLifecycle
                    │ Presentation · 1 s DispatcherTimer (only while Pending/Active/Paused/flash)
                    │ CreateContentView → DownloadsCardView · CreateAccessView → ModuleAccessView
                    ├─ DownloadFolderWatcher   FileSystemWatcher → events marshalled to the UI thread
                    ├─ DownloadTracker         pure state machine (§3.2), monotonic clock, no I/O
                    ├─ TempFileRules           suffixes, display/final names, sanitising
                    ├─ FileSizeProbe           CreateFileW(FILE_READ_ATTRIBUTES) + GetFileSizeEx
                    ├─ KnownFolders.Downloads  SHGetKnownFolderPath(FOLDERID_Downloads)
                    └─ ShellReveal             SHOpenFolderAndSelectItems
Config/DownloadsSettings (in config.json) ─ Settings → Modules → Downloads page
```

**New files** (rough size):

| File | Purpose | ~Lines |
|---|---|---|
| `Native/KnownFolders.cs` | Downloads folder lookup | 30 |
| `Native/FileSizeProbe.cs` | Size read that never blocks the browser | 50 |
| `Native/ShellReveal.cs` | Show-in-folder and open-folder | 50 |
| `Modules/Downloads/TempFileRules.cs` | Suffix rules, names, sanitiser, byte/speed formatting | 120 |
| `Modules/Downloads/DownloadTracker.cs` | State machine | 250 |
| `Modules/Downloads/DownloadFolderWatcher.cs` | Watcher, rescan, error recovery | 120 |
| `Modules/Downloads/DownloadsModule.cs` | Module, services, presentation, demo | 330 |
| `Controls/ProgressRing.cs` | Track + arc around the icon; activity and (future) determinate modes | 70 |
| `Controls/DownloadsCardView.xaml(.cs)` | Normal/expanded/finished view, middle ellipsis | 250 |
| `Config/DownloadsSettings.cs` | Settings model | 25 |
| `Views/SettingsWindow.Downloads.cs` + XAML page | Settings page | 120 |
| `Tests/DownloadsTests.cs` + `--ui-downloads` | Tests and previews | 400 |

Edits: `ModuleRegistry` (register), `SettingsService` (`DownloadsEnabled`, `Downloads`, `UpdateDownloads`, keep on reset), `AppConfigData.Downloads`, `MaterialSymbols` (`Download`, `DownloadDone`), `SettingsWindow.xaml(.cs)` (Modules card + page), `SettingsWindow.Calendar.cs:442` (use `KnownFolders.Downloads`, R13), `CalendarModule` (read privacy through the shared accessor, §5.11), README.

### 5.1 `KnownFolders.Downloads`
- `SHGetKnownFolderPath({374DE290-123F-4565-9164-39C4925E467B}, 0, IntPtr.Zero, out ptr)`, then `Marshal.PtrToStringUni` and `CoTaskMemFree`.
- Fallback: `%USERPROFILE%\Downloads`. .NET has no `SpecialFolder.Downloads`.
- Resolved on `Start` and on resume. A relocation while the app runs is picked up then.

### 5.2 `TempFileRules`
- `TryParse(path, out TempFileInfo)`: suffix, browser family, `IsUnconfirmed`, expected final path, display name.
- `Sanitize(name)`:
  - removes Unicode format characters (category Cf: bidi overrides U+202A–202E and U+2066–2069, U+200E/F, zero-width characters) and control characters
  - collapses whitespace and caps the name at 120 characters
- Formatting, in base 1024 with Explorer's labels:
  - sizes: `512 KB`, `142 MB`, `1.2 GB` (one decimal below 10, else whole numbers)
  - speed: `850 KB/s`, `8.3 MB/s`
  - a value of 1000 or more moves to the next unit (`0.99 GB`), keeping every string within the 52 DIP column (§3.3)

### 5.3 `FileSizeProbe` (the part that keeps the browser safe)

```csharp
// FILE_READ_ATTRIBUTES isn't subject to share-mode checks, so this works even if the browser
// opened the file with no sharing; FILE_SHARE_DELETE means we can never block its final rename.
using var h = CreateFileW(LongPath(path), FILE_READ_ATTRIBUTES,
    FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
if (h.IsInvalid) return null;
return GetFileSizeEx(h, out long size) ? size : null;
```

- Open, query, close on every probe; **no handle is ever held**. Each probe is three cheap syscalls.
- The size comes from the open file, not the directory entry. Directory listings (and possibly `FileInfo.Length` [A: check]) lag behind while the browser is writing.
- `LongPath` adds `\\?\` for paths over 260 characters.

### 5.4 `DownloadFolderWatcher`
- One `FileSystemWatcher`:
  - `Path` = folder, `IncludeSubdirectories = false`, `Filter = "*"`
  - `NotifyFilter = FileName | Size`, `InternalBufferSize = 32 KB`
- Filtering happens in code, which avoids relying on how the OS filter treats renames whose old and new names match differently [A].
- **`FileName` events** (Created / Renamed / Deleted) drive the tracker.
- **`Size` events are only a wake hint** for a Dormant item (resumed download). Every other `Size` event is dropped with a dictionary lookup, and sizes always come from the probe.
- Events are posted to the UI dispatcher (`BeginInvoke`); the tracker is touched only on the UI thread.
- **`Error`** (buffer overflow, folder gone): rescan after 500 ms. If the folder no longer exists, dispose the watcher, show the status "Downloads folder not found" in Settings, and retry on resume and when Settings opens.
- **Rescan** = enumerate the folder once (a few ms even with thousands of files), then `tracker.Reconcile(found, now)`. It runs on `Start`, after `Error`, and on resume.

### 5.5 `DownloadTracker` (pure, fully unit-tested)
- **Clock:** a monotonic `TimeSpan` (`Stopwatch`), injected. Wall-clock or time-zone changes can't distort speeds.
- **Item:** `Id`, `TempPath`, `DisplayName`, `Family`, `FirstSeen`, `LastGrowth`, `Bytes`, the last 6 `(time, bytes)` samples, `State`, `FinalPath`, `CompletedAt`.
- **Inputs:**
  - `Appeared(path, size, now, fromScan)`
  - `Renamed(old, new, now)`: temp→temp keeps the item and its samples; temp→non-temp completes; non-temp→temp acts as `Appeared`
  - `Removed(path, now, finalExists)`
  - `Sample(path, size?, now)`
  - `Wake(path)`
  - `Reconcile(set, now)`
  - `SetHeld(bool)` (hover holds the flash)
- **Outputs:**
  - `Snapshot(now)`: visible items ordered newest first, aggregates, the presentation form and the ring state
  - **`ActivityStep`**: an integer that increases by one on each tick in which any visible item grew. The ring angle is `ActivityStep × 30°`, so the ring is a pure function of the tracker and is tested without UI
  - `DrainCompletions()`: for toasts
  - **`NextTick(now)`**: 1 s while anything is Pending/Active/Paused; the flash expiry; 30 s while only Dormant items exist; **`null` when there's nothing to watch**, so the timer stops
- **Speed:** bytes gained over the sample window ÷ elapsed time. A gap over 5 s between samples (sleep, a stalled dispatcher) resets the window instead of producing a huge or zero speed.
- **Limits:** at most 64 items are probed per tick, chosen by most recent activity, so a folder with hundreds of orphans can't grow the cost.

### 5.6 `DownloadsModule`
- `DownloadsServices`, following the existing pattern:
  - `Clock`, `ResolveFolder`, `ProbeSize`, `FileExists`, `Enumerate`
  - `Reveal`, `OpenFolder`
  - `ShowToast`, `RemoveToast`, `UseToastRouting`
  - `UseWatcher`, `UseSystemEvents`
- **Presentation:** Hidden when disabled or nothing is visible; Normal; Expanded while hovered. `NormalSize = Small`. `HoldsPointerCriticalUi = false`.
  - `ContentKey = $"{visibility}|{form}|{count}|{privacy}"`. It excludes bytes, speed and the ring angle, so per-second updates refresh in place.
- **Tick:** probe → `Sample` → raise `PresentationChanged` only if the snapshot text or ring state changed → reschedule from `NextTick`. There's one `DispatcherTimer`, stopped whenever `NextTick` is `null`.
- **Lifecycle:**
  - `Start` (if enabled): resolve the folder, start the watcher, rescan, subscribe to toasts and `PowerModeChanged` (resume → re-resolve + rescan).
  - `Stop`: dispose all of them and clear the tracker.
  - Toggling the module in Settings does the same immediately.
- **Persistence: none.** Nothing is written to disk; the state is rebuilt by scanning [D-13].
- **Drawer (`IPodModuleAccess`):** `ModuleAccessView` with subtitle "Downloads" and title `No active downloads` / `2 downloads`. Detail: the last file finished this session (`ubuntu.iso · 2 min ago`, in memory only). Actions: **Open folder**, **Settings**.
- **Demo kinds:** `Single`, `Several`, `Paused`, `Finished`, `FinishedSeveral`, `Expanded`, `ExpandedMany`, `Privacy`.

### 5.7 `ProgressRing`
- A small `FrameworkElement` drawing two `Path`s in the 24 DIP slot: the track ellipse and an arc (`ArcSegment`), plus the glyph child.
- Properties: `StartAngle`, `SweepAngle` (90 for activity, 360 for done, `fraction × 360` for the future determinate mode), `ArcOpacity`.
- A property change rebuilds one frozen `PathGeometry` (a few objects, once per second). No storyboards, no `CompositionTarget.Rendering`.
- Reused by the expanded header. Pomodoro or Calendar could adopt it later; that's not in scope.

### 5.8 `DownloadsCardView`
- One `UserControl`: a normal row (ring + numbers), an expanded header with a rows `ItemsControl`, and the action.
- It raises `RowPressed(id)` and `OpenFolderPressed`; the module resolves ids to paths.
- The middle-ellipsis helper caches measurements per (text, width, DPI).

### 5.9 Settings
- **Stored:** `AppConfigData.Downloads`:
  - `Enabled` (default false)
  - `ShowFinished` true (the 4 s flash)
  - `NotificationsEnabled` false
- **Modules page:** a "Downloads" card with a toggle and ⚙, linking to a **Downloads page** with:
  - the enable toggle
  - "Show when a download finishes"
  - "Notify when a download finishes"
  - the watched folder (read-only path + **Open**)
  - a status line (`Watching C:\Users\…\Downloads · 1 active`, or the not-found error)
- **Reset to defaults** keeps these values, like the other modules [D-12].
- **Demo page:** the demo kinds from §5.6.

### 5.10 Toasts
Use the existing generic API: `ShowModuleToast("downloads", "done-<id>", …, c => c.Downloads.Enabled && c.Downloads.NotificationsEnabled)`. Several completions within 2 s collapse into one toast ("3 downloads complete").

### 5.11 Security and privacy
- **File names are attacker-chosen** (a website names the file), so:
  - display names are sanitised (§5.2), which strips right-to-left overrides that could disguise `invoice‮fdp.exe` as a PDF
  - the middle ellipsis keeps the real extension visible
- **Actions use the tracker's path, never the displayed name.** Before acting, the module re-validates:
  - `Path.GetFullPath(path)` is directly inside the watched folder
  - the file exists
- **Show in folder** uses `ILCreateFromPathW` + `SHOpenFolderAndSelectItems` (no command line, so no argument parsing to exploit). Open folder uses `ShellExecute` on the folder path only.
- **Never opens or executes a download** [D-07].
- **Privacy mode** [D-08]: a small `PodPrivacy.IsOn` accessor reads the existing `Calendar.PrivacyMode` flag, and `SettingsService`'s `Calendar` change notification refreshes the Downloads card. The `Ctrl+Alt+Shift+B` hotkey therefore hides download names too. The hotkey stays registered by Calendar, so with Calendar disabled the flag can only be changed from Settings [A: decide later whether to move the hotkey to the app when privacy becomes app-wide].
- **Data:** file names and sizes stay in memory; nothing is logged or sent anywhere. Add a line to the privacy page saying so.

## 6. Resource budget (acceptance targets)

| Situation | What runs | Target |
|---|---|---|
| Module on, nothing downloading | One watcher (a single pending OS directory-change request + 32 KB buffer); **no timer** | 0.0 % CPU; < 1 MB extra private memory vs module off |
| Orphan temp files present | One probe per orphan every 30 s | unmeasurable |
| Downloading | One probe/s per active file; one text and ring-geometry update and one layered-window repaint per second (the ring steps, it doesn't animate) | ≤ 0.1 % average CPU on a laptop |
| Hover / state change | The normal 300 ms morph | as today |

Why it stays cheap:
- Events tell the module when to start and stop.
- Polling happens only while a download is live.
- There's no continuous animation (R6).

Verification is in §9 (Process Explorer over a 1-hour download: CPU, handle count, private bytes).

## 7. Layout with other modules

- **Registry order:** Antigravity, Calendar, Pomodoro, **Downloads** [D-11].
- **Shell widths:**
  - Downloads alone: 106.
  - Beside Antigravity's Mini: 40 + 3 + 100 + 6 = 149.
  - Beside a running Pomodoro: 100 + 3 + 100 + 6 = 209.
  - Everything at normal width: 200 + 150 + 100 + 100 + 3 × 3 + 6 = **565**.
- **Window width:** the maximum host width grows automatically (R8). The drawer gains one mini.
- **Approval anchoring:** unchanged. Antigravity stays still, and Downloads appearing grows the shell to the right.

## 8. Edge cases

| Case | Behaviour |
|---|---|
| Tiny download finishes in < 1 s | Never Active; finished flash only (if enabled) |
| Many files at once (a batch of images) | One card; finished flashes merge into "3 files" |
| Browser paused | "Paused" after 10 s, hidden after 10 min, back when it grows |
| Network stall | Same as paused (we can't tell them apart); a short stall is shorter than 10 s |
| Cancelled in the browser | Temp deleted, no final file → disappears silently |
| User deletes a `.part` | Same |
| Orphans from a browser crash | Found by the startup scan, Pending → Dormant, never shown |
| "Save as" to another folder | Chromium's temp leaves Downloads → disappears silently; not tracked elsewhere (v1) |
| Same file downloaded twice (`file (1).zip.crdownload`) | Distinct paths, distinct items |
| Firefox completion (`x.part` replaces placeholder `x`) | Renamed temp→final → Completed; a deleted temp with the final present → also Completed [A: exact event sequence] |
| Chromium parallel downloading | The file length can jump ahead of bytes received. The size shown may run ahead and speed may spike; the 5 s window smooths it [A] |
| A browser that preallocates the full size | The size never grows → never shown. Must be ruled out per browser in the manual matrix [A] |
| Watcher buffer overflow | `Error` → rescan; at worst a completion is reported late, never twice |
| Downloads folder moved or missing | Re-resolved on start and resume; missing → status in Settings, retry |
| Sleep mid-download | Resume → rescan; the speed window resets |
| Antivirus scanning the finished file | No effect: we read attributes only and never hold a handle |
| Path > 260 characters | `\\?\` prefix in the probe |
| Privacy mode | Names hidden in expanded rows and toasts (§4); toggled by Calendar's hotkey or Settings |
| Module disabled mid-download | Watcher disposed, card hidden, nothing persisted |

## 9. Testing

- **Rules and formatting** (default suite):
  - every suffix, case-insensitive
  - `Unconfirmed 123.crdownload` → "Download"
  - `.part-Frag1` and `.ytdl` ignored
  - final-name derivation
  - bidi and zero-width stripping
  - byte and speed strings at the unit boundaries
- **Tracker** (fake monotonic clock):
  - Pending hidden; Active after growth and 1 s
  - Paused at 10 s; Dormant at 10 min; a wake returns it to Active
  - temp→temp rename keeps the samples
  - rename to final → flash 4 s → gone, and hover holds the flash
  - delete with and without a final file
  - `Reconcile` after an overflow (no double completion)
  - scan orphans never shown
  - a resume gap resets speed
  - aggregates; the 64-probe cap
  - `ActivityStep` advances only on ticks with growth, holds while paused, and the ring state is full when finished
  - **`NextTick` is `null` with nothing tracked and 30 s with only Dormant items**
- **Probe** (temp directory):
  - grows while a `FileStream` opened with `FileShare.None` writes
  - a concurrent rename loop never fails while probes run (proves the probe never blocks the browser)
  - over-260-character paths
- **Watcher integration** (temp directory, real `FileSystemWatcher`): create → write → rename produces Completed within 2 s; delete produces a drop; overflow simulated via `Error` triggers a rescan.
- **Module:**
  - Presentation Hidden ↔ Normal ↔ Expanded; `ContentKey` stable across ticks
  - privacy text, and that toggling `Calendar.PrivacyMode` refreshes the Downloads card
  - disable clears everything
  - toast activation: a known key reveals the file, an unknown key opens the folder
  - reveal rejects paths outside the folder
  - drawer content when idle and when active
- **UI** (`--ui-downloads`, previews `obj/downloads-*.png`):
  - card 100 × 40
  - the ring stays inside its 24 DIP slot; the arc is 90° at 0/30/330°, dimmed when paused, full when finished; the 14 DIP glyph is centred
  - `0.99 GB`, `999 KB/s`, `Starting` and `Paused` fit the 52 DIP column at 100/125/150 % DPI
  - the middle ellipsis keeps the extension and fits 84 DIP; the row's second line falls back to speed only when needed
  - expanded heights 101 (1 row), 197 (4 rows) and 216 (4 rows + `+N more`)
  - the finished surface is green
  - shell widths 106 / 149 / 209 / 565
- **Manual matrix:**
  - Chrome, Edge, Firefox, plus Opera/Brave if available, and yt-dlp
  - a small file, a 1 GB file, pause/resume, cancel, Save-as elsewhere, killing the browser mid-download, sleep mid-download, two parallel downloads
  - per browser, confirm: no preallocation, the completion event sequence, that Firefox writes `.part` in Downloads rather than `%TEMP%` [A]
  - **Resources:** Process Explorer over a 1-hour download, checking CPU, a stable handle count and flat private bytes; idle CPU 0.0 % with the module on

## 10. Milestones (each behind the module toggle, default off)

| M | Scope | Exit |
|---|---|---|
| D0 | `KnownFolders`, `FileSizeProbe`, `ShellReveal`, `TempFileRules` + formatting; switch the Calendar import dialog to `KnownFolders.Downloads` | Rules + probe tests |
| D1 | `DownloadTracker` | Tracker tests |
| D2 | `DownloadFolderWatcher`, `DownloadsModule` (presentation, timer, lifecycle, drawer), settings model, registry entry | Watcher + module tests; a real download shows in the pod |
| D3 | `ProgressRing`, `DownloadsCardView` (normal, expanded, finished, middle ellipsis), glyphs, demo states | UI previews |
| D4 | Settings page, toasts, privacy mode via `PodPrivacy`, README + privacy page line, manual matrix + resource check | Full suite + §6 targets met |
| D5 (stretch) | Extra watched folders (up to 4, chosen in Settings) | Tests per folder |

**Rough effort:** about 1.5 days for D0–D2 (a working card) and 1.5–2 days for D3–D4 (polish, settings, tests, manual matrix).

## 11. Risks

| Risk | Mitigation |
|---|---|
| A browser preallocates or writes sparse chunks, so sizes mislead | Per-browser manual check; the 5 s speed window; a sparse jump only overstates "size so far", which is labelled as such |
| The browser changes its temp naming | Suffix list in one place (`TempFileRules`); unknown files are simply ignored |
| Watcher events missed (overflow, network folder) | Rescan on `Error` and resume; the probe, not events, is the source of truth for sizes |
| The probe interferes with the browser | Attribute-only access, full sharing, no held handle; a concurrency test (§9) |
| Spoofed file names | Sanitising, a visible real extension, actions by validated path only, never execute |
| Users expect a percentage | The ring reads as activity (a short arc that steps round, never fills); the copy shows size so far and speed; §12 is the path to real percentages |
| A stepping ring looks jerky | 30° steps at 1 Hz are deliberate; if it reads badly in review, try a short tween (D-14) and measure its CPU cost first |

## 12. Future: exact progress (not v1)

Real totals need the browser to report them:
1. A small extension using `chrome.downloads.onChanged` (Chromium) or `browser.downloads` (Firefox), which provide `totalBytes` and `bytesReceived`.
2. A native-messaging host registered under `HKCU\Software\Google\Chrome\NativeMessagingHosts\…` (and the Edge and Firefox equivalents) that forwards to the existing named pipe (`Ipc/NamedPipeServer.cs`).
3. The tracker accepts an optional total per item. The ring switches to determinate mode (sweep = fraction downloaded), the card gains an ETA, and folder watching remains the fallback.

The cost is one extension per browser family, store listings, and host registration in the installer.

## 13. Decision register

### Decided by the owner (14 October 2026)

| ID | Decision | Outcome |
|---|---|---|
| — | Detection | Watch the Downloads folder for browser temp files; no extension in v1 |
| — | Constraint | Cheap to build and light on resources (§6 targets) |
| D-01 | Progress visual | A progress ring around the icon: an activity arc in v1, determinate once a total is known (§12) |
| D-02 | Width | S = 100; file names only in the expanded list |
| D-03 | Finished flash | On, 4 s, green `#2DC66B` (Antigravity's Done colour), full ring, `download_done` glyph |
| D-08 | Privacy mode | Honour Calendar's existing privacy flag through a shared accessor; promote it to an app-wide setting later |

### Open (recommendations used until answered)

| ID | Decision | Recommendation |
|---|---|---|
| D-04 | Completion toast | Available, off by default |
| D-05 | Thresholds | Shown after first growth and ≥ 1 s; Paused at 10 s; hidden at 10 min; Pending gives up at 10 s; Dormant re-probe 30 s |
| D-06 | Cancelled downloads | Disappear silently; no "Cancelled" state |
| D-07 | Clicks | Active → open folder; finished → show the file in Explorer. Never open or run a file |
| D-09 | Watched folders | The known Downloads folder only; extra folders as stretch D5 |
| D-10 | Temp suffixes | `.crdownload`, `.part`, `.opdownload`; fixed in code, not user-editable |
| D-11 | Registry order | After Pomodoro |
| D-12 | Reset to defaults | Keeps Downloads settings (as Calendar and Pomodoro do) |
| D-13 | Persistence | None; rebuilt from a folder scan on start |
| D-14 | Ring motion | Instant 30° steps once per second, 90° arc; no tween (keeps the render loop idle) |
