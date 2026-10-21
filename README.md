# Antigravity Pet (Desktop Companion)

A lightweight, native Windows desktop companion app for **Google Antigravity**, featuring a top-center docked pill widget with smooth state morphing and internal radial glows.

The companion docks to the top edge of your screen, mirroring Antigravity's real-time state with typography set in **Azeret Mono**, and lets you approve or deny tool executions directly from the overlay without switching back to the IDE.

---

## ✨ Features

- **Top-Center Docked Pill**: Borderless, per-pixel alpha transparency, always-on-top, horizontal-only drag locked to the top screen edge with magnetic center snapping.
- **Internal Radial Glow**: Hardware-accelerated `RadialGradientBrush` smoothly radiating from accent colors into solid `#000000`.
- **Azeret Mono Typography**: Bundled static Google Font (Regular, Medium, Bold, SemiBold) with fallback to `Consolas`.
- **6 Dynamic Morphed States**:
  - 💤 **Ready**: Pure black compact pill (`100×40`), centered "Ready".
  - ⚡ **Working (Collapsed)**: Teal glow (`250×53`), Antigravity `toolSummary` / derived title, folder icon + bold project + truncated detail. Click toggles expanded.
  - 🔍 **Working (Expanded)**: Rounded rectangle (`312×80`), full multi-line detail + project line.
  - ⚠️ **Approval**: Bottom-anchored amber/olive glow (`312×112`), derived title ("Run command?"), literal command detail, project line, `Deny` and `Allow` pill buttons, and `1/N` queue badge.
  - ✅ **Task Finished**: Emerald-green glow (`250×53`), `"Task finished"`, folder icon + project + `Edited N files`.
  - ❌ **Task Failed**: Crimson glow (`250×53`), `"Task failed"`, folder icon + project + failed step detail.
- **60 FPS Morph Engine**: Eased interpolation (`CubicEaseOut`) animating width, height, corner radius, glow color, and cross-fading content layers without flicker.
- **Direct 1-Click Approval**:
  - **`Allow`**: Grants approval immediately to the Antigravity agent.
  - **`Deny`**: Rejects the tool call.
  - **Safe Offline Fallback**: If the pet app is closed, requests automatically fall back to the native Antigravity IDE prompt (`ask`).
- **Global Integration**: Configured globally in `~/.gemini/config/hooks.json` so it works automatically across all your projects and workspaces.
- **Calendar module (optional, Google Calendar)**: A read-only card beside Antigravity showing what's next (`in 5 min`, `Starting now`, `Ends in 25 min`). Hover for details; meetings (Meet, Zoom, Teams, Webex) open automatically shortly before they start so **Join Now** is one click away. Reminder notifications with Join, privacy mode (`Ctrl+Alt+Shift+B`) for screen sharing, and birthdays once in the morning.
  - Turn it on in **Settings → Modules → Calendar ⚙**. It connects through **your own** Google Cloud project; the page walks you through creating it. Sign-ins are stored in Windows Credential Manager and upcoming events in an encrypted cache; nothing goes anywhere except Google. See [privacy policy](https://by-shauryaaa.github.io/pod/privacy.html) and [docs/calendar-module-plan.md](docs/calendar-module-plan.md).
  - `agPod.exe purge-calendar-data` revokes Google access and deletes calendar credentials and cache (the installer runs it on uninstall).
- **Pomodoro module (optional)**: A small focus timer. Start it from **All modules**; while a session runs, its card stays in the pod with a draining fill (red for focus, green for breaks) and one line per cycle. Hover for Focus / Break / Repeat steppers (locked while a session runs). Turn it on, and choose whether the next focus starts automatically or there's a break after the last focus, in **Settings → Modules → Pomodoro ⚙**. See [docs/pomodoro-module-plan.md](docs/pomodoro-module-plan.md).

---

## 🚀 Getting Started

### Current Windows installer

`installer.iss` is the canonical Inno Setup definition. Use `dist/agPod-Setup.exe`; its default install directory is `%LOCALAPPDATA%\agPod`. The standalone `installer.ps1` remains a legacy helper for `%LOCALAPPDATA%\AgyPet` and is not the release installer.

To rebuild the installer from the current source, publish first, then compile with Inno Setup:

```powershell
dotnet publish AgyPet.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
ISCC installer.iss
```

If `ISCC` is not on your PATH, invoke `ISCC.exe` from your Inno Setup installation directory. Keep the script's existing `AppId` stable so future installers upgrade the same application.

### 1. Launching the Pet Companion
Run the executable directly:
```powershell
& "$env:LOCALAPPDATA\agPod\AgyPet.exe"
```
Or start in continuous demo cycling mode:
```powershell
& "$env:LOCALAPPDATA\agPod\AgyPet.exe" --demo
```

### 2. Installing Global Hooks
You can install the global Antigravity hooks in one command:
```powershell
& "$env:LOCALAPPDATA\agPod\AgyPet.exe" install
```
*(You can also right-click on the pill anytime to toggle Install/Uninstall!)*

### 3. Uninstalling Global Hooks
```powershell
& "$env:LOCALAPPDATA\agPod\AgyPet.exe" uninstall
```

---

## 🖱️ Controls & Gestures

- **Downloads (optional)**: Enable in **Settings → Modules → Downloads**. Watches the Windows Downloads folder for `.crdownload`, `.part` (including Firefox/Zen) and `.opdownload` files. The Small card shows size so far and estimated speed; its stepping ring shows activity, not a percentage. Hover for file names and Open folder. A completed download flashes green for four seconds; click to select it in Explorer. The module never executes a downloaded file. Completion toasts are off by default. Saves to other folders and browsers that preallocate files are outside this detector's reliable coverage.
- **Downloads privacy**: File names, sizes and completion paths stay in memory on this device; the module makes no network requests or logs download content. Calendar's Privacy mode also hides download names in cards, drawer details and newly generated notifications. Only module preferences are saved to configuration. See [Downloads implementation notes](docs/downloads-module-plan.md).
- **Screenshots (optional)**: Enable in **Settings → Modules → Screenshots**. When Win+PrtScn or Snipping Tool saves to the Windows Screenshots folder, the pod shows it for about five seconds. Hover for a larger preview, **Copy** (as a picture and a file), **Go to folder**, the folder icon to copy the folder path, or the text icon to copy the text in the screenshot (Windows' own text recognition, on this device); drag the preview into a chat, email or Explorer. Several captures in a row share one card (**Copy all**). Snips that are only copied, not saved, aren't shown.
- **Screenshots privacy**: Thumbnails exist only in memory while the card is up; nothing is uploaded, logged or written, and the module never opens, moves or deletes a file. Privacy mode replaces images and file names with placeholders. See [Screenshots implementation notes](docs/screenshots-module-plan.md).
- **Music (optional)**: Enable in **Settings → Modules → Music ⚙**. Shows whatever is playing in an app that appears in the Windows media controls (Spotify, browsers, Apple Music, Media Player…). The Large card shows the album art inside a progress arc, the title, artist and album, and takes its colour from the art. Hover for play/pause, previous and next, a seek bar and the app's mixer volume (shown, never changed). Click an empty part of the card, or the art, to bring the app forward. Paused media hides after 30 seconds (adjustable). When the song changes, the new song's art appears in its own circle and then slides in; Windows doesn't expose the queue, so this happens as the next song starts, not before. With several apps playing, a badge shows the count and the expanded card can switch between them. Apps can be hidden individually in Settings.
- **Music privacy**: Song details, album art and the app's volume are read from Windows on this device; the module makes no network requests and writes nothing except its preferences (including the names of apps you chose to hide). Album art is kept in memory for the last few songs only. Calendar's Privacy mode does not hide music. See [Music implementation notes](docs/music-module-plan.md).
- **All modules**: Hover either bottom corner of the pod to reveal it (radius 23 → 6), then click to transform the pod into a strip of all enabled modules. Click a mini to open its normal access view in the same shell; hover that view for controls. Click the corner to return to minis, then again to close. Leaving the pod closes browsing after a short delay and restores the latest notifications. Activity and enablement rules remain unchanged. Pending approvals take priority over browsing. “All modules” is also available from the pod and tray menus, including when notification cards are hidden.
- **Reposition**: Left-click and drag the pill horizontally along the top edge of your monitor. The pill smoothly snaps to monitor center when near the middle, and stays clamped to screen edges.
- **Toggle Expand**: Click on the collapsed Working pill to toggle between single-line and expanded multi-line views.
- **Reset Position**: Double-click the pill or select "Reset to Top-Center" from the right-click menu.
- **Interactive Menu**: Right-click the pill to preview any state or start the demo cycle:
  - **State: Ready**
  - **State: Working (Collapsed)**
  - **State: Working (Expanded)**
  - **State: Approval (Single)**
  - **State: Approval (Queue of 2)**
  - **State: Task Finished**
  - **State: Task Failed**
  - **Cycle Demo (All States)**
  - **Toggle Global Hooks**
  - **Reset to Top-Center**
  - **Exit**
