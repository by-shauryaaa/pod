# Screenshots module: implementation plan

> **Superseded by [standard-mods-plan.md](standard-mods-plan.md) §3.1** (Turquoise `#42E9D5` card color, `ScreenshotFrame2` icon, direct click-to-open, drag-and-drop from card, Capture mini and Recent screenshots expandable mini).

21 October 2026. Planning only; no code has been written. Sources:
- the working tree on `main` at `6a4eda4` (Downloads, Music and Scrobbler uncommitted)
- [generic-pod-visual-spec.md](generic-pod-visual-spec.md), [downloads-module-plan.md](downloads-module-plan.md) (the folder-watching pattern this module reuses)
- the owner's Figma frames shared on 21 October 2026: **Normal L**, **Expanded L**, **Multiple – Expanded L** (screenshots only; node links not yet shared)
- CSS exported from Figma for **Normal L** and **Expanded L** (21 October 2026); **Multiple – Expanded L** not yet exported
- the owner's answers on 21 October 2026: the centred, icon-less layout is intentional (S-03); the Normal card is 200 × 40 (S-04); a `+N` badge on the last tile (S-05); **Copy all** for several (S-06); the stacked-folder icon copies the folder path (S-07)

**Legend**
- **[V]**: verified in the repo.
- **[A]**: an assumption to check during implementation.
- **[F]**: a measurement to read from the Figma frames. Numbers marked [F] below are estimates from the shared screenshots and must not be used as final values.
- **[S-nn]**: a decision. §13 lists the decided ones and the ones still open.

**Implementation notes (21 October 2026)**
- S0–S4 are implemented in the working tree, off by default. Files: `Native/FolderWatcher.cs` (the generalised watcher; `DownloadFolderWatcher` is now a thin subclass), `Native/KnownFolders.Screenshots`, `Native/ShellReveal.Files`, `Modules/Screenshots/*` (rules, tracker, `ScreenshotImages` for decoding, clipboard, module), `Controls/ScreenshotsCardView.cs`, `Config/ScreenshotsSettings.cs`, `Views/SettingsWindow.Screenshots.cs`, `Tests/ScreenshotsTests.cs`, `Tests/ScreenshotsUiTests.cs` (`--ui-screenshots`, previews in `obj/screenshots-*.png`).
- Normal L and Expanded L follow the measured CSS. **Multiple – Expanded L is built from estimates** until its CSS is exported: two equal mosaic columns with a 3 gap and radius 8 tiles, and file rows 12 high with a 2 gap, which makes the card **224** high.
- A file counts as ready when two length readings 250 ms apart agree **and** it ends with its format's end marker (PNG `IEND`, JPEG `FFD9`). The marker check is needed: Windows' image decoder accepts a half-written PNG without error and leaves the missing rows blank.
- **Copy text** (added 21 October 2026 at the owner's request): a 12 × 12 `document_scanner` icon left of the folder icon, for a single screenshot only (it reads one picture). It uses Windows' built-in `Windows.Media.Ocr` with the user's profile languages, on this device. Success turns the icon into a check for 1.5 s; no text shows `No text found` in the file row; no installed recognition language shows `Text recognition isn't available`. With the extra icon the file name is 140 wide instead of 156. **Not designed in Figma yet.**
- Button labels are explicit `TextBlock`s, like Join Now and Allow, because the app's global `TextBlock` style otherwise paints the Copy label black on the black button.
- Drag-out carries the file only (`FileDrop`), which every drop target accepts; **Copy** also carries the PNG bytes and a bitmap. Copy decodes the full-size image on the UI thread (tens of ms for a 4K PNG).
- The card clips its own rounded corners: the card host clips to a rectangle only, and the Normal preview runs past the card's bottom edge.
- In privacy mode the header keeps `N images` (a count isn't sensitive) but hides dimensions, names and images.
- Not yet done: the manual matrix in §9 (paste and drag into real apps, OneDrive redirection, Snipping Tool settings) and the README privacy page line on the hosted site.

---

## 1. Summary

A card that appears **when a screenshot is saved** to the Windows Screenshots folder, at width **L (200 DIP)**:
- Normal: a centred line `Just now  1920x1080`, with the top of the screenshot peeking out below it.
- Hover expands to a large preview, the file name with a **copy folder path** button, and **Go to folder** / **Copy**.
- Several screenshots taken while the card is up merge into one card: a three-tile mosaic, `3 images`, up to three file names, and **Go to folder** / **Copy all**. More than three shows `+N` on the last tile.
- The preview can be **dragged out** into a chat, email or Explorer window.
- After about 5 seconds without a hover, the card hides. Nothing is shown, polled or decoded while no screenshot arrives.

It works by watching one folder with the same kind of `FileSystemWatcher` the Downloads module uses. No clipboard monitoring, no network, no files written by the module.

**What it doesn't cover (v1):** snips that are only copied to the clipboard and never saved (Snipping Tool with auto-save off), screen recordings (`Videos\Screen Recordings`), and screenshot tools that save elsewhere (ShareX, Greenshot, Steam) [S-15].

## 2. What exists in the repo

| # | Finding | Evidence |
|---|---|---|
| R1 | Card modules implement `IPodCardModule`, optionally `IModuleLifecycle` and `IPodModuleAccess`. The host owns geometry; modules pick visibility, colour and a content key. | [V] `Modules/PodCardModule.cs`, `Modules/PodModuleAccess.cs` |
| R2 | The L preset: card 200 × 40, shell 206 × 46; expanded body 184 wide; paired buttons 90 × 24 with a 4 gap. | [V] `Controls/PodVisualSpec.cs`, generic spec |
| R3 | `DownloadFolderWatcher` is already a thin wrapper (watcher → UI dispatcher, `Error` → rescan) but its event filter is hard-wired to `TempFileRules`. | [V] `Modules/Downloads/DownloadFolderWatcher.cs:22-33` |
| R4 | `KnownFolders` resolves only Downloads, through `SHGetKnownFolderPath` with a fallback. | [V] `Native/KnownFolders.cs` |
| R5 | `ShellReveal.File` selects **one** item with `SHOpenFolderAndSelectItems(pidl, 0, …)`; `ShellReveal.Folder` opens a folder. | [V] `Native/ShellReveal.cs` |
| R6 | A press on any `ButtonBase` inside a card skips the pod's drag and click handling. Anything that must not drag the pod (rows, tiles, the preview) has to be a button. | [V] `MainWindow.xaml.cs:595` |
| R7 | Hover collapses 300 ms after the pointer leaves the card. A drag-out leaves the card immediately, so the view would be torn down mid-drag unless the module holds its hover. | [V] `PodCardHost`, generic spec |
| R8 | Music decodes artwork off the UI thread into small frozen bitmaps, caches a few in memory and nothing on disk; `ArtPalette` derives a card tint from pixels. | [V] `Modules/Music/AlbumArtLoader.cs`, `ArtPalette.cs` |
| R9 | `PodPrivacy.IsOn` reads Calendar's privacy flag; Downloads refreshes on `SettingsService.Calendar` changes. | [V] `Utils/PodPrivacy.cs`, `DownloadsModule.SettingsChanged` |
| R10 | The only clipboard use today is `Clipboard.SetText` in the Calendar settings page. There's no drag-out anywhere yet. | [V] `Views/SettingsWindow.Calendar.cs:560` |
| R11 | `ModuleAccessView` (the drawer view) renders an icon, text and buttons only; it has no image slot. | [V] `Controls/ModuleAccessView.cs` |
| R12 | Registry order is Antigravity, Calendar, Pomodoro, Downloads, Music, Scrobbler. | [V] `Modules/ModuleRegistry.cs:166-174` |
| R13 | Test harness: default suite plus `--ui-<module>` modes writing previews to `obj/`. | [V] `Tests/Program.cs:39-62` |
| R14 | The project targets `net10.0-windows10.0.19041.0` with WPF, so WIC decoding (`BitmapDecoder`) and the WPF `Clipboard`/`DragDrop` APIs are available with no new packages. | [V] `AgyPet.csproj` |

## 3. Behaviour

### 3.1 What counts as a screenshot

A file that **appears directly inside** the Screenshots known folder (no subfolders), with extension `.png`, `.jpg` or `.jpeg` (case-insensitive) [S-16], and that:
- was created or renamed into the folder while the module is running (files already there at start are never shown), and
- has a **creation time within the last 30 s** when it's first readable. That filters out files moved in from elsewhere (a move keeps the old creation time) and OneDrive restoring old files [A: check what OneDrive Files On-Demand does to creation times].

Writers covered:

| Source | Writes | Name |
|---|---|---|
| Win+PrtScn | `Pictures\Screenshots` | `Screenshot (123).png` |
| Snipping Tool (Win+Shift+S, PrtScn key) with auto-save on, the Windows 11 default | `Pictures\Screenshots` unless the user changed it [A] | `Screenshot 2026-10-21 143205.png` |
| OneDrive "save screenshots to OneDrive" | `OneDrive\Pictures\Screenshots` | Only covered if the known folder points there [A: check redirection] |

### 3.2 Waiting for the file to be complete

The writer creates the file and then fills it, so the first event can see a zero-byte or locked file.
- On `Created`/`Renamed`, wait **250 ms**, then try to open it with `FileShare.ReadWrite | FileShare.Delete` and read the image header (`BitmapDecoder` with `BitmapCreateOptions.DelayCreation`).
- If it's locked, empty or fails to decode, retry at 250 ms intervals for up to **3 s**, then give up silently.
- **Never hold a handle** between attempts, so the writer and Explorer are never blocked.

### 3.3 Batches and lifetime

| State | Entered when | Shown in pod |
|---|---|---|
| **Hidden** | Nothing arrived recently, or the visible time ran out | No |
| **Showing** | A screenshot became readable | Normal (one) or Normal "several" |
| **Held** | The card is hovered, or a drag-out is in progress | Expanded |
| **Lingering** | The hover ended | Normal, for 2 s, then Hidden |

- Visible time: **5 s** after the latest screenshot arrives [S-10]. A new arrival restarts it.
- **Batch:** screenshots that arrive while the card is visible join the same card. When the card hides, the batch ends; the next screenshot starts a new one.
- A batch keeps up to **3 tiles and 3 file names**, newest first. The badge on the third tile reads `+N` where N = batch size − 3 [S-05].
- If a file in the batch is deleted or renamed away, it's dropped from the batch. If the batch becomes empty, the card hides (§8).

### 3.4 What the card shows

| Situation | Visibility | Header (centred) | Body |
|---|---|---|---|
| Nothing new | Hidden | — | — |
| One screenshot | Normal | `Just now  1920x1080` | Top of the preview, clipped by the card edge |
| Several | Normal | `Just now  3 images` | Top of the newest preview [A: or the mosaic; confirm with design] |
| One, hovered | Expanded | `Just now  1920x1080` | Preview · file row with the copy-folder-path icon · **Go to folder** · **Copy** |
| Several, hovered | Expanded | `Just now  3 images` | Mosaic (§4) · up to 3 file rows, copy-folder-path icon on the first · **Go to folder** · **Copy all** |
| Privacy mode | as above | `Just now` only | No image (§4, S-11) |

- `Just now` is the only time text the card needs: it never stays up for longer than a hover. The drawer (§5.8) shows `2 min ago` style times.
- The dimensions are the image's pixel size from the decoder header, e.g. `1920x1080`, matching the design.

### 3.5 Interaction

- **Hover:** expands after the shared 180/300 ms delays, and holds the card while hovered.
- **Card background click** (Normal): show the newest screenshot selected in Explorer, and hide the card [S-18].
- **Tile click** (several): show that file selected in Explorer [S-18].
- **Drag** the preview or a tile out of the pod: drag the file (§5.6). The card stays expanded until the drag ends.
- **Copy** (one): put the image on the clipboard as both a picture and a file (§5.5). **Copy all** (several): put every file in the batch on the clipboard as files [S-06].
- **Copy folder path** (the stacked-folder icon in the file row): copy the Screenshots folder's path as text [S-07].
- **Go to folder:** open the folder with the batch's files selected [S-17].
- After any copy, show a short confirmation (§4, S-12).
- The module **never opens, edits, moves or deletes** a screenshot. Every action is copy, drag or show in folder.

### 3.6 Notifications

None [S-20]. Snipping Tool already shows its own toast, and the pod card is the in-app notice. The card's whole point is to be fast; a second toast would duplicate it.

## 4. Visual specification (L = 200)

The layout is **deliberately different** from the other modules [S-03]: there's no 24 × 24 icon slot and the header text is centred, because the screenshot itself is the identity. Shared tokens still apply where the design uses them: the shell, card radius 20, Geist SemiBold/Medium, the button and description-box styles.

**Normal L** and **Expanded L** below are **measured** from the CSS the owner exported from Figma on 21 October 2026. Only the Multiple frame (and the undesigned states) still carry [F] estimates.

**Surface** [S-09]: **`#AAE9D9`**, radius **20** on every corner, content clipped.

**Shell** (both states): **206 × 46**, black, padding **3**, a **3** gap between cards, radius **23**. Identical to the shared shell.

**Header line** (both states): a centred row, **184 × 13**, gap **4**:
- `Just now`: Geist **SemiBold 10**, line height 13, black.
- `1920x1080` / `3 images`: Geist **Medium 10**, line height 13, black.
- Figma tracking is −2 %; WPF has no tracking property, so it's dropped, as for the other modules (generic spec).

**Normal (200 × 40)** [S-04]:
- The card is a vertical stack: padding **top 4, sides 8, bottom 4**, gap **2**, children centred.
- Header line at y = 4.
- Preview below it at y = 19: **184 wide, radius 12**, its own height taller than the card, so only the top **21 DIP** show and the card's 20 radius clips the rest. The image looks like it continues under the edge.
- The image is scaled to 184 wide and **top-aligned**: the top of a window screenshot is the recognisable part (title bar, tabs).
- Overlay on the preview: a vertical gradient from transparent at the top to the **card colour `#AAE9D9` at 50 %** at 22.78 % of the image's height (≈ 28 DIP for the frame's 123.6-high image), then flat. In the visible 21 DIP that's a fade from clear to about 38 % tint, so the preview blends into the card [S-21]. (The Figma export uses `#9FEEFF`, a leftover sample colour.)

**Expanded, one (200 × 196):**
- The card is a vertical stack: padding **top 4, sides 8, bottom 8**, gap **4**, children centred. This is tighter than the generic expanded tokens (top 5, section gap 6), so Screenshots uses its own values.
- **Header + preview group**, 184 × 135, gap **2**:
  - the header line (13)
  - the preview: **184 × 120, radius 12**, scaled to fill and top-aligned, no overlay. It's a `ButtonBase` so a press never drags the pod (R6).
- **File row**, **184 × 20**: black at **20 %**, radius **8**, padding **4 top/bottom, 6 sides**, gap 4.
  - File name: Geist **Medium 8**, line height 10, black, 156 wide (fills the row), end ellipsis that keeps the extension.
  - **`folder_copy`** Material Symbol, **12 × 12**, black, as its own button.
- **Button row**, **184 × 21**, gap **4**, two buttons sharing the width equally (**90 × 21** each), radius **12**, labels Geist SemiBold 10 / 13, centred:
  - **Go to folder**: transparent with a **1** black border, padding 3 × 9.
  - **Copy**: black fill, white label, padding 4 × 10.
  - These are **21 high**, not the shared 24 (`PodVisualSpec.ButtonHeight`), on purpose [S-22]. The module sets its own button height instead of changing the shared constant.
- Height check: 4 + 135 + 4 + 20 + 4 + 21 + 8 = **196**.

**Expanded, several:**
- Mosaic, 184 wide [F]: a large tile on the left (the newest), and two stacked tiles on the right, all with radius 8 [F] and gaps of about 3 [F]. Each tile is a button.
- `+N` badge on the bottom-right tile when the batch has more than three: centred over the tile on a black 50 % scrim [F: badge style not designed yet].
- File list: one description box with up to 3 rows, newest first; the `folder_copy` icon on the first row only, because the folder is the same for all of them.
- Actions: **Go to folder** and **Copy all**.

**Still to design** (recommendations used until the frames exist):

| State | Recommendation |
|---|---|
| Privacy mode [S-11] | Same card and heights. Preview and tiles become a flat tile in a darker tone of the surface with the `visibility_off` glyph centred; file names become `Screenshot 1`, `Screenshot 2`…; the dimensions are hidden. The card still appears, so you know a capture happened. |
| Copied [S-12] | The pressed button's label becomes `Copied` for 1.5 s. The `folder_copy` icon becomes `check` for 1.5 s. |
| File not found [S-13] | If an action finds the file gone, drop it from the batch; if that empties the batch, hide the card. No error state. |
| Drag in progress | The source preview drops to 50 % opacity. |
| Drawer icon | Material Symbol `screenshot_monitor` on the mint surface. |

## 5. Architecture

```
ModuleRegistry ─► ScreenshotsModule : IPodCardModule, IPodModuleAccess, IModuleLifecycle
                    │ Presentation · one DispatcherTimer (only while a card is visible or a file is settling)
                    │ CreateContentView → ScreenshotsCardView · CreateAccessView → ModuleAccessView
                    ├─ FolderWatcher             generalised from DownloadFolderWatcher (§5.1)
                    ├─ ScreenshotTracker         pure: settling, batch, timings (§5.3)
                    ├─ ScreenshotRules           extensions, freshness, name sanitising
                    ├─ ScreenshotThumbnails      off-thread WIC decode to small frozen bitmaps (§5.4)
                    ├─ ScreenshotClipboard       data objects for Copy, Copy all and drag-out (§5.5)
                    ├─ KnownFolders.Screenshots  SHGetKnownFolderPath(FOLDERID_Screenshots)
                    └─ ShellReveal.Files         select several items in one Explorer window
Config/ScreenshotsSettings (in config.json) ─ Settings → Modules → Screenshots page
```

**New files** (rough size):

| File | Purpose | ~Lines |
|---|---|---|
| `Native/FolderWatcher.cs` | Generic watcher, moved from `DownloadFolderWatcher` with a relevance filter | 60 |
| `Modules/Screenshots/ScreenshotRules.cs` | Extensions, freshness window, display-name sanitiser | 50 |
| `Modules/Screenshots/ScreenshotTracker.cs` | Settling retries, batch, visible/linger timings, `NextTick` | 180 |
| `Modules/Screenshots/ScreenshotThumbnails.cs` | Header read + decode, small cache | 100 |
| `Modules/Screenshots/ScreenshotClipboard.cs` | Clipboard and drag data objects with retry | 80 |
| `Modules/Screenshots/ScreenshotsModule.cs` | Module, services, presentation, demo | 300 |
| `Controls/ScreenshotsCardView.cs` | Normal, expanded, several, privacy; tiles and drag source | 300 |
| `Config/ScreenshotsSettings.cs` | Settings model | 10 |
| `Views/SettingsWindow.Screenshots.cs` | Settings page | 100 |
| `Tests/ScreenshotsTests.cs`, `Tests/ScreenshotsUiTests.cs` + `--ui-screenshots` | Tests and previews | 400 |

**Edits:**
- `Modules/Downloads/DownloadFolderWatcher.cs` → replaced by `Native/FolderWatcher.cs`; `DownloadsModule` passes `TempFileRules.TryParse` as the filter. Downloads tests must still pass unchanged.
- `Native/KnownFolders.cs`: add `Screenshots`.
- `Native/ShellReveal.cs`: add `Files(folder, paths)`.
- `ModuleRegistry` (register after Music [S-19]), `SettingsService` (`ScreenshotsEnabled`, `Screenshots`, `UpdateScreenshots`, keep on reset), `AppConfigData.Screenshots`, `MaterialSymbols` (`ScreenshotMonitor`, `FolderCopy`, `VisibilityOff`, `Check` if missing), `SettingsWindow.xaml(.cs)` (Modules card + page), README, `Tests/Program.cs`.

### 5.1 `FolderWatcher` (generalised)
- Same behaviour as today's `DownloadFolderWatcher`: one `FileSystemWatcher`, no subfolders, `NotifyFilter = FileName | Size`, 32 KB buffer, events posted to the UI dispatcher, `Error` → caller rescans.
- New constructor argument `Func<string, bool> isRelevant` replaces the hard-wired `TempFileRules.TryParse` calls. The wake-hint path for `Size` events stays as it is.
- Screenshots passes `ScreenshotRules.IsImage` and doesn't use wake hints.

### 5.2 `KnownFolders.Screenshots`
- `FOLDERID_Screenshots` = `{B7BEDE81-DF94-4682-A7D8-57A52620B86F}`. Fallback: `Pictures\Screenshots` under `SpecialFolder.MyPictures`.
- Resolved on `Start` and on resume, like Downloads.
- If the folder doesn't exist yet (no screenshot taken since install), watch `Pictures` for the `Screenshots` folder to appear, or retry on resume and when Settings opens [A: pick the simpler; the retry is enough].

### 5.3 `ScreenshotTracker` (pure, fully unit-tested)
- **Clock:** monotonic `TimeSpan`, injected.
- **Inputs:** `Appeared(path, now)`, `Renamed(old, new, now)`, `Removed(path, now)`, `Settled(path, width, height, now)`, `SettleFailed(path, now)`, `SetHeld(bool, now)`, `Dismiss(now)`.
- **Outputs:** `Snapshot(now)` (form: Hidden / One / Several; up to 3 items newest first; batch count; dimensions of the newest), `SettlePaths(now)` (files due another readability attempt), `NextTick(now)` (next settle attempt, visible-time end or linger end; **`null` when idle** so the timer stops).
- Timings are constants here [S-10]: settle delay 250 ms, retry 250 ms, give up at 3 s; visible 5 s from the latest arrival; linger 2 s after the hover ends.

### 5.4 `ScreenshotThumbnails`
- Header read (on the settling attempt): `BitmapDecoder.Create(stream, DelayCreation | IgnoreColorProfile, OnDemand)` gives pixel width/height without decoding the image.
- Decode (off the UI thread, `Task.Run`): `BitmapImage` with `DecodePixelWidth` = preview width × the monitor's DPI scale (184 × 2.5 = 460 px at most), `CacheOption = OnLoad` so the file is closed immediately, then `Freeze()`.
- At most 3 thumbnails in memory for the card, plus the newest one kept for the drawer. Released when the batch ends. Nothing is cached on disk.
- Limits: skip files over 64 MB or with a side over 16 384 px (a 4K screenshot is a few MB) [A].

### 5.5 `ScreenshotClipboard`
- **Copy (one):** a `DataObject` with
  - `DataFormats.FileDrop` = the file path (pastes as a file in Explorer, Slack, Discord, email),
  - `"PNG"` = the file's bytes when it's a PNG (keeps transparency in apps that understand it),
  - `DataFormats.Bitmap` = the decoded full-size `BitmapSource` (pastes as a picture in Paint, Word, most chat boxes).
- **Copy all:** `FileDrop` with every path in the batch. A clipboard can only hold one picture, so several images go as files [S-06; A: check paste into WhatsApp, Teams, Discord, Gmail].
- **Copy folder path:** `Clipboard.SetText(folder)`.
- The clipboard can be briefly locked by another app (`CLIPBRD_E_CANT_OPEN`): retry 5 times, 50 ms apart, then give up without a crash.
- Copying doesn't hold the full-size bitmap after the call returns.

### 5.6 Drag-out
- The preview and tiles are `ButtonBase` subclasses, so the pod's own drag ignores them (R6).
- After the pointer moves past the system drag threshold (`SystemParameters.MinimumHorizontalDragDistance`), call `DragDrop.DoDragDrop(source, data, DragDropEffects.Copy)` with the same `DataObject` as Copy for that file.
- **Hover hold:** before `DoDragDrop`, the view raises `DragStarted`; the module calls `tracker.SetHeld(true)` and ignores `SetHovered(false)` until `DoDragDrop` returns. Without this the card collapses 300 ms into the drag (R7) [A: confirm `DoDragDrop` keeps working when its source is removed; holding avoids finding out the hard way].
- A drag that ends without a drop is a no-op; a drag shorter than the threshold is a click (reveal).

### 5.7 `ScreenshotsModule`
- `ScreenshotsServices`: `Clock`, `ResolveFolder`, `FolderExists`, `ReadHeader`, `Decode`, `FileExists`, `CreationTime`, `Reveal`, `RevealMany`, `OpenFolder`, `SetClipboard`, `UseWatcher`, `UseSystemEvents`.
- **Presentation:** Hidden when disabled or idle; Normal; Expanded while held. `NormalSize = Large`. `HoldsPointerCriticalUi = true` while expanded, so the card doesn't slide under the pointer when another card appears (the buttons are what the pointer is heading for).
  - `ContentKey = $"{visibility}|{form}|{batchCount}|{privacy}|{newestId}"`. A new screenshot cross-fades; the `Copied` confirmation updates in place.
- **Lifecycle:** `Start` (if enabled) resolves the folder, starts the watcher and subscribes to `PowerModeChanged` (resume → re-resolve). There's **no startup scan**: only new files matter. `Stop` and disabling dispose everything and drop all thumbnails.
- **Actions** re-validate before acting: the path is a direct child of the watched folder and still exists (§5.10).
- **Demo kinds:** `One`, `OneExpanded`, `Several`, `SeveralExpanded`, `Many` (`+4`), `Privacy`, `Copied`.

### 5.8 Drawer (`IPodModuleAccess`)
v1 uses the existing text-only `ModuleAccessView` [S-14]:
- Subtitle `Screenshots`; title `Latest 2 min ago` or `No screenshots yet`.
- Detail: the newest file name this session (or `Screenshot` in privacy mode), or `Saves from Win+PrtScn and Snipping Tool show up here.`
- Actions: **Open folder**, **Settings**.

A thumbnail in the drawer needs an image slot in `ModuleAccessView`, which no other module has. That's a later, separate change.

### 5.9 Settings
- **Stored:** `AppConfigData.Screenshots` with `Enabled` (default false).
- **Page:** the enable toggle, the watched folder (read-only path + **Open**), and a status line (`Watching C:\Users\…\Pictures\Screenshots`, or `Screenshots folder not found yet. Take a screenshot with Win+PrtScn to create it.`).
- **Reset to defaults** keeps the setting, like the other modules.
- **Demo page:** the demo kinds from §5.7.

### 5.10 Security and privacy
- Screenshots can contain **anything that was on screen**: passwords, messages, bank pages. So:
  - privacy mode (`PodPrivacy.IsOn`, Ctrl+Alt+Shift+B) replaces every image with the placeholder and hides names and dimensions (§4); toggling it refreshes the card immediately
  - thumbnails live only in memory and are dropped when the card hides (the drawer keeps one, also dropped in privacy mode)
  - nothing is logged, uploaded or written by the module
- **File names** come from the OS writer, but any app can drop a file into the folder, so display names go through the Downloads sanitiser (bidi and zero-width characters removed).
- **Decoding** uses WIC, the same codecs Explorer uses for thumbnails, off the UI thread, with the size limits in §5.4.
- **Actions use the tracked path**, re-validated as a direct child of the folder; the module never executes, opens, moves or deletes a file.
- Add a line to the README and the privacy page.

## 6. Resource budget (acceptance targets)

| Situation | What runs | Target |
|---|---|---|
| Module on, no screenshots | One watcher; **no timer** | 0.0 % CPU; < 1 MB extra private memory |
| A screenshot arrives | 1–3 header reads, one decode of ≤ 460 px wide, one morph | < 100 ms of CPU on a background thread; no UI-thread stall over 16 ms |
| Card visible | One timer deadline (visible/linger end); no animation | idle between morphs |
| Several screenshots | ≤ 3 decoded thumbnails (≈ 460 × 300 × 4 B ≈ 0.6 MB each) | < 3 MB while visible; released on hide |

## 7. Layout with other modules

- **Registry order:** after Music, before Scrobbler [S-19].
- **Shell widths:** Screenshots alone 206; beside Antigravity's Mini 40 + 3 + 200 + 6 = 249; beside Music (L) 200 + 3 + 200 + 6 = 409.
- **Window width:** the maximum host width grows by 203 automatically.
- **Approvals:** unchanged; Antigravity stays still and Screenshots appears to its right.

## 8. Edge cases

| Case | Behaviour |
|---|---|
| Several Win+PrtScn presses in a row | One card, `N images`, newest first, `+N` past three |
| File still being written | Settling retries for up to 3 s (§3.2); never shown half-written |
| User deletes or renames the screenshot while the card is up | Dropped from the batch; card hides if the batch is empty |
| Screenshot moved into the folder by hand | Old creation time → ignored |
| Copy of a screenshot pasted into the folder in Explorer | New creation time → shown; acceptable |
| Snipping Tool with auto-save off | Not shown (no file) [S-15] |
| Screenshots folder doesn't exist yet | Status in Settings; picked up on resume / Settings open (§5.2) |
| Folder moved (Location tab) or redirected to OneDrive | Re-resolved on start and resume [A: OneDrive] |
| Watcher buffer overflow | `Error` → re-arm the watcher; a missed screenshot is acceptable (no rescan, since only new files matter) |
| Clipboard locked by another app | Retries, then gives up quietly; no `Copied` confirmation |
| Drag-out to a window that refuses files | Normal no-drop cursor; nothing happens |
| Privacy mode toggled while expanded | Images swap to placeholders in place |
| Huge or corrupt image | Header read fails or limits hit → treated as not a screenshot |
| Module disabled while visible | Card hides, thumbnails dropped |

## 9. Testing

- **Rules:** extensions (case-insensitive), freshness window, sanitiser.
- **Tracker** (fake clock): settle success on the first, second and last attempt; give up at 3 s; batch growth and newest-first order; `+N` count; visible 5 s restarted by an arrival; hold while hovered; linger 2 s; removal from a batch; empty batch hides; **`NextTick` is `null` when idle**.
- **Watcher** (temp directory, real `FileSystemWatcher`): a PNG written in two chunks becomes one screenshot only after it decodes; a rename into the folder counts; a moved-in file with an old creation time doesn't. **Downloads watcher tests pass unchanged** after the generalisation.
- **Clipboard:** the single-copy `DataObject` contains `FileDrop`, `PNG` and `Bitmap`; Copy all contains `FileDrop` with every path; the retry gives up without throwing.
- **Module:** presentation Hidden ↔ Normal ↔ Expanded; `ContentKey` changes on a new screenshot but not on `Copied`; drag holds the hover until it ends; actions reject paths outside the folder; privacy refreshes the card; disable clears everything; drawer text idle and after a capture.
- **UI** (`--ui-screenshots`, previews `obj/screenshots-*.png`): Normal 200 × 40 with 21 DIP of preview visible and clipped by the corner radius; expanded one exactly 200 × 196 with the header at y = 4, preview at y = 19 (184 × 120), file row at y = 143 and buttons at y = 167; expanded heights for one and several at 100/125/150 % DPI; a long file name ellipsises and keeps `.png`; `+4` badge; privacy placeholders; shell widths 206 / 249 / 409.
- **Manual:** Win+PrtScn, Win+Shift+S with auto-save on and off, a burst of 6 captures, paste after Copy into Paint, Word, Slack/Discord, Gmail and Explorer, drag-out into the same, OneDrive-redirected folder, sleep and resume, idle CPU 0.0 % with the module on.

## 10. Milestones (behind the module toggle, default off)

| M | Scope | Exit |
|---|---|---|
| S0 | `FolderWatcher` generalisation (Downloads switched over), `KnownFolders.Screenshots`, `ShellReveal.Files`, `ScreenshotRules` | Downloads suite still green; rules tests |
| S1 | `ScreenshotTracker`, `ScreenshotThumbnails` | Tracker tests; a real screenshot settles and decodes |
| S2 | `ScreenshotsModule` (presentation, timer, lifecycle, actions), settings model, registry entry, a plain card view | A real screenshot shows in the pod and Go to folder works |
| S3 | `ScreenshotsCardView` to the Figma frames: normal peek, expanded, mosaic, `+N`, file rows, `Copied`; `ScreenshotClipboard`; drag-out with hover hold | UI previews match Figma; paste and drag matrix |
| S4 | Privacy placeholders, drawer, Settings page, demo kinds, README and privacy line, manual checks | Full suite + §6 targets |

**Rough effort:** about 1 day for S0–S2 (a working card) and 1.5 days for S3–S4 (the Figma layout, clipboard, drag-out, privacy, tests).

## 11. Risks

| Risk | Mitigation |
|---|---|
| The card collapses mid-drag | Hover hold for the whole `DoDragDrop` call (§5.6) and a test for it |
| Pasting several files doesn't work in some chat apps | Expected for a few; single Copy also carries a bitmap. Note the results of the manual paste matrix in the README |
| Snipping Tool's save location or naming changes | Detection depends only on the known folder and image extensions, not on names |
| OneDrive redirection puts screenshots elsewhere | The known folder follows the redirect in most setups; confirm manually (§9) |
| Screenshots show sensitive content during screen-sharing | Privacy mode placeholders; the card hides after 5 s |
| Mint surface reads as Antigravity's teal "Working" | Open decision S-09; easy to change since it's one constant |

## 12. Future (not v1)

- **Clipboard-only snips:** `AddClipboardFormatListener` on the pod window, showing a card when Snipping Tool puts an image on the clipboard, with a **Save** button. It needs care: it would see every image anyone copies [S-15].
- **Copy text from several screenshots:** recognise each and join the results.
- **Screen recordings:** watch `Videos\Screen Recordings` too, with a video frame as the preview.
- **Drawer thumbnails:** an image slot in `ModuleAccessView`, showing the last 4–6 screenshots.
- **Extra folders:** for ShareX, Greenshot or Steam, chosen in Settings.

## 13. Decision register

### Decided by the owner (21 October 2026)

| ID | Decision | Outcome |
|---|---|---|
| S-01 | Source | Watch the Screenshots known folder; no clipboard watching in v1 |
| S-02 | Width | L = 200 |
| S-03 | Layout | Centred header and no icon slot, intentionally unlike the other modules; the screenshot is the identity |
| S-04 | Normal size | 200 × 40, header line plus a clipped preview strip |
| S-05 | Large batches | Three tiles; `+N` on the last tile |
| S-06 | Copying several | **Copy all** puts every file on the clipboard |
| S-07 | Stacked-folder icon | Copies the Screenshots folder path |
| S-08 | Actions | **Go to folder** (secondary) and **Copy** / **Copy all** (primary) |
| S-21 | Normal preview fade | Fade to the card colour `#AAE9D9` at 50 %, not the exported `#9FEEFF` |
| S-22 | Button height | 21 as designed; the shared 24 is unchanged for other modules |

### Open (recommendations used until answered)

| ID | Decision | Recommendation |
|---|---|---|
| S-09 | Card colour | `#AAE9D9` as designed; consider a hue further from Antigravity's teal |
| S-10 | Timings | Visible 5 s from the latest arrival; held while hovered; linger 2 s after hover |
| S-11 | Privacy mode | Flat placeholder with `visibility_off`; names `Screenshot 1…`; dimensions hidden; card still appears |
| S-12 | Copy confirmation | Button label `Copied` / icon `check` for 1.5 s |
| S-13 | File not found | Drop it silently; hide the card if the batch is empty |
| S-14 | Drawer | Text-only `ModuleAccessView` in v1; thumbnails later |
| S-15 | Clipboard-only snips | Out of v1 |
| S-16 | File types | `.png`, `.jpg`, `.jpeg` |
| S-17 | Go to folder with several | One Explorer window with all batch files selected |
| S-18 | Clicks | Card background → reveal newest and hide; tile → reveal that file |
| S-19 | Registry order | After Music, before Scrobbler |
| S-20 | Toasts | None |

### Needed from design before S3
- The CSS export of **Multiple – Expanded L** (Normal L and Expanded L are done).
- Frames for privacy mode, `Copied`, the `+N` badge and the drawer icon (or approval of the §4 recommendations).
- The Normal card for **several**: one preview strip or a mini mosaic.
