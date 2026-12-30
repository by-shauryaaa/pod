<div align="center">

<img src="Assets/Logo/icon%20-%20complete.svg" alt="pod logo" width="120" />

# pod

A pod for the top of your Windows screen that shows what's happening on your PC the moment it matters, then gets out of the way.

![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows&logoColor=white)
![Architectures](https://img.shields.io/badge/arch-x64%20%7C%20ARM64-555555)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![WPF](https://img.shields.io/badge/UI-WPF-68217A)
![Release](https://img.shields.io/badge/release-v1.0.0%20beta-orange)

**[Download the latest installer](https://github.com/by-shauryaaa/pod/releases)** (x64 and ARM64 · Runs on your PC · No account needed)
[Website](https://by-shauryaaa.github.io/pod/) · [Privacy policy](https://by-shauryaaa.github.io/pod/privacy.html)

</div>

---

pod is a small, animated pill docked to the top edge of your display. It shows the song that's playing, a download finishing, a screenshot you just took, a focus timer, a Wi-Fi sign-in page, or an AI agent waiting for your OK. When nothing is happening it gets out of the way, or stays as a slim always-on display.

Everything beyond the pod itself is a *mod* you can switch on or off, and it runs natively on both x64 and ARM64 Windows.

---

## ✨ Features

### The pod
- **First-run setup.** On your first launch, pod says hello and opens a short setup window to pick your mods, always-on display style, and startup option.
- **Cards that come and go.** Each mod shows a card in the pod when it has something to say, then steps aside. Hover a card for controls; several cards share the pod.
- **Always-on display (AOD).** When nothing is happening, the pod can stay as a slim row of *minis* (date & time, battery, music, Wi-Fi, recent downloads and more) instead of disappearing. Choose when it shows and which minis appear in **Settings → Always-on display**.
- **All modules.** Hover a bottom corner of the pod and click to open the app drawer, then click any mod's circle to stretch open its home card. Also in the pod and tray menus.
- **Position.** Top left, centre or right, or drag it along the top edge (**Settings → Pod & tray**). Choose which display it lives on; it returns there when displays change.
- **Pause and hiding.** *Pause the pod* from the menus, or hide it automatically during full-screen apps.
- **Privacy mode** (`Ctrl+Alt+Shift+B`, changeable in **Settings → Privacy & data**) hides names, titles and images while you share your screen.

### Mods (each optional, in Settings → Mods)
- **Music.** Shows what's playing in any app in the Windows media controls (Spotify, browsers, Apple Music…), with album art in a progress ring and colours taken from the art. Hover for playback controls, a player bar and volume (scroll or drag), click to switch the whole PC to another speaker or headphones, and on Windows 11 scroll past 100% for a volume boost. Switch between apps when several are playing. Nothing leaves your PC.
- **Scrobbling (Last.fm), in Music.** Scrobbles what plays in the media controls to your Last.fm account through your own API key. Credentials are kept in Windows Credential Manager.
- **Files.** Downloads and screenshots in one card, each with its own switch. A browser download shows its name, size, speed and its type in big letters that get heavier the faster it comes in; when it's done, drag the file into any app, copy it, or show it in its folder. pod never opens downloaded files. When Win+PrtScn or Snipping Tool saves a screenshot, the pod shows it for five seconds: drag it into a chat, open it, or copy its text with on-device OCR. When both have something to show, one waits as a circle beside the card.
- **Pomodoro.** A focus timer with focus and break lengths and repeats; its card stays in the pod while a session runs.
- **Dictation.** Hold Caps Lock, talk, and your words are typed where your cursor is; double-tap to go hands-free. It runs on your PC: the only thing it uses the internet for is downloading its speech model (528 MB), when you ask it to. English only. Turn it on in **Settings → Dictation**. It needs a processor with AVX2 or, on ARM64, dot product instructions.
- **System.** Short pop-ups for what your PC just did: Caps Lock and Num Lock, plugged in or unplugged, battery low or full, battery saver, no internet, airplane mode, which app started using your mic or camera, and updates waiting for a restart. When a network needs a browser sign-in (captive portal), one click opens its page. Each pop-up has its own switch. For the two lock keys, Windows tells pod about every key press; pod ignores all the others and keeps nothing.
- **Antigravity.** For Google Antigravity users: see what your agent is doing and answer its requests from the pod. [More below](#antigravity).
- **Calendar (Google) and Weather** are marked *Soon* and aren't part of v1. Calendar can be tried with Developer mode.

### Extras
- **Edge light.** A soft ring of light around the screen to light your face on video calls, either always or only while a camera is in use. Clicks pass through it. **Settings → Edge light**.
- **Festive.** From 1 December to 6 January, snow falls over the desktop, settles on the pod and taskbar, and frosts the pod with icicles. *Ultra Festive* adds Christmas lights, a snowman, Santa, and lights that dance to Christmas songs, plus minimal *Dune* (spice storm) and *Avengers: Doomsday* (top aurora and pod runes) modes triggered by matching music, on 17 December, and in rare cameos. Snow is drawn on the GPU and pauses on battery unless you allow it. **Settings → Festive**.

### Antigravity
Turn it on or off in **Settings → Antigravity** (on first launch, pod checks whether Antigravity is installed and enables this mod only if found).
- **Live status.** While an agent works, the pod shows the project and what it is doing, over an animated mesh gradient. Click it to expand the detail. When the task ends it shows **Task finished** (with the number of files edited) or **Task failed**, and a notice when you reach your model quota.
- **Approvals from the pod.** When an agent asks permission (for example, to run a command), the pod shows the request with **Allow** and **Deny**, even while the pod is paused or hidden. pod reads these requests from Antigravity's own local server on `127.0.0.1` and only ever answers *once*; it never grants lasting permission. On an Antigravity version where answering hasn't been verified, the pod shows *Waiting for approval in Antigravity* instead, and clicking it brings Antigravity forward. Details: [Native/README.md](Native/README.md).
- **Hooks.** pod adds lifecycle hooks to `~/.gemini/config/hooks.json` so it works in every workspace. They run the small `agPod-hook.exe` (about 60 ms per call), only record progress, and never decide anything for the agent.

### Menus
Right-click the pod or the tray icon for **Settings**, **All modules**, **Show always-on display**, **Edge light**, **Privacy mode**, **Pause the pod**, **Reset position**, each module's settings, and **Quit pod**.

---

## 🚀 Install

Download the installer for your PC and run it:
- **ARM64** (Windows on ARM): `pod-Setup-arm64.exe`
- **x64** (Intel / AMD): `pod-Setup-x64.exe`. This one refuses to install on ARM64, where it would run slowly under emulation.

It installs to `%LOCALAPPDATA%\agPod` (the folders keep their old name, so updates keep your settings) and can optionally start pod with Windows. It connects to Antigravity only if Antigravity is installed. Uninstalling removes the hooks and everything pod stored.

### Command line
```powershell
& "$env:LOCALAPPDATA\agPod\AgyPet.exe"                       # start pod
& "$env:LOCALAPPDATA\agPod\AgyPet.exe" --demo                # cycle through the Antigravity card's states
& "$env:LOCALAPPDATA\agPod\AgyPet.exe" install               # add the Antigravity hooks
& "$env:LOCALAPPDATA\agPod\AgyPet.exe" uninstall             # remove them
& "$env:LOCALAPPDATA\agPod\AgyPet.exe" purge-calendar-data   # remove Google sign-ins and cached events
& "$env:LOCALAPPDATA\agPod\AgyPet.exe" purge-scrobbler-data  # remove the stored Last.fm key, secret and session
& "$env:LOCALAPPDATA\agPod\AgyPet.exe" purge-all-data        # remove all stored credentials, settings, caches and logs
```

### Where things are stored
- Settings and logs: `%APPDATA%\agPod`, with caches in `%LOCALAPPDATA%\agPod`. Hook records: `%APPDATA%\AgyPet\hooks.jsonl`.
- Secrets (Calendar, Last.fm) live in Windows Credential Manager, never in settings or logs.
- **Settings → Privacy & data** lists everything stored on this PC and can erase it.

---

## 🛠️ Build

Requires the .NET 10 SDK and, for installers, [Inno Setup 6](https://jrsoftware.org/isinfo.php).

```powershell
dotnet build AgyPet.csproj -c Release
dotnet run --project Tests/ApprovalTests.csproj -c Release           # tests
dotnet run --project Tests/ApprovalTests.csproj -c Release -- --ui-snow   # an on-screen test (others: --ui-festive, …)
```

To build the installers, fetch the dictation engine once, then build each architecture. They land in `dist`:

```powershell
./scripts/Get-DictationEngine.ps1
./scripts/Build-Installer.ps1 arm64   # Windows on ARM
./scripts/Build-Installer.ps1 x64     # Intel / AMD
```

- `agPod-hook.exe` is self-contained and trimmed (about 20 MB), so hooks work on PCs without .NET installed; its settings live in `HookCli.csproj`.
- If `dotnet publish` fails with `MSB4216` or can't find the SDK, check that `DOTNET_ROOT` and `MSBuildSDKsPath` aren't pointing at a different SDK.
- The engine is [transcribe.cpp](https://github.com/handy-computer/transcribe.cpp), built by the *Dictation engine* workflow; fetching it needs the GitHub CLI, signed in. Without it pod still builds and runs, but Dictation can't work and publishing stops with an error.
- The *Installer* workflow builds both installers and tries them on clean PCs: install, dictate, uninstall.
- Keep `installer.iss`'s `AppId` unchanged so new installers upgrade the existing app.

### Project layout
| Folder | What's in it |
|---|---|
| `MainWindow*.cs`, `App.xaml*` | The pod window, split by feature (AOD, snow, festive, edge light, launcher, hiding, displays) |
| `Modules/` | Mods (Music, Files (Downloads and Screenshots), Pomodoro, System, Scrobbler, Calendar, Dictation) and the minis |
| `Views/`, `Controls/` | Settings window (`Views/PodSettings`), overlays and custom controls |
| `Native/` | Antigravity server discovery and approvals, battery, Win32 calls |
| `Hook/`, `HookCli/`, `Install/`, `Ipc/` | Hook handler, the `agPod-hook.exe` program, hook installation, named-pipe messaging |
| `State/`, `Config/` | Pod state and settings |
| `Tests/` | Test runner (`ApprovalTests.csproj`) with unit and on-screen tests |

---

## 📄 License

pod is licensed under the [MIT License](LICENSE). Bundled fonts and icons keep their own licenses; see [THIRD-PARTY-LICENSES](THIRD-PARTY-LICENSES).
