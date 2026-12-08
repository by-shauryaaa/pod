# Performance plan

Status: **draft for review, nothing implemented.** Line numbers refer to the working tree on 8 December 2026 (`ba30bc0` plus uncommitted changes).

**Goal:** agPod should be unnoticeable in CPU and battery use, without removing features.

Each claim is tagged **[M]** measured on this PC, **[C]** read in the code, or **[A]** assumption that still has to be tested.

## 1. Baseline

PC: Snapdragon X Plus, 8 cores, ARM64, 1920×1200 at 60 Hz, Windows build 26300. Installed app: x64, emulated. "% of a core" means 100% is one core; divide by 8 for Task Manager's figure.

| What | Result | |
|---|---|---|
| Main process, snow falling | 75–90% of a core typically (range 48–94) | [M] |
| Main process, average since launch | about 66% of a core over 30 minutes | [M] |
| Snow alone, x64 / ARM64 | 127% / 63% of a core, at 16 / 13 fps | [M] |
| Same window, not redrawing, x64 / ARM64 | 18.5% / 3.4% of a core | [M] |
| Snow physics alone, x64 / ARM64 | 0.52 / 0.10 ms per frame | [M] |
| App start and exit, installed x64 | 1.8–2.0 s, 1.6–1.75 s of CPU (first run 3.1 s) | [M] |
| App start and exit, ARM64 copy | about 0.9 s, 0.75 s of CPU (first run 2.2 s) | [M] |
| Hook launches | 222 in an hour, so about 10% of a core on average | [M] launches × start cost |
| PowerShell lookups | 3 in 85 s; 1.9, 2.1 and 8.6 s of CPU | [M] |
| Failed PowerShell lookups or polls | 82 logged on 8 December (UTC) | [M] |
| Gradient while Working | about 24.5% of a core, in a different environment | [M] `antigravity-mesh-gradient-plan.md` §6 |

**How far to trust this.** The PC was at 99% load near the end of the tests, and the real agPod was snowing during the snow benchmark. Trust the x64/ARM64 comparisons more than the absolute values. The gradient and snow share a process and have not been separated. The app start test used `AgyPet.exe help`, which takes the hook's startup path but sends no message. Some of the 82 failures happened during the benchmark.

`snow-plan.md` says snow costs about 3% of an 8-core CPU (24% of a core). That is far too low here and should be corrected in step 4.

## 2. Causes

1. **Snow.** `OnSnowFrame` (`MainWindow.Snow.cs:155`) runs on `CompositionTarget.Rendering` and redraws a layered window covering the work area. The physics is negligible; drawing and presenting is the cost. [M] That the cost is mostly the GPU→CPU copy is likely but not isolated. [A]
2. **Emulation.** `README.md:45` publishes `win-x64` only. [C]
3. **PowerShell.** `NativeApi.DiscoverAsync` (`NativeApi.cs:71`) starts `powershell.exe` about every 20 s. There is one spawn site on a timer, with three bugs around it: [C]
   - **Fast retry.** Any failure, including the 12 s timeout, resets `discoverAt` (`NativeApprovalMonitor.cs:109`), so it launches again 3 s later. A slow PC gets more PowerShell. It also clears pending approvals from the pod.
   - **Ignores the off switch.** Discovery (`:84`) runs before `PollAsync` checks `EnableAntigravity` (`:122`).
   - **Blocks approvals.** Discovery holds `_gate` (`:81`), and `RespondAsync` needs it (`:543`). Clicking Approve can wait up to 12 s behind a lookup.
4. **Hooks.** Each one starts the whole 167 MB WPF app (`App.xaml.cs:23`, `:39`) to send one line to the `agy-pet` pipe. [C]
5. **Gradient.** 30 fps (`MeshGradientSurface.cs:12`) inside the layered pod window. That window is sized for every module at full width, twice over (`MainWindow.xaml.cs:424`): 1946×330 px here. [C] Whether each frame copies all of it or only the changed part is unknown. [A]

## 3. Order

| Step | Work | Size | Risk |
|---|---|---|---|
| 0 | Repeatable measurements | Small | Low |
| 1 | ARM64 build | Small | Medium (installer) |
| 2 | Replace PowerShell | Medium | Medium |
| 3 | Separate hook program | Medium | Medium |
| 4 | Snow and gradient limits | Small | Low |
| 5 | DirectComposition snow | Large | High; prototype first |

Each step is its own commit, measured before and after. Stop after step 4 if the targets in §5 are met.

## 4. Steps

### Step 0: Measure

Add `scripts/Measure-Performance.ps1`: 60 s of main-process CPU, child processes with their CPU, hook count, power source and system load. Run it three times per scenario with other work closed, and use the median:

- pod idle
- Antigravity Working, snow off
- Working, snow on
- Working, snow on, gradient off

The last three separate the snow from the gradient. Keep results in §7.

### Step 1: ARM64 build

- Publish `win-arm64` and `win-x64` to separate folders. Keep x64 for other PCs.
- Build one installer per architecture with the same `AppId`, passing `MyAppPublishDir` and an output name. Set `ArchitecturesAllowed` so the ARM64 one refuses to run on x64.
- Update `README.md`.

**Risks**
- **Leftover x64 DLLs.** The install folder has five, including `wpfgfx_cor3.dll`. [M] An ARM64 exe may try to load them and crash. [A] Have the installer delete those five by name, and never with a wildcard: `pomodoro.json` and `calendar\` are in the same folder.
- **DLLs can come back.** `HookInstaller.Install` copies every file beside the exe into `%LOCALAPPDATA%\agPod` (`HookInstaller.cs:81`). Limit it to the files we ship.

**Done when:** Task Manager shows ARM64; installing over the current x64 version works and keeps settings; modules, toasts and hooks work; CPU in the snow scenario drops by at least 35%.

### Step 2: Replace PowerShell

- **Processes:** enumerate `language_server.exe` with the Windows API, keeping the same two path checks.
- **Token:** hub JSON first, as now; otherwise the command line via `NtQueryInformationProcess` (`ProcessCommandLineInformation`).
- **Parent ID:** still needed for `WindowProcessId`; from a Toolhelp snapshot.
- **Ports:** `GetExtendedTcpTable`, IPv4 and IPv6. Build 26300 reports some listeners as state 0, so accept 0 and 2 with remote port 0, as now.
- **Bugs:** skip discovery when Antigravity is off; back off 3, 6, 12, then 20 s on failure; discover outside `_gate` and take it only to swap `_servers`.
- A failed lookup keeps servers that still answer. Approvals still clear when the server itself is unreachable.

**Must not change:** tokens and command lines are never logged; requests stay on 127.0.0.1; `BinaryId` keeps its exact format (`length:UTC ticks`), or every verified Antigravity install becomes unverified.

**Risks**
- `ProcessCommandLineInformation` is undocumented. If it fails, report "unavailable" rather than falling back to PowerShell.
- Moving discovery out of `_gate` means a server can be disposed during a call. Dispose only while holding `_gate`.

**Done when:** no `powershell.exe` children in 10 minutes; old and new discovery return the same endpoints here, for Antigravity and Antigravity IDE; a lookup takes under 50 ms; tests cover back-off, the off switch, and approving during a slow lookup.

### Step 3: Separate hook program

C# with NativeAOT, so it can share `IpcMessages.cs`, `NamedPipeConfig.cs`, `NamedPipeClient.cs` and the logic in `HookHandler.cs`.

**Prerequisite:** this PC has no ARM64 C++ linker. Only x64 and x86 `link.exe` were found, and no ARM64 Windows SDK libraries in the usual folder. [M] NativeAOT needs Visual Studio's ARM64 C++ build tools and a Windows SDK, so **ask before installing them.** Without them, use a small non-WPF .NET program and measure it.

- New `HookCli/` project producing `agPod-hook.exe`. Add `HookCli\**` to the `Compile Remove` in `AgyPet.csproj`, or the main app will compile it too.
- JSON through a source-generated `JsonSerializerContext`; reflection-based JSON does not work reliably under AOT.
- Don't use `PetConfig.Load()`: it pulls in every module's settings and can rewrite `config.json`. Read only `EnableAntigravity` and `EnableDecisionLogging`, with the same defaults (both on) and the legacy path.
- Build as a windowless app with redirected input and output, so no console flashes up.
- Point `HookInstaller` at `agPod-hook.exe`, falling back to `AgyPet.exe hook …` if it's missing. Keep `AgyPet.exe hook` working.
- On app start, rewrite our `pet` entry in `hooks.json` only if it already exists and still uses the old command. Back up first. Never re-add hooks that were removed.
- Add the file to `installer.iss`. Have `installer.ps1` copy it too, or retire that script: it installs to a different folder.

**Must not change:** prints `{}`, exits 0, 2 s input limit, 150 ms pipe timeout, and never becomes an approval gate (no `PreToolUse`).

**Done when:** for recorded payloads of each hook type, including non-English text, a byte-order mark, empty and broken input, old and new send the same message; median run is under 100 ms with agPod running; also works with agPod closed and with spaces in the path.

### Step 4: Snow and gradient limits

**Snow**
- Cap redraws at 24 fps. Skip physics, `TickFrost` and `InvalidateVisual` together, and pass the accumulated time to `Step`.
- Drive it with a timer instead of `CompositionTarget.Rendering`, which wakes WPF every frame even when the work is skipped.
- Stop new flakes on battery or with Energy Saver on, with a Settings → Festive switch, "Snow on battery", **default off**. Preview always works. Use `BatteryStatus.Read()`; a PC with no battery counts as plugged in. Energy Saver needs the `SystemStatusFlag` that `BatteryStatus` reads but doesn't expose.

**Gradient**
- Cap at 15 fps, 10 on battery. The drift periods are 7 s or longer, so this should not be visible. [A] Check by eye.
- Shrink the pod window to what it currently shows **only if** step 0 shows the gradient is still expensive. It affects dragging, animation and the drawer.

**Limits of this step:** in the benchmark, capping at about 30 fps saved nothing on x64, because the PC only reached 16–17 fps anyway. [M] The cap helps once ARM64 or a quieter PC makes higher rates possible. On a busy PC, only the battery rule or step 5 helps.

**Done when:** redraws never exceed the cap; snow stops within 5 s of unplugging; existing snow, frost and mesh tests pass. Update the cost figures in `snow-plan.md` and `antigravity-mesh-gradient-plan.md`.

### Step 5: DirectComposition snow (only if needed)

Draw the snow on the GPU in a native window (`WS_EX_NOREDIRECTIONBITMAP`), so frames never pass through the CPU. `SnowSimulation` has no WPF in it and stays as is; `SnowLayer`'s drawing is rewritten.

**Prototype first, about a day:** plain dots, no drift or icicles. Continue only if all pass:

1. Clicks, scrolling and dragging pass through to other apps, including apps run as administrator. A previous DWM-glass attempt swallowed every click (`ClickThroughOverlayWindow.cs:28`).
2. It stays below the pod and above normal windows.
3. Under 10% of a core on ARM64 at 24 fps.
4. Survives sleep, display changes and GPU driver resets.

**Not chosen:** redrawing small areas around each flake. WPF merges changed areas into a few rectangles, and flakes are spread over the whole screen. [A]

**Alternative:** default "Where it falls" to Around the pod. The overlay window would have to shrink too; today it covers the work area either way.

## 5. Targets

Main process on ARM64, plugged in, other work closed:

| Scenario | Now | Target |
|---|---|---|
| Pod idle | Not measured | Under 1% of a core |
| Working, snow off | Not measured | Under 10% of a core |
| Working, snow on | 75–90% of a core | Under 25%; under 15% after step 5 |
| Snow on battery | Same as plugged in | No snow drawn once it has settled and melted |
| PowerShell launches | About every 25 s | None |
| One hook | About 2 s | Under 100 ms |

## 6. Questions

For Shaurya:
1. Is snow off on battery by default OK?
2. OK to install the ARM64 C++ build tools for step 3?

For the reviewer:
1. Will an ARM64 single-file app load an x64 `wpfgfx_cor3.dll` sitting beside it?
2. Does WPF copy the whole layered window per frame, or only what changed?
3. Can a click-through `WS_EX_NOREDIRECTIONBITMAP` window be reliable without `WS_EX_LAYERED`?
4. Does `GetExtendedTcpTable` show the same state-0 listeners on build 26300?
5. What else runs constantly that §2 misses? Ultra Festive starts in Christmas week, adds two more layered windows, and hasn't been measured.

## 7. Results

| Step | Date | Scenario | Before | After |
|---|---|---|---|---|
| | | | | |
