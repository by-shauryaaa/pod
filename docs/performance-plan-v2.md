# Performance plan (v2 — combined & audited)

Status: **draft, nothing implemented.** Line numbers refer to the working tree on 8 December 2026 (`ba30bc0` plus uncommitted changes). Incorporates both rounds of cross-review with [performance-plan.md](performance-plan.md).

**Goal:** agPod should be unnoticeable in CPU, memory, and battery use, without removing features.

Each claim is tagged **[M]** measured on this PC, **[C]** verified in code, or **[A]** assumption to test during implementation.

---

## 1. Baseline

PC: Snapdragon X Plus, 8 cores, ARM64, 1920×1200 at 60 Hz (150% DPI → 1280×752 DIP work area), Windows build 26300. Installed app (`%LOCALAPPDATA%\agPod\AgyPet.exe`): x64 (`0x8664`), emulated. "% of a core" means 100% is one core; divide by 8 for Task Manager's total CPU %.

| What | Result | Source |
|---|---|---|
| Main process (`47876`), snow falling | 75–90% of a core (up to 94%; 1,697 s CPU in ~44 min) | [M] |
| Main process RAM (`47876`) | 233–288 MB working set, ~970 MB private bytes | [M] |
| Snow alone, x64 / ARM64 | 127% / 63% of a core, at 16 / 13 fps | [M] |
| Same window, not redrawing, x64 / ARM64 | 18.5% / 3.4% of a core | [M] |
| Snow physics alone, x64 / ARM64 | 0.52 / 0.10 ms per frame | [M] |
| App start and exit, installed x64 | 1.8–2.0 s, 1.6–1.75 s CPU (first run 3.1 s) | [M] |
| App start and exit, ARM64 copy | ~0.9 s, 0.75 s CPU (first run 2.2 s) | [M] |
| Hook launches (`hooks.json`) | 222/hr (~10% of one core avg; `35156` took 3.5 s CPU, 87 MB WS) | [M] |
| PowerShell lookups (`DiscoverAsync`) | 3 in 85 s; 1.9, 2.1, and 8.6 s CPU | [M] |
| Failed PowerShell lookups/polls | 82 logged on 8 December (UTC) | [M] |
| Gradient while Working | ~24.5% of a core (different environment) | [M] `antigravity-mesh-gradient-plan.md` §6 |

`snow-plan.md` (§Design) claims snow costs ~3% of an 8-core CPU (24% of a core) at Blizzard whole-screen; on this Snapdragon X Plus it is 2.6× higher even on native ARM64 (63%) and 5× higher under x64 emulation (127%).

---

## 2. Root causes & bugs found

1. **Snow overlay at vsync on a full-screen layered window.** [C][M]
   - `OnSnowFrame` (`MainWindow.Snow.cs:155`) runs via `CompositionTarget.Rendering` (`:118`) and invalidates `SnowOverlayWindow` (`:172`) across the entire `_workArea` even when `Coverage == SnowCoverage.AroundPod` (`:129, :163`).
   - `ClickThroughOverlayWindow` (`:31`) sets `AllowsTransparency = true`, forcing full-screen GPU→CPU readback + `UpdateLayeredWindow` compositing every frame.
   - `SnowLayer.OnRender` (`Controls/Snow/SnowLayer.cs:53-224`) allocates fresh `StreamGeometry` and `Point[]` objects each frame; `TickFrost()` (`MainWindow.Snow.cs:168`) also updates/repaints `FrostLayer`'s `WriteableBitmap` on active frames.
   - **UX density vs. speed note (`SnowSettings.cs:17-18`, `SnowSimulation.cs:313-321`):** `Spawn` holds `Density` constant regardless of `SpeedFactor`. On the 1280×752 DIP area, lowering Speed to `Floaty` (`0.45×`) increases fall time from ~29 s (`Normal`) to ~64 s, more than doubling simultaneous flakes (`~81 → ~181`). This is a **visual/UX preference** (User finds even `Flurries + Floaty` too dense), not a meaningful CPU fix since snow physics is already `0.10 ms`/frame.

2. **x64 emulation on ARM64.** [C][M]
   - `README.md:45` publishes `win-x64` only, even though ARM64 .NET 10 SDK (`10.0.302`) and Desktop runtime (`10.0.10`) are available. Emulation roughly doubles snow CPU (`63% → 127%`) and hook startup (`0.9s → 2.0s`).

3. **20 s PowerShell process-discovery loop + 3 surrounding bugs.** [C]
   - `NativeApi.DiscoverAsync` (`Native/NativeApi.cs:71, :111`) spawns `powershell.exe` (`Get-CimInstance Win32_Process` + `Get-NetTCPConnection`) every 20 s (`NativeApprovalMonitor.cs:98`), even when `hub_*.json` already supplied `httpsPort` and `httpPort` (`NativeApi.cs:94-105`).
   - **Fast retry:** any failure/timeout resets `discoverAt = DateTime.MinValue` (`NativeApprovalMonitor.cs:109`), retrying 3 s later and clearing pending approvals.
   - **Ignores off switch:** discovery (`:84`) runs before `PollAsync` checks `EnableAntigravity` (`:122`).
   - **Blocks approvals:** discovery holds `_gate` (`:81`), blocking `RespondAsync` (`:543`) behind up to a 12 s timeout.

4. **Dead-code SQLite file copy every 750 ms (`TryGetTitleFromSqlite`).** [C] — *new finding*
   - When a trajectory's `summary` is empty, `PollAsync` (`NativeApprovalMonitor.cs:168-171`) calls `TryGetTitleFromSqlite(cascadeId)` (`:506-539`) every 750 ms (active) / 3 s (idle).
   - It copies `~/.gemini/antigravity/conversation_summaries.db` (**3.36 MB**) to `%TEMP%`, reads all bytes into RAM, allocates a UTF-8 string, slices a 500-char snippet, does nothing at `// Match title patterns`, and **unconditionally returns `""`**.

5. **167 MB WPF executable spawned per hook.** [C][M]
   - `HookInstaller.cs:107-140` registers `PreInvocation`, `PostToolUse` (`*`), and `Stop` to launch `AgyPet.exe hook ...`.
   - `App.xaml.cs:21, :39-45` branches early to `HookHandler.RunAsync`, but Windows/CLR still cold-starts the 167 MB self-contained WPF binary on every tool call just to send one line to the `agy-pet` named pipe (`NamedPipeConfig.cs:5`).

6. **Gradient & large pod window.** [C][M]
   - `MeshGradientSurface` (`Controls/MeshGradientSurface.cs:12, :89`) runs at 30 fps inside `MainWindow` (`AllowsTransparency="True"`). `MainWindow.xaml.cs:424` sets `Width = Math.Ceiling(2 * GetMaxShellWidth() + 32.0)` (~1946×330 px here).

7. **Other periodic background work to watch.** [C]
   - `TopEdgeWatcher` (`Utils/TopEdgeWatcher.cs:29`): 100 ms `GetCursorPos` + monitor lookup while AOD top-centre / over-cards is active.
   - `_aodFullscreenTimer` (`MainWindow.Aod.cs:20`): 2 s `SHQueryUserNotificationState` poll.
   - `_snowWatch` (`MainWindow.Snow.cs:24`): 250 ms check while in season.
   - `MainWindow.Festive.cs` (`_festiveWatch` 1 s; during Dec 22–Jan 1 or Christmas songs, `_festiveFrame` at 33–100 ms across 2 more `AllowsTransparency` layered windows + `CompositionTarget.Rendering` for Santa/fireworks).
   - `MainWindow.EdgeLight.cs` (`_edgeLightWatch` 1 s when enabled; `_edgeLightPointer` at 16–33 ms when dodge-pointer is active).

---

## 3. Order of work

| Step | Work | Size | Risk |
|---|---|---|---|
| 0 | Repeatable measurement harness | Small | Low |
| 1 | Native ARM64 build & clean installer | Small | Medium (installer/stale files) |
| 2 | Kill `TryGetTitleFromSqlite` dead copy + replace PowerShell discovery | Medium | Medium |
| 3 | DirectComposition snow prototype & swap (needed because ARM64 alone still runs 63% @ 13 fps) | Large | High; 1-day prototype gate first |
| 4 | Separate tiny C# `agPod-hook.exe` CLI (framework-dependent test first, then NativeAOT if needed) | Medium | Medium |
| 5 | Remaining limits: battery fade-out, gradient 15/10 fps cap, `AroundPod` bounds, optional UX sparsity | Small | Low |

Each step lands as its own commit and is measured before/after using Step 0.

---

## 4. Detailed steps

### Step 0: Measure (`scripts/Measure-Performance.ps1`)
Record 60 s samples (3 runs per scenario, median reported; other heavy apps closed) capturing main-process CPU %, working set, private bytes (plus managed heap vs. native/Prism virtual commit to identify the ~970 MB source), child processes (`powershell.exe`, `AgyPet.exe hook`) + CPU, hook count, AC/battery state, and total system load:
1. Pod idle (AOD off/idle, no snow)
2. Antigravity Working, snow off
3. Working, snow on (`Flurries + Floaty`, `WholeScreen`)
4. Working, snow on, gradient off

Record results in §7.

### Step 1: Native ARM64 build & clean install
- Publish `win-arm64` and `win-x64` to separate staging folders (`dist\arm64\`, `dist\x64\`), keeping `win-x64` for x64 machines.
- Build per-architecture Inno Setup installers (`agPod-Setup-arm64.exe`, `agPod-Setup-x64.exe`) sharing the same `AppId`, passing `MyAppPublishDir` and `ArchitecturesAllowed=arm64` / `x64os` (`x64compatible` would also allow ARM64).
- Update `README.md` build instructions.
- **Clean stale x64 artifacts in `%LOCALAPPDATA%\agPod`:** the install directory currently contains 7 loose runtime/loader files (`wpfgfx_cor3.dll`, `PresentationNative_cor3.dll`, `PenImc_cor3.dll`, `D3DCompiler_47_cor3.dll`, `vcruntime140_cor3.dll`, `AgyPet.deps.json`, `AgyPet.runtimeconfig.json`) plus `AgyPet-Setup.exe`. Because Windows/CLR probes `AppContext.BaseDirectory`, an ARM64 single-file binary beside x64 DLLs or stale `.deps.json` risks `BadImageFormatException`.
  - Add `[InstallDelete]` entries in `installer.iss` naming those exact 7 files (never a wildcard — `pomodoro.json` and `calendar\` live in `{app}`).
  - Fix `HookInstaller.Install` (`Install/HookInstaller.cs:81`) to copy only explicit shipped files rather than `Directory.GetFiles(sourceDir)`.

**Done when:** Task Manager Architecture shows `ARM64`; upgrade over existing x64 install preserves settings/data; modules, toasts, and hooks work; snow-scenario CPU drops by ≥35%.

### Step 2: Remove dead SQLite copy & replace PowerShell discovery
1. **Delete or gate `TryGetTitleFromSqlite`** (`NativeApprovalMonitor.cs:168-171, :506-539`): since it unconditionally returns `""`, remove the 3.36 MB temp copy + `ReadAllBytes` call immediately (if title fallback is ever wanted later, query SQLite directly with `ReadOnly` mode and cache by `cascadeId` — never `File.Copy` every 750 ms).
2. **In-process discovery (`NativeApi.DiscoverAsync`):**
   - **Enumerate running `language_server.exe` processes FIRST** via Win32 Toolhelp (`CreateToolhelp32Snapshot` / `Process32FirstW` / `Process32NextW`) to get `ProcessId` and `ParentProcessId` (`WindowProcessId`), verifying the two Antigravity executable paths via `QueryFullProcessImageNameW` and computing `BinaryId` (`length:UTC ticks`).
   - **Never trust `hub_*.json` standalone:** files in `~/.gemini/antigravity/daemon/` are named by HTTP port (`hub_<port>.json`, not PID), 13 of 14 are stale, and PIDs can be recycled. Scan `hub_*.json`, match on the JSON's `"pid"` field only against a PID already verified as a live Antigravity `language_server.exe`, and cross-check its ports against `GetExtendedTcpTable` (IPv4 + IPv6, accepting state `0` and `2` with remote port `0` for build 26300) or keep `GetExtendedTcpTable` as the authoritative port source for that PID.
   - Only read command line via `NtQueryInformationProcess(ProcessCommandLineInformation)` when no live `hub_*.json` entry matches that PID (if unavailable, skip rather than falling back to PowerShell).
3. **Fix the 3 monitor bugs in `NativeApprovalMonitor.cs`:**
   - Skip discovery when `EnableAntigravity` is false (`:122` check before `:84`).
   - Back off discovery failures (`3 s → 6 s → 12 s → 20 s`) instead of resetting `discoverAt` to `DateTime.MinValue` (`:109`). Keep healthy servers if discovery fails; clear approvals only when a server itself fails.
   - Run discovery outside `_gate` (`:81`), acquiring `_gate` only to swap/dispose `_servers` (never dispose an endpoint while `RespondAsync` holds `_gate`).

**Must not change:** tokens/command lines are never logged; HTTP stays strictly `127.0.0.1`; `BinaryId` format (`length:UTC ticks`) stays identical.

**Done when:** zero `powershell.exe` child spawns over 10 minutes; zero `agy_conv_*.db` temp copies; lookup < 50 ms; new/old discovery match on Antigravity & Antigravity IDE; tests cover off-switch, backoff, and `RespondAsync` during slow discovery.

### Step 3: DirectComposition snow (moved ahead of caps/hooks)
Native ARM64 still burned **63% of a core at 13 fps** in baseline tests, so a 24 fps cap alone cannot bring snow under 20%. Move the GPU-backed overlay prototype directly after Step 2.

Replace `SnowOverlayWindow`'s WPF `AllowsTransparency` rendering with a native Win32 overlay rendered via DirectComposition + Direct2D swapchain on GPU (`SnowSimulation` stays untouched).

**1-day prototype gate (plain dots only) — proceed only if all pass:**
1. **Cross-process click-through works reliably** for normal **and elevated (Administrator)** windows (`WM_NCHITTEST -> HTTRANSPARENT` only works within the same thread, so verify `WS_EX_NOREDIRECTIONBITMAP | WS_EX_TRANSPARENT`, plus `WS_EX_LAYERED` or empty `SetWindowRgn` if needed).
2. Z-order stays directly below `MainWindow` and above normal windows.
3. `< 10%` of one core on ARM64 at 24 fps.
4. Recovers cleanly from sleep, DPI/monitor changes, and GPU driver reset.

### Step 4: Tiny standalone C# `agPod-hook.exe`
Stick with **C#** (neither Rust nor MSVC `link.exe` is installed on this PC, and Rust's Windows target requires the same MSVC linker). Split `HookHandler` + `NamedPipeClient` into `HookCli/` producing `agPod-hook.exe`:
- **Test a tiny framework-dependent non-WPF `.NET 10` `WinExe` first** (~150 KB, uses the globally installed ARM64 `.NET 10.0.10` runtime, requires **no** C++ Build Tools). Measure against the `< 100 ms` target; if it's still too slow, install VS ARM64 C++ Build Tools (with approval) and switch `HookCli/` to `PublishAot=true` with a source-generated `JsonSerializerContext`.
- **Critical build & compatibility requirements:**
  - Must be compiled as a **windowless GUI subsystem app** (`<OutputType>WinExe</OutputType>` without `<UseWPF>true</UseWPF>`) so spawning from Antigravity never flashes a console window while preserving redirected stdin/stdout pipes (`App.xaml.cs:41`).
  - Add `HookCli\**` to `Compile Remove` in `AgyPet.csproj` and do **not** call `PetConfig.Load()` (read only `EnableAntigravity` and `EnableDecisionLogging` from `%APPDATA%\agPod\config.json` with `%APPDATA%\AgyPet\config.json` fallback, never rewriting `config.json`).
  - Preserve `%APPDATA%\AgyPet\hooks.jsonl` and mutex `@"Local\AgyPet_HookDecisionLog"` (`HookHandler.cs:95, :118`, `AppDataStore.cs:31`) so Settings diagnostics remain consistent.
  - Update `HookInstaller` (`Install/HookInstaller.cs`) + `installer.iss` (and `installer.ps1` or retire it) to point hooks at `agPod-hook.exe`, migrating existing `pet` entries in `hooks.json` on startup only if present with the old command (with `.bak`), while keeping `AgyPet.exe hook ...` functional as a fallback.

**Must not change:** writes `{}` to stdout, exits `0`, 2 s stdin read timeout, 150 ms pipe connect timeout, lifecycle-only (never `PreToolUse`).

**Done when:** recorded payloads (including UTF-8 non-English text, BOM, empty/malformed JSON) produce identical pipe messages; median execution `< 100 ms`; works with spaces in path and when `AgyPet.exe` is closed.

### Step 5: Remaining limits, battery fade-out & optional UX snow tuning
1. **Snow frame cap & `dt` clamp fix:**
   - Drive snow with a `DispatcherTimer` capped at **24 fps** (or on the DirectComposition loop) instead of `CompositionTarget.Rendering`, skipping `TickFrost()`, `Step()`, and redraws together when idle.
   - **Fix `SnowSimulation.Step` `dt` clamp (`SnowSimulation.cs:140`):** currently `dt = Math.Min(dt, .05)`. At 24 fps, minor jitter >50 ms loses simulation time; substep in `<= 0.05 s` chunks when accumulated `dt > 0.05`.
2. **Battery / Energy Saver fade-out:**
   - Expose `SystemStatusFlag` (Energy Saver) in `BatteryStatus.cs:16`.
   - Add Settings → Festive **"Snow on battery"** (default **off**): when unplugged (on PCs with a battery) or Energy Saver is active, **fade the whole snow overlay out** (~0.5–1 s) and stop/clear it immediately instead of waiting ~64 s for flakes to fall and minutes for taskbar snow to melt. Preview always overrides.
3. **Shrink overlay when `Coverage == AroundPod`:**
   - Size the overlay band around the pod instead of covering the full work area when `AroundPod` is selected (and taskbar drift isn't active).
4. **Gradient cap:**
   - Lower `MeshGradientSurface.FrameRate` (`MeshGradientSurface.cs:12`) from `30` to `15 fps` (and `10 fps` on battery / Energy Saver). Only shrink `MainWindow`'s `2 * GetMaxShellWidth() + 32` width (`MainWindow.xaml.cs:424`) if Step 0 shows the gradient itself remains >5% core CPU.
5. **Optional UX tweak (separate from CPU perf):**
   - If User still finds `Flurries + Floaty` visually too busy (~181 flakes on 1280×752), scale spawn rate with `SpeedFactor` or lower `Flurries` density.
6. Update cost estimates in `docs/snow-plan.md` and `docs/antigravity-mesh-gradient-plan.md`.

**Done when:** snow/gradient tick rates stay within caps; snow overlay fades out and stops within 5 s of unplugging; existing Snow/Frost/Mesh tests + new battery tests pass.

---

## 5. Answers to reviewer questions (from v1 §6)

1. **Will an ARM64 single-file app load an x64 `wpfgfx_cor3.dll` beside it?**
   Yes, it is a real risk: `AppContext.BaseDirectory` is probed first by Windows/CLR native library loading, and `%LOCALAPPDATA%\agPod` currently contains 5 x64 `*_cor3` / `vcruntime140_cor3` DLLs plus `AgyPet.deps.json` and `AgyPet.runtimeconfig.json`. Delete all 7 explicitly in `installer.iss` `[InstallDelete]` and stop `HookInstaller.Install` from wildcard-copying `AppContext.BaseDirectory`.
2. **Does WPF copy the whole layered window per frame, or only what changed?**
   WPF dirty-rect tracks updates, but sends the bounding dirty rectangle through `UpdateLayeredWindow`. For `WholeScreen` snow, flakes span the entire work area so the dirty rect **is** ~1920×1128 every frame. For `MainWindow`, `MeshGradientSurface` dirties the card bounds, not necessarily the full 1946×330 window.
3. **Can a `WS_EX_NOREDIRECTIONBITMAP` window be click-through cross-process without `WS_EX_LAYERED`?**
   Claude is right that `WM_NCHITTEST -> HTTRANSPARENT` only passes clicks within the **same thread**, so it will not reach other apps by itself. Cross-process click-through needs testing in the Step 3 prototype (checking `WS_EX_NOREDIRECTIONBITMAP | WS_EX_TRANSPARENT`, `WS_EX_LAYERED`, or empty `SetWindowRgn` against both normal and elevated windows).
4. **Does `GetExtendedTcpTable` show state-0 listeners on build 26300?**
   Needs runtime verification on build 26300 — and because 13/14 `hub_*.json` files are stale, `GetExtendedTcpTable` (matched strictly to verified `language_server.exe` PIDs) should stay authoritative or validate `hub_<pid>.json`.
5. **What else runs constantly that v1 §2 missed?**
   - `TryGetTitleFromSqlite` (`NativeApprovalMonitor.cs:506`) copying/reading 3.36 MB every 750 ms while returning `""`.
   - `TopEdgeWatcher` (100 ms), `_aodFullscreenTimer` (2 s), `_snowWatch` (250 ms), and Dec 22–Jan 1 `Festive` / `EdgeLight` timers.

---

## 6. Targets (ARM64, plugged in, other heavy work closed)

| Scenario | Current (x64) | Target (ARM64) |
|---|---|---|
| Pod idle | Unmeasured | `< 1%` of one core |
| Working, snow off | Unmeasured | `< 8%` of one core |
| Working, snow on (`WholeScreen`) | 75–90% of one core | `< 10–15%` with DirectComposition (Step 3) |
| Snow on battery | Same as AC | `0%` (`< 5s` via overlay fade-out) |
| Private memory (~970 MB commit) | ~970 MB | Identify cause in Step 0 and bring commit down |
| PowerShell spawns | Every ~20 s | `0` |
| One hook invocation | ~1.8–2.0 s | `< 100 ms` |

---

## 7. Results log

| Step | Date | Scenario | Before | After |
|---|---|---|---|---|
| 0 | 2026-12-08 | `baseline-x64-live` (20.3 s, AC, Snow on) | `50.0%` of 1 core (`6.25%` total), WS `165.9 MB`, Priv `918 MB`, `1` PS child (`1.77 s`), `2` hook spawns (`0.56 s`) | — |
| 1 | 2026-12-08 | `step1-arm64-live` (20.4 s, AC, Snow on, native ARM64) | `50.0%` of 1 core, Priv `918 MB` | `20.1%` of 1 core (`2.51%` total, `-60%`), WS `484.8 MB`, Priv `383.3 MB`, `1` hook (`0.08 s`) |
| 2 | 2026-12-08 | `--native-probe` + unit tests (in-process discovery) | `powershell.exe` timed out at `12,000+ ms` (1.9–8.6 s CPU); 3.36 MB SQLite copy/750 ms | `147 ms` cold (`0` `powershell.exe` spawns); dead SQLite copy removed; all tests pass |
| 3 | 2026-12-08 | DirectComposition snow prototype + `--ui-snow` integration | ARM64 WPF snow `63%` of 1 core (`13 fps`); `20.1%` live pod | Prototype `4.27%` of 1 core (`0.53%` total @ `20.5 fps`, pass-through verified); `--ui-snow` (`602` flakes, `14` icicles) passed |
| 4 | 2026-12-08 | `HookCli` standalone `agPod-hook.exe` (R2R, 340 KB) | `1,800–2,000 ms` (`1.6–1.75 s` CPU) x64 / `~900 ms` ARM64 | `~94 ms` CPU (`340 KB` binary, `-94%` CPU); `HookCliTests` parity & migration passed |
| 5 | 2026-12-08 | `step5-final-arm64` (25.2 s, AC, Snow+Gradient caps, Battery fade-out) | `50.0%` of 1 core (`6.25%` total), Priv `918 MB` | `6.15%` of 1 core (`0.77%` total, `-88%`), Priv `367.7 MB`, `0` PS children, `0` `AgyPet.exe` hook spawns |
