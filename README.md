# Antigravity Pet (Desktop Companion)

A lightweight, native Windows desktop companion app for **Google Antigravity**, featuring a top-center docked pill widget with smooth state morphing and an animated multi-color mesh gradient.

The companion docks to the top edge of your screen, mirroring Antigravity's real-time state with typography set in **Azeret Mono**, and lets you approve or deny tool executions directly from the overlay without switching back to the IDE.

---

## ✨ Features

- **Top-Center Docked Pill**: Borderless, per-pixel alpha transparency, always-on-top, horizontal-only drag locked to the top screen edge with magnetic center snapping.
- **Multi-Color Mesh Gradient**: An animated 5-blob mesh gradient surface in the Working state using Antigravity semantic tokens (Blue, Pink, Red, Green, Orange) with smooth easing and pause behavior in non-working states (Approval, Done, Error, Quota) and flat `#EDEDED` for Ready.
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
- **Always-on display (optional)**: When no module has anything to show, the pod becomes a slim 32-high row of *minis* instead of disappearing; any card that appears takes its place. Turn it on in **Settings → AOD**, choose when it shows (always, when you click the tray icon, or when the pointer touches the top centre of the screen) and which minis appear. The first mini is Date & time. See [docs/aod-plan.md](docs/aod-plan.md).
- **Calendar module (optional, Google Calendar)**: A read-only card beside Antigravity showing what's next (`in 5 min`, `Starting now`, `Ends in 25 min`). Hover for details; meetings (Meet, Zoom, Teams, Webex) open automatically shortly before they start so **Join Now** is one click away. Reminder notifications with Join, privacy mode (`Ctrl+Alt+Shift+B`) for screen sharing, and birthdays once in the morning. Also provides the **Today's events** mini for the Always-on display (`calendar.today`), offering a full day overview with one-click meeting joining.
  - Turn it on in **Settings → Modules → Calendar ⚙**. It connects through **your own** Google Cloud project; the page walks you through creating it. Sign-ins are stored in Windows Credential Manager and upcoming events in an encrypted cache; nothing goes anywhere except Google. See [privacy policy](https://by-shauryaaa.github.io/pod/privacy.html) and [docs/calendar-module-plan.md](docs/calendar-module-plan.md).
  - `agPod.exe purge-calendar-data` revokes Google access and deletes calendar credentials and cache (the installer runs it on uninstall).
- **Pomodoro module (optional)**: A small focus timer. Start it from **All modules** or the **Start focus** AOD mini (`pomodoro.focus`); while a session runs, its card stays in the pod with a draining fill (orange for focus, malachite green for breaks) and one line per cycle. Hover for Focus / Break / Repeat steppers (locked while a session runs). Turn it on, and choose whether the next focus starts automatically or there's a break after the last focus, in **Settings → Modules → Pomodoro ⚙**. See [docs/pomodoro-module-plan.md](docs/pomodoro-module-plan.md).
- **Wi-Fi sign-in module (optional)**: A Medium canary-yellow card that appears when your network (Wi-Fi or Ethernet) requires a browser sign-in (captive portal) to access the internet. A single click opens the network's portal in your default browser; hover for a Disconnect button (on Wi-Fi) or Hide (on Ethernet). Once signed in, the card turns malachite green ("Connected") for 3 seconds and hides. Also provides the **Wi-Fi** mini for the Always-on display (`captiveportal.wifi`), displaying the network name when online or "Not connected". Turn it on in **Settings → Modules → Wi-Fi sign-in ⚙**. See [docs/captive-portal-module-plan.md](docs/captive-portal-module-plan.md).

---

## 🚀 Getting Started

### Current Windows installer

`installer.iss` is the canonical Inno Setup definition. Use `dist/agPod-Setup-arm64.exe` on ARM64 Windows (Snapdragon X, etc.) or `dist/agPod-Setup-x64.exe` on x64 Windows; its default install directory is `%LOCALAPPDATA%\agPod`. The standalone `installer.ps1` remains a legacy helper for `%LOCALAPPDATA%\AgyPet` and is not the release installer.

To rebuild the installers from the current source, publish per architecture, then compile with Inno Setup:

```powershell
# ARM64 (Snapdragon X / Windows on ARM)
dotnet publish AgyPet.csproj -c Release -r win-arm64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist\arm64
dotnet publish HookCli\HookCli.csproj -c Release -r win-arm64 -o dist\arm64
ISCC /DMyAppPublishDir=dist\arm64 /DMyAppOutputBaseFilename=agPod-Setup-arm64 /DMyAppArchAllowed=arm64 /DMyAppArchInstall64=arm64 installer.iss

# x64 (Intel / AMD)
dotnet publish AgyPet.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist\x64
dotnet publish HookCli\HookCli.csproj -c Release -r win-x64 -o dist\x64
ISCC /DMyAppPublishDir=dist\x64 /DMyAppOutputBaseFilename=agPod-Setup-x64 /DMyAppArchAllowed=x64os /DMyAppArchInstall64=x64os installer.iss
```

`agPod-hook.exe` is self-contained and trimmed (about 20 MB), so hooks work on PCs without .NET installed; its settings live in `HookCli.csproj`. The x64 installer uses `x64os` so it refuses to run on ARM64, where it would install the slow emulated build. If `dotnet publish` fails with `MSB4216` or can't find the SDK, check that `DOTNET_ROOT` and `MSBuildSDKsPath` aren't pointing at a different SDK.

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

- **Downloads (optional)**: Enable in **Settings → Modules → Downloads**. Watches the Windows Downloads folder for `.crdownload`, `.part` (including Firefox/Zen) and `.opdownload` files. The Medium card (150 DIP) shows the downloading file name, size so far and speed in white. When finished, the card flashes Chartreuse (`#CCFF00`) with the duration it took; drag the finished card directly into apps or Explorer, or click to reveal it. Hover for Open folder and details. The module also offers the expandable **Recent downloads** mini (`downloads.recent`) for the AOD. The module never executes a downloaded file. Completion toasts are off by default. Saves to other folders and browsers that preallocate files are outside this detector's reliable coverage.
- **Downloads privacy**: File names, sizes and completion paths stay in memory on this device; the module makes no network requests or logs download content. Calendar's Privacy mode also hides download names in cards, drawer details and newly generated notifications. Only module preferences are saved to configuration. See [Downloads implementation notes](docs/downloads-module-plan.md).
- **Screenshots (optional)**: Enable in **Settings → Modules → Screenshots**. When Win+PrtScn or Snipping Tool saves to the Windows Screenshots folder, the pod shows a Turquoise (`#42E9D5`) card for five seconds. Click opens the image in your default viewer. Hover for a larger preview, drag directly into a chat, email or Explorer, **Go to folder**, or the text icon to copy text using Windows OCR on this device. Several captures in a row share one card. Also offers the **Capture** mini (`screenshots.capture`) to trigger screen snips and the expandable **Recent screenshots** mini (`screenshots.recent`) for the AOD. Snips that are only copied, not saved, aren't shown.
- **Screenshots privacy**: Thumbnails exist only in memory while the card is up; nothing is uploaded, logged or written, and the module never opens, moves or deletes a file. Privacy mode replaces images and file names with placeholders. See [Screenshots implementation notes](docs/screenshots-module-plan.md).
- **Music (optional)**: Enable in **Settings → Modules → Music ⚙**. Shows whatever is playing in an app that appears in the Windows media controls (Spotify, browsers, Apple Music, Media Player…). The Large card shows the album art inside a progress arc, the title, artist and album, and takes its colour from the art. Hover for the redesigned expanded view with play/pause, volume bar, dual-button previous and next pill, a seek bar, and device details. **Scroll the mouse wheel over the volume bar to adjust the master volume of the output device (scroll up to unmute)**. Click an empty part of the card, or the art, to bring the app forward. Paused media hides after 30 seconds (adjustable). When the song changes, the new song's art appears in its own circle and slides in. With several apps playing, a badge shows the count and a ‹ app › pill switches between them. Offers the **Music** AOD mini (`music.resume`) to resume the last paused track with its art colour or open your remembered music app when idle. Apps can be hidden individually in Settings.
- **Music privacy**: Song details, album art, the output device and its volume are read from Windows on this device; the module makes no network requests and writes nothing except its preferences (including the names of apps you chose to hide and the remembered app id). Album art is kept in memory for the last few songs only. Calendar's Privacy mode does not hide music. See [Music implementation notes](docs/music-module-plan.md).
- **Date & time (built-in)**: Built-in AOD mini showing today's date and time ("Mon, Oct 26  12:53pm"). Configurable in **Settings → AOD ⚙**: options include date formatting (7 choices including short date and ISO), time format (12-hour, 24-hour, or system), ordering, and toggles for date and time with a live 100% preview on a black shell.
- **Battery (built-in)**: Built-in AOD mini showing battery percentage and duration remaining ("64%  3 h 12 min left") or time to full ("64%  1 h 20 min to full") with vertical battery glyphs. Surface is White normally, Malachite while charging, and Canary at ≤ 20% on battery. Automatically hidden on desktop PCs without a battery. Click opens Windows Battery Saver settings (`ms-settings:batterysaver`). Configurable options in **Settings → AOD ⚙** include toggling time remaining and hiding when plugged in and full.
- **Scrobbler (optional, Last.fm)**: Enable in **Settings → Modules → Scrobbler ⚙**. Scrobbles whatever plays in the Windows media controls to your Last.fm account, with or without the Music card. A song counts after half its length or 4 minutes, whichever comes first, and only if it's longer than 30 seconds. A Medium card reading "Scrobbled" and the song title appears for 2 seconds after each one, then hides; there is no other card. It connects through **your own** Last.fm API account: the page links to the form, then you paste the API key and shared secret and approve agPod once on last.fm (no password). Apps can be excluded individually. Browser videos are scrobbled only when the site reports an album or the title reads "Artist - Song". Plays that can't be sent are retried twice and then dropped (no offline queue yet).
- **Scrobbler privacy**: When connected, the title, artist, album, duration and start time of songs that pass the threshold are sent to Last.fm over HTTPS under your account; nothing is sent for excluded apps or before you connect. The API key, shared secret and session key are kept in Windows Credential Manager, never in configuration or logs. `agPod.exe purge-scrobbler-data` deletes them (the installer runs it on uninstall); revoke access on last.fm under Settings → Applications. See [Scrobbler implementation notes](docs/scrobbler-module-plan.md).
- **Wi-Fi sign-in (optional)**: Enable in **Settings → Modules → Wi-Fi sign-in ⚙**. When Windows reports "Action needed, no internet", the pod shows a Canary card with the network name and **Sign in to Wi-Fi** (or network). A single click opens the portal in your browser. Hover for a full-width **Disconnect** button on Wi-Fi, or **Hide** on Ethernet. A setting can also open the portal automatically upon detection. The **Wi-Fi** AOD mini displays current connection status.
- **Wi-Fi sign-in privacy**: The module sends a standard Microsoft NCSI HTTP probe to detect the portal redirect URL, with no cookies or personal data. Portal passwords are never stored or auto-filled; your browser handles authentication. In Privacy mode (`Ctrl+Alt+Shift+B`), network names and portal hosts are hidden. Nothing is written to disk or uploaded. See [Captive Portal implementation plan](docs/captive-portal-module-plan.md).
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
