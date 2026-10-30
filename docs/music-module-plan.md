# Music module: implementation plan

> **Note (October 2026):** Superseded in part by [standard-mods-plan.md §8](standard-mods-plan.md): the expanded card redesign (Figma spec, play/pause + volume bar + dual-button skip pill), mouse-wheel volume adjustment with unmute on scroll up, filled rounded Material Symbols, contrast enforcement (≥ 7:1), and the Music AOD mini (`music.resume` with Resume and Open app states).

21 October 2026. U0–U5 implemented (notes below). Sources:
- `main` at `6a4eda4` plus the uncommitted Downloads module in the working tree (the most recent pattern this module follows)
- [generic-pod-visual-spec.md](generic-pod-visual-spec.md), [downloads-module-plan.md](downloads-module-plan.md), [pomodoro-module-plan.md](pomodoro-module-plan.md)
- the owner's brief and Figma frames on 21 October 2026: **Normal L**, **Next – Normal L**, **Expanded L**. The card appears whenever something is playing (anything that shows in the Windows quick-settings media flyout), with a progress arc around the album art and a separate circle on the right for the next song, which then transitions into the main slot.
- the owner's answers on 21 October 2026: next-song circle shown at the track change (M-01), the "55" ring is the playing app's volume (M-02), the card colour comes from the album art (M-03), paused media stays for a while and then hides (M-04)
- the owner's second round on 21 October 2026: empty-area click opens the app (M-05), volume ring is display-only (M-06), cycle between playing apps (M-07), privacy mode ignored (M-08), plus M-09–M-13 as recommended. Every decision is now closed (§13).

**U0 notes (21 October 2026)**
- `Modules/Music/MediaModels.cs`, `IMediaSource.cs` and `GsmtcMediaSource.cs` are in; nothing is registered or visible yet.
- `MediaSessionSnapshot` carries no WinRT types; album art is an `OpenThumbnail` delegate that copies at most 4 MB into a `MemoryStream`.
- Manual probe: `dotnet run --project Tests/ApprovalTests.csproj -- --music-probe [seconds]` (not `--ui-music --probe`). Model checks are in `Tests/MusicTests.cs`, run by the default suite.
- Probe runs on 21 October 2026 (one app with a hashed AUMID playing, Brave paused):
  - **Change events arrive** and a track change came through, with title, artist and album art.
  - **`GetCurrentSession()` returns a separate object** that matches none of the `GetSessions()` objects, not even by COM identity (IUnknown pointer). `GetSessions()` itself does reuse its wrappers. The source therefore matches the current session by `SourceAppUserModelId`; with several sessions from one app it takes the single playing one, else none. (The first run's `current=none` was this bug, not Windows.)
  - `GetCurrentSession()` can still be null when only paused sessions exist, so §3.1's automatic choice must not rely on it for paused media.
  - One app reported a **hashed AUMID** (`F0DC299D809B9700`) instead of an exe name or package AUMID. App names (source row, drawer) and the volume matching in §5.6 need a fallback for these: resolve through the shell's AppUserModelID registrations, or show the artist line only [A: identify which app this was].
  - **The same app's timeline is unreliable:** the first song reported `0:19 of 3:45`, then mid-song the timeline reset to `0:00 of unknown` and stayed that way for the next song too. The card must cope with a timeline that disappears mid-track: hide the arc, don't flash it on and off, and disable seeking.
  - A Brave live stream reported unknown duration but `seek=True`; seeking must also require a known duration, as §3.4 says.
  - YouTube titles can be very long (~100 characters); the 200-character cap keeps them.
- Not yet observed: pause/resume and seek during a probe window, Spotify desktop, and a timeline that keeps updating.

**U1 notes (21 October 2026)**
- In: `Modules/Music/NowPlayingTracker.cs`, `Modules/Music/MusicModule.cs`, `Config/MusicSettings.cs` (+ `SettingsService.MusicEnabled/Music/UpdateMusic`, kept on reset), the registry entry (after Downloads), a `MusicNote` glyph, and a **temporary** `Controls/MusicCardView.cs` (glyph, title, artist; expanded adds album, time and session count). U2 replaces the view.
- No Settings page yet (U5): the module is off by default, so in the real app it can only be enabled by setting `"Music": { "Enabled": true }` in `%APPDATA%\agPod\config.json`.
- Not wired yet: album art and tint (U2: every song counts as "art ready", so transitions only wait for the 250 ms settle), app activation on click (U3: a no-op service), the volume ring and controls UI (U3). Play/Pause works from the drawer.
- Tracker choices made while implementing:
  - A session that is already paused when first seen dates its pause from its last timeline report, so a tab paused long ago doesn't show (or count towards the badge) for 30 s after start.
  - The session count (badge, `n of m`) counts only visible sessions: playing, or paused within the grace period.
  - Settling and the split show the outgoing song with a full arc.
  - A further song change mid-split restarts the transition once; a second one shows the latest song without animating.
  - App names come from the AUMID (`Spotify.exe` → Spotify, `…!Spotify` → Spotify); hashed IDs show as "Media".
- Checks: tracker and module tests in `Tests/MusicTests.cs` (default suite); `--ui-host` and `--ui-launcher` still pass with a fifth card module. Live: `--music-probe [seconds] --module` runs the real module on the temporary test config; it showed a playing YouTube song as a Normal card with no arc (that app reports no duration) and `sessions=1` with a long-paused Brave tab.
- Not yet seen in the real pod window: the card itself, hover, and the transition at a real song change.

**U2 notes (21 October 2026)**
- In: `Modules/Music/ArtPalette.cs`, `Modules/Music/AlbumArtLoader.cs`, `Controls/RingGeometry.cs` (shared arc builder; `ProgressRing` now uses it), `Controls/ArtRing.cs`, and the real normal and paused layouts in `Controls/MusicCardView.cs`. The module tints the card from the art and marks a song "art ready" for its transition once its thumbnail has decoded.
- Choices made while implementing:
  - **Saturation clamp is 0.35–0.85, not 0.70:** the design's blue (`#8FD1F6`) has saturation 0.84, and the 0.70 cap would have greyed it.
  - **Paused glyph:** a white `pause` on a 16 DIP dark badge (black 60 %) over the dimmed art, because a bare black glyph disappears on dark covers.
  - **The arc moves in whole degrees:** it is rebuilt only when it moves by at least 1°.
  - **Credits line:** the artist keeps its natural width, capped at 150 DIP. The album gets the rest after an 8 DIP gap, and is hidden when less than "Ab…" would fit.
  - **Art cache:** a song whose art loaded keeps it if a later update arrives without a thumbnail. A song first seen without art is retried when a thumbnail appears.
  - **Art decoding:** art is centre-cropped to a square and capped at 96 px. Small art is never enlarged.
- Bug found by the tests: a load that finished synchronously (no thumbnail) stayed in the in-flight list, which blocked art that arrived later. Fixed.
- Checks:
  - default suite: palette (hues keep 7:1 contrast, greyscale → neutral, the design blue survives), loader (16:9 → 96 px square, corrupt data, cache size, late art), and module art (tint, colours off, a transition waits for the new art, the swap recolours)
  - `--ui-music` drives the real pod window (playing, no art, paused, live, long text, expanded) and checks L geometry beside Antigravity's Mini (shell 249), the ring at (4, 4) at 32 DIP, the arc angle and contrast; previews go to `obj/music-*.png` at 3×
  - `--ui-downloads`, `--ui-host` and `--ui-launcher` still pass
  - live probe: real YouTube art decoded in about 0.1 s and tinted the card `#E4B69F`
- Not yet checked: text fit at 125/150 % DPI, and the card in the running app.

**U3 notes (21 October 2026)**
- In:
  - the expanded layout in `Controls/MusicCardView.cs`
  - `Controls/MusicSeekBar.cs`, which also holds `VolumeRing`
  - the session badge on `ArtRing`
  - `Modules/Music/MediaAppMatch.cs`, the pure AUMID → process/window rules
  - `Native/AppWindows.cs`, which also holds `AppActivator`
  - `Native/AppAudioVolume.cs`, read-only Core Audio interop
  - glyphs downloaded from the Material Symbols release SVGs (FILL 1, as in the frames): `FastRewind`, `FastForward`, `Artist`, `Album`, `VolumeOff`, `SwapHoriz`, plus the real `MusicNote` path in place of the U1 one
- The **hashed AUMID is Zen Browser** (Firefox-based): `F0DC299D809B9700` is the hash of its install path.
  - It is found through the window whose title contains the song. That only works while the song's tab is the active tab, because a browser's window title follows the active tab.
  - Once found, the AUMID → process link is remembered for the session, so background tabs still get the volume and the window.
- Layout as built (measured in `--ui-music`):
  - padding 8; the controls row is 36 high
  - the pill is 104 wide: previous and next are 32 each, the art cell is 37 including the two 1.5 DIP dividers
  - the volume ring is at (156, 8); without a matched audio session the ring and its gap collapse and the rest centres
  - the seek bar is at (8, 50), 184 wide
  - the title wraps to 2 lines; the artist and album rows are Medium 12, each with a 14 DIP glyph
  - heights: **136** with a one-line title and an album; **+16** for a two-line title; **−22** with no album
  - the source row is 24 high (the round switch button), so it adds **30**, not the planned 22
- Other choices:
  - **Clicks:** the art in the pill and any empty area open the app. The volume ring isn't hit-testable, so a click on it counts as an empty-area click.
  - **Seek bar:** the seek is sent on release. The thumb then holds the released spot for up to 2 s until the app reports a nearby position, so it doesn't jump back. Left/right arrow keys seek ±5 %. A lost mouse capture cancels the drag.
  - **Seek position:** a seek is sent relative to the timeline's start (Start + fraction × duration).
  - **Volume:** read on expanding and once a second while expanded, never while collapsed. The app → process match is cached per app and song.
  - **Bringing the app forward:** the app's window comes forward, preferring the window whose title names the song. Packaged apps without a window of their own use `IApplicationActivationManager`.
- Checks:
  - default suite: AUMID parsing, window choice (titled browser window, hashed AUMID by title, the remembered process), the process filters, expanded-only volume reads with cached matching, and seek with a timeline start
  - `--ui-music` adds: expanded, muted, no volume (live, two-line title), two apps (badge), and two apps expanded (source row)
  - live: Zen's window was found and its mixer volume read (100)
- Not checked live: activation, because it would bring a window forward in the middle of your work. Try it by clicking the card.

**U4 notes (21 October 2026)**
- In: the split layout and the slide-in in `Controls/MusicCardView.cs`, and swap detection in `MusicModule`. The tracker's timings from U1 are unchanged: 250 ms settle, art wait up to 1.2 s, 1.3 s split.
- Split (Next – Normal L), drawn inside the one 200 DIP card, so the host needed no changes:
  - The left segment is 157 wide with a 20 DIP rounded right end.
  - A frozen shell-black mask fills the rest of the card's rounded outline, except a 40 DIP circle at x = 160. That leaves the 3 DIP gap.
  - The circle is filled with the new song's tint and holds its art at 32 DIP.
  - The text column narrows to 107, so the album trims first (`Rom…`). The left ring shows the outgoing song with a full arc.
  - The host clips content only to the card's rectangle, so the mask is intersected with the card's rounded outline. A plain rectangle poked past the shell's curve.
- Swap:
  - The host cross-fades to the new song and lerps the colour to its tint.
  - The incoming view slides the art from the circle's centre into the ring: **160 DIP**, not the plan's 117, which was miscounted. It also shrinks from 32 to 26 DIP.
  - The slide is **450 ms ease-in-out**, not 300 ms ease-out. The host shows the incoming layer only from 75 ms into its 300 ms cross-fade, so a 300 ms ease-out finished almost unseen. This one does most of its travel while the layer is visible.
  - It's a WPF animation on the view, so the window repaints per frame only for those 450 ms.
- **The slide plays once:**
  - The module counts swaps (Next → Playing with the incoming song's key).
  - It hands the swap's token only to the first view applied afterwards, which is the host's incoming layer. The other layer never replays it, for example on a pause straight after.
- Checks:
  - default suite: the split view's contents, and that the slide plays once and isn't replayed on later refreshes
  - `--ui-music` runs a real song change with the transition on: near-end (arc almost closed) → split (inside 200 DIP, old colour, next art, 107 DIP text) → swapped (new colour, the slide ran once and settled). It saves `music-next.png`, `music-swap-mid-slide.png` and `music-swapped.png`.
  - The swap check waits 1.8 s: at 0.8 s it raced the end of the split once.
- Not checked live: a real song change in the running pod. The probe doesn't skip your music, so trying it means letting a song end, or skipping while the card is collapsed.

**U5 notes (21 October 2026)**
- In:
  - `Views/SettingsWindow.Music.cs`. It follows the code-only Downloads page and reuses its row helpers; there is no XAML page.
  - `Modules/Music/MusicModule.Demo.cs`
  - README "Music" and "Music privacy" entries
  - `Tests/MusicResourceCheck.cs` (`--music-resource [seconds]`) and `Tests/MusicCostProbe.cs` (`--music-cost`)
  - small edits in `SettingsWindow.xaml.cs` (init, dispose, load, navigation, Stop demo)
- **Settings → Modules:**
  - a Music card with a toggle and ⚙
  - the Music page: Enable, "Use album colours", "Animate song changes", and "Hide paused media after" (10 s / 30 s / 2 min / Never)
  - an **Apps** list of every app that had a media session since start, plus ones already hidden. Each row has a "show in the pod" toggle and its app ID; the list is the ignore list in config.
  - a status line and the privacy line
- **Settings → Demo → Music States:** all eleven `MusicDemoKind` states, with generated covers run through the real decoder.
  - A demo shows even with the module off and disables commands and activation.
  - `Transition` plays the real split → slide once.
- **Drawer:** the access view works whether or not anything is playing: Play/Pause and Settings when playing, "Nothing playing" and Settings otherwise.
- **Efficiency fix:** the card republished every second because its change check included whole seconds of position. It now refreshes only when something visible moves: the arc by 1° (collapsed) or the seek thumb by 1 DIP (expanded).
- **Not changed:** the hosted privacy page has no source in this checkout, the same as for Downloads.
- **Measured** with `--music-resource 20`: the real pod window, 8 logical processors, CPU as % of the whole machine. Steady state is from a run with `DOTNET_TieredCompilation=0`; with the default JIT, the first 20 s of a phase read up to 0.2 % while code is re-optimised.

  | Situation | CPU | Target (§6) | Private memory |
  |---|---|---|---|
  | Music on, nothing moving (live Zen session, no duration) | 0.00 % | 0.0 % ✓ | +3 MB over off |
  | Expanded, live, volume read each second | 0.02 % | ≤ 0.2 % ✓ | +17 MB once the expanded card has rendered, then flat |
  | 3:40 song, arc moving each second | 0.06 % (0.12 % in the first 20 s, art decode included) | ≤ 0.1 % ✓ | flat |
  | 3:40 song, expanded | 0.06 % | ≤ 0.2 % ✓ | flat |

  - **The pod's own first card costs about 120 MB of private memory, for any module.** Showing the Downloads demo card took 188 → 309–317 MB before Music was involved. The managed heap stays at 3.6–3.8 MB throughout, and private memory doesn't grow across phases.
  - **The §6 "< 2 MB with nothing playing" target is missed slightly:** the media session source alone is about 5 MB (`--music-cost`).
  - **Volume read:** 2.3 ms each, 11 ms for the first. Listing windows to identify a hashed app takes 5 ms, cached per song.
- **Test harness fixes:**
  - The drawer and Settings stages no longer re-run the last step's checks. A re-check with the drawer open had failed with shell 89, which is the drawer's two minis.
  - The Settings preview renders the whole window. Rendering only its content dropped the window background, which made the headings look invisible.
- **Shared working tree:** a parallel session is building the Scrobbler module here. It reuses `MediaSessionSnapshot`, `MediaTrack`, `MediaTimeline` and `GsmtcMediaSource`, so those types should stay stable. U5 didn't change them, and the Scrobbler tests pass in the default suite.
- **Not checked:** text fit at 125/150 % DPI; light theme for the Music page (only dark was rendered); the module running inside the real app with your config.

**After U5: app pill, output device and app names (21 October 2026)**
- From the owner's second Expanded L frame:
  - **Several apps playing:** the expanded card now ends in a full-width outlined pill, ‹ app name ›, 24 high with a 1.5 DIP outline. The chevrons go to the previous or next app (`NowPlayingTracker.CycleSession(now, ±1)`, which wraps round). It replaces the U3 source row (glyph, name, "1 of 2" and a round switch button), and still adds 30 DIP.
  - **Output device:** a new row after the album row: the `music_cast` glyph (FILL 1) and the device's friendly name, for example "Headphones (Qualcomm(R) Aqstic(TM) Audio)". It adds 22 DIP: 158 with one app, 188 with the pill.
- **Which device:** `AppAudioVolume.Read` now walks every active output device, not only the default, and takes the one whose sessions include the app's process. So an app sent to another device in Windows' volume mixer is placed correctly. With no matched session, it falls back to the default device. Names come from `PKEY_Device_FriendlyName` and are cached by endpoint ID.
  - Live: Brave was found on "Speakers (FxSound Audio Enhancer)", the virtual device Windows routes it through.
- **App names:** `Native/AppDisplayNames.cs` asks the shell for the name in `shell:AppsFolder\<AUMID>`, which is what the Start menu shows; results are cached. The live Start menu maps `F0DC299D809B9700` → "Zen" and `AppleInc.AppleMusicWin_…!App` → "Apple Music". The old heuristic gave "Media" and "App". IDs the shell doesn't know (`Spotify.exe` when Spotify isn't installed) fall back to the heuristic.
  - `MusicModule.AppName` is still the pure heuristic, because the Scrobbler's Settings page uses it. Music uses `AppTitle`, which goes through `MusicServices.ResolveAppName`.
- **Volume ring (M-02, changed by the owner):** the ring now shows the **output device's master (system) volume**, which is what the volume keys and the flyout change. App mixer levels sit at 100 almost always.
  - It reads `IAudioEndpointVolume` on the device the app plays on, or on the default device when no session matches, so the ring no longer disappears just because the app can't be identified.
  - It is muted when the device is muted or the app's own session is.
  - It is still display-only: only getters are called.
  - Live: 20 % on "Speakers (FxSound Audio Enhancer)", where the app level had read 100.
  - One read now costs about 5 ms, once a second while expanded (it was 2.3 ms).
- **Checks:**
  - The default suite has backward cycling, the device read (also with no matched session) and name-lookup guards.
  - `--ui-music` checks the device row (158), the pill (188, "Spotify"), and the two-source demo with pill and device.
  - Run in a scratch copy of the tree, because the Screenshots session's `Tests/ScreenshotsUiTests.cs` didn't compile and one of its unit tests was failing at the time. Neither is part of this change.

**Legend**
- **[V]**: verified in the repo.
- **[A]**: an assumption to check during implementation.
- **[M-nn]**: a decision. §13 lists the decided ones and the ones still open.

---

## 1. Summary

A **Large (200 DIP)** card that appears **while media is playing** in any app that reports to Windows' media controls (Spotify, browsers playing YouTube/YouTube Music/SoundCloud, Apple Music, Media Player, VLC with the SMTC plugin…):
- **Normal:** circular album art ringed by a **progress arc** for the current song; title on the first line, artist and album on the second.
- **Track change:** the card narrows and the **new song's art appears in its own circle on the right** (the "Next – Normal L" frame), holds for a moment, then slides into the main slot while the card recolours to the new art [M-01].
- **Hover:** expands to playback controls (play/pause, previous / art / next, the app's volume ring), a seek bar, and title / artist / album rows.
- **Colour:** a light tint picked from the album art, readable with black text [M-03].
- **Paused:** stays as a paused card for 30 s, then hides; comes back on resume [M-04].

It reads Windows' **Global System Media Transport Controls** (GSMTC, `Windows.Media.Control`), the same source as the flyout. No account, no network, no extension.

**What it can't show:** the song *after* the current one. GSMTC exposes only the current track, never the queue. So the right-hand circle shows the new song **as it starts**, not before the old one ends (M-01). §12 describes a Spotify-queue upgrade that would make it a true "up next".

## 2. What exists in the repo

| # | Finding | Evidence |
|---|---|---|
| R1 | Card modules implement `IPodCardModule` (Hidden/Mini/Normal/Expanded, content view, hover, click), optionally `IModuleLifecycle` and `IPodModuleAccess` (drawer). | [V] `Modules/PodCardModule.cs`, `Modules/PodModuleAccess.cs` |
| R2 | L preset: card 200 × 40, shell 206 × 46, card radius 20 on all corners. Expanded keeps the width and overflows below the 46-high shell. The shell is black (`#000000`). | [V] `Controls/PodVisualSpec.cs`, `MainWindow.xaml:55`, generic spec |
| R3 | `PodCardHost` morphs width/height/colour over 300 ms and cross-fades two content-view instances whenever `Visibility`, `ContentKey` or `CardColor` changes; otherwise it calls `ApplyContent` in place. | [V] `Controls/PodCardHost.cs:107-175` |
| R4 | The pod window is layered; its render loop runs only during morphs. Ticking values (Pomodoro, Downloads) update in place at ≤ 1 Hz and stay out of `ContentKey`. | [V] `MainWindow.xaml.cs:544`, Downloads plan R6 |
| R5 | `ProgressRing` draws a frozen arc geometry with no render-loop subscription; it is Downloads-specific (fixed 24 DIP, download glyph). | [V] `Controls/ProgressRing.cs` |
| R6 | Settings pattern: `AppConfigData.<Module>`, `SettingsService.<Module>Enabled` + `Update<Module>`, kept on reset; pages are `Views/SettingsWindow.<Module>.cs`. | [V] `Config/SettingsService.cs:161-210`, `Config/PetConfig.cs:42-43` |
| R7 | Services pattern: a `…Services` class of replaceable delegates, swapped with `UseServices` before `Start`. | [V] `DownloadsServices` |
| R8 | Shared privacy accessor `PodPrivacy.IsOn` (reads Calendar's flag). | [V] `Utils/PodPrivacy.cs` |
| R9 | Material Symbols already include `PlayArrow` and `Pause`; no skip, artist, album or music-note glyphs yet. | [V] `Controls/MaterialSymbols.cs` |
| R10 | Target framework is `net10.0-windows10.0.19041.0`, so the WinRT projection for `Windows.Media.Control` is available without new packages. No code uses WinRT media APIs yet. | [V] `AgyPet.csproj` |
| R11 | Test harness: default suite (`Tests/Program.cs`) plus `--ui-<module>` preview modes writing `obj/*.png`. | [V] `Tests/Program.cs:39-54` |
| R12 | Window max width is the sum of all card modules' normal presets (currently 200 + 150 + 100 + 100 + 3 × 3 + 6 = 565). | [V] Downloads plan §7 |

## 3. Behaviour

### 3.1 Which session is shown [M-07]

GSMTC lists one session per app that has registered media controls. Sessions from apps on the Settings ignore list (M-12) are dropped first.

**Automatic choice** (used until the user picks one):
1. If the system's **current session** (`GetCurrentSession()`, the one the flyout shows first) is Playing, show it.
2. Else, if any other session is Playing, show the one that **started playing most recently** (tracked by the module from `PlaybackInfoChanged`).
3. Else, the most recently paused session, for the paused grace period (§3.2).

**Cycling:** when **two or more sessions are Playing or Paused**, the card shows a session badge (§4) and the expanded card gains a **source row** with a switch button (§4). Each press moves to the next session in a stable order (by first seen). The pick is **sticky**: it overrides the automatic choice until that session is Stopped/Closed or hides after the paused grace period, then the automatic choice resumes. A new app starting to play does not steal the card from a manual pick; it only updates the badge count.

The selection is re-evaluated on `CurrentSessionChanged`, `SessionsChanged` and every session's `PlaybackInfoChanged`. A switch to a different session (automatic or manual) is a plain content cross-fade, never the next-song transition.

### 3.2 States

| State | Entered when | Card |
|---|---|---|
| **Hidden** | Module off; no session; selected session Stopped/Closed; paused for > 30 s | Hidden |
| **Playing** | Selected session's status is Playing | Normal (expanded on hover) |
| **Paused** | Status Paused (or Changing for > 2 s) | Normal, paused look (§4), for **30 s** [M-04]; held while hovered |
| **Transition** | Track identity changed while Playing and Normal (§3.3) | "Next – Normal L" for ~1.6 s, then slides back to Playing |

Track identity = `(SourceAppUserModelId, Title, Artist, AlbumTitle)`, after sanitising (§5.10). A first appearance (nothing was showing) is a normal appear morph, never a transition.

### 3.3 The next-song transition [M-01]

Triggered when the identity changes **while the card is Normal and Playing** (natural song end, the pod's Next button, the app's own skip, a keyboard media key).

1. **Settle** (≤ 1.2 s): wait until the new properties are stable for 250 ms *and* the new thumbnail is decoded (or 1.2 s passes). GSMTC often fires `MediaPropertiesChanged` several times per change (empty title, then title, then thumbnail) [A: measure per app].
2. **Split** (300 ms host morph, `ContentKey` → `next|…`): the left segment narrows to 157 DIP and the right 40 DIP circle fades in with the new art. The left segment still shows the **old** song with its arc full (360°). The title/album trim to fit (`Roma…` in the frame).
3. **Hold:** 1.0 s.
4. **Swap** (300 ms host morph, `ContentKey` → `play|<new track>`, `CardColor` → new tint): the host cross-fades to the normal view of the new song and lerps the colour. The incoming view animates its art from the right circle's position (x + 117) to the left slot, so the art reads as sliding across. The arc restarts from 0.

Skipped (the new song is just cross-faded in place) when the card is expanded (hovered), paused, "Animate song changes" is off, or another change arrives during steps 1–3 (the latest track wins, the transition restarts once, then falls back to a cross-fade to avoid looping during rapid skipping).

### 3.4 Interaction

- **Hover:** expands after the shared 180/300 ms delays, so in practice the controls are under the pointer before any click.
- **Click on an empty area** of the card, normal or expanded (anywhere that isn't a control), or on the art in the transport pill: bring the source app to the front [M-05]. Packaged apps via `IApplicationActivationManager.ActivateApplication(aumid)`; desktop apps by finding the top-level window of a process whose exe matches the AUMID (`Spotify.exe`, `chrome.exe`…) [A: AUMID formats per app]. If nothing matches, do nothing.
- **Expanded controls** (each disabled and dimmed when the session reports it unsupported via `GetPlaybackInfo().Controls`):
  - **Play/Pause** → `TryTogglePlayPauseAsync`
  - **Previous / Next** → `TrySkipPreviousAsync` / `TrySkipNextAsync`
  - **Art in the pill** → same as an empty-area click
  - **Seek bar** drag/click → `TryChangePlaybackPositionAsync` on release; disabled when `IsPlaybackPositionEnabled` is false or the duration is unknown (live streams)
  - **Volume ring** (the "55") [M-02, M-06]: **display only**. Not a button: it shows the system volume of the device the app plays on (or a muted glyph) and a click on it counts as an empty-area click. Hidden only if no output device can be read (§5.6, changed after U5).
  - **Source switch** (only with two or more sessions, §3.1) → cycle to the next session
- Buttons are real buttons, so pressing them never starts a pod drag.

### 3.5 Notifications

None. Media apps already notify on track change; the pod card is the notification.

## 4. Visual specification (L = 200, generic tokens unless noted)

Measurements are read off the supplied frames at ~3.49 px per DIP; confirm against Figma [A].

**Normal L (200 × 40):**
- **Art ring** at (4, 4), **32 × 32**:
  - album art clipped to a **26 DIP circle**, centred, `UniformToFill` (centre crop for 16:9 video thumbnails)
  - progress arc: radius 14.5, stroke **2.5**, black, round caps, from 12 o'clock clockwise, sweep = elapsed ÷ duration × 360°
  - no visible track (the frames show none); duration unknown → no arc
  - no art → `music_note` glyph (16 DIP) on black 10 %
- **Text column** from x = 42 to 192 (**150 wide**):
  - line 1, title: SemiBold 12, 16 high, end ellipsis
  - line 2: artist (SemiBold 10) then album (Medium 10) with an 8 DIP gap, 13 high; the **album trims first**, then the artist [A: the frames suggest slightly larger type than the generic tokens; confirm]
  - vertically: 4 + 16 + 1 + 13 + 6 (centred in 40)
- **Paused:** arc and art at 50 % opacity, a 12 DIP `pause` glyph centred on the art.
- **Session badge** (two or more sessions, §3.1): a 12 DIP black circle with the session count in white SemiBold 8, centred on the art ring's 1:30 position (x ≈ 30, y ≈ 6), overlapping the ring. Not in the frames [A: confirm with design].

**Next – Normal L (transition, 200 × 40):** drawn by the content view inside the single card, no host changes:
- left segment 0–157 with radius 20 on its right end; a black (shell-colour) region covers 157–200 except the circle
- right circle at x = 160, 40 × 40, filled with the **new** song's tint; the new art in a 32 DIP circle at its centre
- the 3 DIP black gap matches `PodVisualSpec.CardGap`, so it reads as a second pod card
- text column shrinks to 42–149 (107 wide)

**Expanded L (200 × measured, ~136):** padding 8/8/8.
- **Controls row** (36 high, y = 8):
  - **Play/Pause**: 36 DIP black circle, white `pause`/`play_arrow` glyph 16 DIP
  - gap 4, **transport pill** 104 × 36: 1.5 DIP black outline, radius 18; previous (35 wide, `fast_rewind` 14 DIP), the art as a 34 × 34 square between two 1.5 DIP black dividers, next (35 wide, `fast_forward`)
  - gap 4, **volume ring** 36 DIP: track black 30 %, arc black 3 DIP from 12 o'clock with sweep = volume × 360°, the number in SemiBold 14 tabular figures; muted → `volume_off` glyph. No hover or pressed style (display only).
- **Seek bar** (y = 50, 12 high): track 6 high, radius 3, black 55 % (reads as a dark tint of the surface); a 6 × 12 black thumb, radius 3, with a 2 DIP gap of track either side. Times are not shown (no room in the frame) [M-11].
- **Title** (y = 68): SemiBold 12, up to 2 lines, then ellipsis.
- **Artist row** (gap 6): `artist` glyph 14 DIP, 8 gap, Medium 12, 1 line.
- **Album row** (gap 6): `album` glyph 14 DIP, same. Row omitted when the album is empty (common for YouTube); the card shrinks accordingly.
- **Source row** (gap 6, only with two or more sessions): app glyph slot 14 DIP (`music_note`), app name ("Spotify") in Medium 12 with `1 of 2` in Medium 10 after it, and on the right a 24 × 24 round secondary button with a `swap_horiz` glyph that cycles sessions. Adds 22 DIP to the height. Not in the frames [A: confirm with design].

**Colour** [M-03]: §5.5. The transition lerps between the old and new tint through the host's 300 ms colour morph.

**Updates:** the arc and seek-thumb position update **once per second** in place (§5.8). A 3-minute song moves the arc ~2° per tick, which reads as smooth enough; no tween, so the render loop stays idle (R4).

**Drawer:** `music_note` glyph on the current tint (or `#EDEDED` when nothing is playing). Access view: subtitle = app name ("Spotify"), title = song or "Nothing playing", detail = artist · album; actions **Play/Pause** (when a session exists) and **Settings**.

**Privacy mode** [M-08]: **ignored**. Music isn't treated as sensitive, so the card shows everything regardless of `PodPrivacy.IsOn`, and it doesn't listen for privacy changes.

**Accessibility:** card automation name "Playing Motorcycle Boy by Fontaines DC, 1 minute 12 of 3 minutes 40"; every control has a name and keyboard focus.

## 5. Architecture

```
ModuleRegistry ─► MusicModule : IPodCardModule, IPodModuleAccess, IModuleLifecycle
                    │ Presentation · 1 s DispatcherTimer (only while Playing and visible)
                    │ CreateContentView → MusicCardView · CreateAccessView → ModuleAccessView
                    ├─ IMediaSource            abstraction over the session list (fakeable)
                    │    └─ GsmtcMediaSource   Windows.Media.Control adapter, events → UI thread
                    ├─ NowPlayingTracker       pure state machine (§3.2/§3.3), monotonic clock, no I/O
                    ├─ AlbumArtLoader          thumbnail → frozen BitmapSource (decoded small) + tint, LRU 8
                    ├─ ArtPalette              dominant colour → readable light tint
                    ├─ AppAudioVolume          Core Audio per-app volume/mute, read-only (COM interop)
                    └─ AppActivator            bring the source app to the front
Config/MusicSettings (in config.json) ─ Settings → Modules → Music page
```

**New files** (rough size):

| File | Purpose | ~Lines |
|---|---|---|
| `Modules/Music/MediaModels.cs` | `MediaTrack`, `MediaPlayback`, `MediaSessionSnapshot` records, sanitiser | 80 |
| `Modules/Music/IMediaSource.cs` + `GsmtcMediaSource.cs` | Session discovery, events, commands | 250 |
| `Modules/Music/NowPlayingTracker.cs` | Selection, states, position extrapolation, transition phases | 250 |
| `Modules/Music/AlbumArtLoader.cs` | Decode, cache, off-thread work | 120 |
| `Modules/Music/ArtPalette.cs` | Colour extraction and contrast clamp | 90 |
| `Modules/Music/MusicModule.cs` (+ `.Access.cs`) | Module, services, presentation, timer, demo | 380 |
| `Native/AppAudioVolume.cs` | `IMMDeviceEnumerator` / `IAudioSessionManager2` / `ISimpleAudioVolume` interop, reads only | 160 |
| `Native/AppActivator.cs` | AUMID activation / window focus | 90 |
| `Controls/RingGeometry.cs` | Shared arc builder (extracted from `ProgressRing`) | 30 |
| `Controls/ArtRing.cs` | Circular art + progress arc (normal and next circle) | 90 |
| `Controls/VolumeRing.cs` | Ring + number / muted glyph, display only | 50 |
| `Controls/MusicSeekBar.cs` | Track, thumb, drag | 110 |
| `Controls/MusicCardView.cs` | Normal / next / expanded layouts, the slide-in | 300 |
| `Config/MusicSettings.cs` | Settings model | 20 |
| `Views/SettingsWindow.Music.cs` + XAML page | Settings page | 110 |
| `Tests/MusicTests.cs`, `Tests/MusicUiTests.cs` (`--ui-music`) | Tests and previews | 450 |

Edits: `ModuleRegistry` (register after Downloads), `SettingsService` (`MusicEnabled`, `Music`, `UpdateMusic`, keep on reset, notify on load), `AppConfigData.Music` (+ `??= new()` on load like Downloads), `MaterialSymbols` (`FastRewind`, `FastForward`, `Artist`, `Album`, `MusicNote`, `VolumeOff`, `SwapHoriz`), `ProgressRing` (use `RingGeometry`), `SettingsWindow.xaml(.cs)` (Modules card + page), README + privacy line.

### 5.1 `IMediaSource` / `GsmtcMediaSource`
- `GlobalSystemMediaTransportControlsSessionManager.RequestAsync()` once on `Start`; subscribe to `CurrentSessionChanged` and `SessionsChanged`; per session subscribe to `MediaPropertiesChanged`, `PlaybackInfoChanged`, `TimelinePropertiesChanged`. Unsubscribe from sessions that disappear (avoid leaking COM event handlers).
- Every event re-reads that session (`TryGetMediaPropertiesAsync`, `GetPlaybackInfo`, `GetTimelineProperties`) into an immutable `MediaSessionSnapshot` and posts it to the UI dispatcher. All WinRT calls are wrapped: a session closing mid-call throws, which becomes "session gone".
- Commands (`TogglePlayPause`, `Next`, `Previous`, `Seek(TimeSpan)`) return `Task<bool>`; failures are swallowed and the UI re-syncs from the next event.
- The thumbnail (`IRandomAccessStreamReference`) is passed through untouched; `AlbumArtLoader` opens it.
- [A] Verify on Windows 10 19041 and 11 that `RequestAsync` works from an unpackaged WPF app (it does in community tools, but confirm with this app's manifest).

### 5.2 `NowPlayingTracker` (pure, fully unit-tested)
- **Inputs:** `Update(snapshots, now)`, `ArtReady(trackKey)`, `SetHovered(bool)`, `CycleSession()`, `Tick(now)`.
- **Selection:** the §3.1 rules, including the sticky manual pick and its release; the snapshot exposes the session count and the shown session's index for the badge and source row.
- **Position:** `Position + (now − LastUpdatedTime) × PlaybackRate` while Playing, clamped to `[Start, End]`; frozen while Paused. Some apps update the timeline only on seek/track change (Spotify historically) [A], so extrapolation is the norm. A jump > 3 s from the extrapolated value is accepted as a seek. `End ≤ Start` → unknown duration.
- **Outputs:** `Snapshot(now)` with `Form` (Hidden/Playing/Paused/TransitionSplit), the current track, the incoming track during a transition, progress fraction (or null), controls availability; `NextTick(now)`: 1 s while Playing and visible, the paused-hide deadline, the transition phase deadline, otherwise `null` (timer stops).
- **Debounce:** identity changes settle for 250 ms before the tracker acts (§3.3 step 1).

### 5.3 `MusicModule`
- `MusicServices`: `Clock`, `CreateSource` (GSMTC or fake), `LoadArt`, `ReadVolume` (volume + mute by AUMID, or null), `Activate`, `UseSystemEvents`.
- **Presentation:** `NormalSize = Large`. `CardColor` = the current track's tint. `ContentKey = $"{form}|{sessionId}|{trackKey}|{multi}"`, where `trackKey` is a hash of the identity and `multi` is whether the badge/source row is shown (it changes the expanded height); position, play/pause *icon*, volume and the badge number stay out, so they update in place. Paused is a separate form, so pausing cross-fades.
- **Tick:** `tracker.Tick` → raise `PresentationChanged` only if the visible text, arc step (rounded to 1°) or form changed → reschedule from `NextTick`.
- **Lifecycle:** `Start` (if enabled) requests the manager and builds the initial state; `Stop` disposes subscriptions and clears caches. Toggling in Settings does the same immediately. Resume from sleep: re-request the manager (sessions can go stale) [A].
- **Persistence:** none.
- **Demo kinds:** `Playing`, `PlayingNoAlbum`, `Paused`, `NoArt`, `Next` (frozen split), `Transition` (plays the full sequence), `Expanded`, `ExpandedMuted`, `ExpandedTwoSources`, `LiveStream`, `LongText`.

### 5.4 `AlbumArtLoader`
- Off the UI thread: `OpenReadAsync()` → `AsStreamForRead()` → copy to `MemoryStream` (cap 4 MB) → `BitmapImage` with `DecodePixelWidth = 34 DIP × max DPI scale × 2`, `CacheOption.OnLoad`, `Freeze()`.
- The same pass downsamples to 24 × 24 for `ArtPalette`.
- LRU cache of 8 tracks keyed by `trackKey` (art + tint), so skipping back and forth doesn't re-decode. Nothing on disk.
- A missing, corrupt or late thumbnail → `music_note` fallback and the default tint; a thumbnail that arrives later replaces it in place.

### 5.5 `ArtPalette` [M-03]
- Bin the 576 pixels by hue (12 bins) weighted by saturation × (1 − |lightness − 0.5|); ignore near-white/near-black/greys; pick the heaviest bin's average.
- Convert to HSL, set **lightness 0.76** and clamp **saturation to 0.35–0.70**; then raise lightness until the contrast with black is ≥ **7:1** (WCAG AAA), so black text and controls stay readable.
- Greyscale art → a neutral `#E4E4E4`. No art → default `#8FD1F6` (sampled from the frame [A]).
- Setting "Use album colours" off → always the default.

### 5.6 `AppAudioVolume` [M-02]
*Superseded in part after U5:* the ring now shows the matched device's master volume and the card names that device. The process matching below is unchanged, and now picks the device. See "After U5" at the top.

- Default render endpoint (`IMMDeviceEnumerator.GetDefaultAudioEndpoint(eRender, eMultimedia)`) → `IAudioSessionManager2.GetSessionEnumerator` → each `IAudioSessionControl2.GetProcessId` → match to the media app:
  - desktop AUMID that is an exe name (`Spotify.exe`) → match the process image name
  - browsers (`Chrome`, `MSEdge`, `Firefox`…) → match by browser exe; audio comes from a child process, so all matching sessions are read/set together
  - packaged AUMID (`…!App`) → match processes whose package family name equals the AUMID prefix (`GetPackageFamilyName`)
- **Read only** [M-06]: the first matched session's `ISimpleAudioVolume` (`GetMasterVolume` × 100, rounded, and `GetMute`) when expanding and once per second while expanded. The module never changes any volume.
- No match → hide the ring and centre the remaining controls.
- Hand-written `[ComImport]` interfaces (only the getters are called); no new NuGet package. All COM objects released after each call.

### 5.7 `MusicCardView`
- One code-only control (like `DownloadsCardView`) with three layouts: normal, next-split, expanded.
- `ArtRing` (art + arc), `VolumeRing`, `MusicSeekBar` are small `FrameworkElement`s that rebuild a frozen geometry only when their value changes.
- The next-split shell mask: one frozen `CombinedGeometry` (rectangle 137–200 minus the 157-wide rounded rect minus the circle) filled black.
- The slide-in: when `ApplyContent` sees `EnteredFromNext`, the art's `TranslateTransform.X` animates 117 → 0 over 300 ms (ease-out cubic), matching the host morph so it runs inside the same render window.
- Raises `PlayPausePressed`, `PreviousPressed`, `NextPressed`, `SeekCommitted(fraction)`, `SwitchSourcePressed`, `ArtPressed`; the module routes them. Empty-area clicks reach the module through `OnCardClicked` as usual.

### 5.8 Timer and cost
- One `DispatcherTimer`, running **only while a playing card is visible** (1 s), or for a pending deadline (pause-hide, transition phase). Paused/hidden/off → no timer.
- GSMTC events drive everything else; there is no polling of the session list.
- Expanded: the volume read joins the same 1 s tick.

### 5.9 Settings
- **Stored:** `AppConfigData.Music`: `Enabled` (default **false**), `UseArtColours` (true), `ShowTransition` (true), `PausedHideSeconds` (30; choices 10 / 30 / 120 / never), `IgnoredApps` (list of AUMIDs, default empty).
- **Modules page:** "Music" card with toggle and ⚙ → **Music page**: enable toggle; "Use album colours"; "Animate song changes"; "Hide paused media after"; a list of apps seen this session with an "Ignore" checkbox each (e.g. to hide browser video); a status line (`Spotify · Playing` / `No media playing`).
- **Reset to defaults** keeps Music settings, as with the other modules.
- **Demo page:** the demo kinds from §5.3.

### 5.10 Security and privacy
- Titles/artists/albums are app-supplied (and website-supplied for browsers): strip Unicode format and control characters, collapse whitespace, cap at 200 characters; render as plain text only.
- Thumbnails are decoded with WPF's built-in codecs with a size cap; a decode failure falls back to the glyph.
- No data leaves the machine; nothing is logged or written. Add a privacy-page line saying the module reads the now-playing info Windows already shows.
- Privacy mode does not apply (M-08).

## 6. Resource budget (acceptance targets)

| Situation | What runs | Target |
|---|---|---|
| Module on, nothing playing | GSMTC event subscriptions only; no timer | 0.0 % CPU; < 2 MB extra private memory vs off |
| Playing, normal | One 1 s tick: one frozen arc geometry, one layered repaint | ≤ 0.1 % average CPU |
| Playing, expanded | Plus one Core Audio volume read per second | ≤ 0.2 % |
| Track change | Thumbnail decode (once, off-thread) + two 300 ms morphs | brief spike only |
| Memory | ≤ 8 cached arts at ~70 px | < 1 MB |

Verified with Process Explorer over an hour of Spotify playback, and with a YouTube playlist in Chrome.

## 7. Layout with other modules

- **Registry order:** Antigravity, Calendar, Pomodoro, Downloads, **Music** [M-09].
- **Shell widths:** Music alone 206; beside Antigravity's Mini 40 + 3 + 200 + 6 = 249; everything at normal width 565 + 3 + 200 = **768**.
- The transition never changes the card's width (the split happens inside the 200 DIP card), so neighbouring cards never move during it.

## 8. Edge cases

| Case | Behaviour |
|---|---|
| Two apps playing | §3.1: automatic choice plus badge and source row; the user's pick sticks until that session ends; no flicker between them |
| Manually picked session closes | Falls back to the automatic choice with a cross-fade |
| Browser tab playing a video (YouTube) | Shown (it's in the flyout); the thumbnail is 16:9, centre-cropped; the user can ignore the browser in Settings |
| Live stream / radio (no duration) | No arc, seek bar disabled, transition still works on title change |
| Ads (Spotify free) | Treated as tracks; transitions as usual |
| Podcast with chapters changing the title | Counts as a track change → transition [A: acceptable?] |
| Properties arrive in pieces | 250 ms settle + art wait (§3.3) |
| Rapid skipping | One restarted transition, then plain cross-fades |
| Seek from the app | Position jump accepted; arc jumps |
| App doesn't support skip/seek | Controls dimmed and disabled |
| App closes while playing | Session removed → hide (no paused grace) |
| Sleep / resume | Re-request the manager; extrapolation clamps to duration |
| Volume app unmatched | Ring hidden (§5.6) |
| Very long titles | Ellipsis in normal; 2 lines in expanded |
| Privacy mode on | No effect on Music (M-08) |
| Module disabled while playing | Subscriptions dropped, card hidden |

## 9. Testing

- **Models/sanitiser:** bidi/control stripping, caps, identity equality.
- **Tracker** (fake clock, fake snapshots):
  - selection rules (current playing; other playing; most recent; ignore list); cycling order; a manual pick survives a new app starting and is released when its session ends
  - Playing → Paused → hidden at 30 s; hover holds; resume restores
  - extrapolated position with rate 1 and 1.5; clamping; unknown duration; seek detection
  - partial property updates settle into one change
  - transition phases and timings; skipped when expanded/paused/setting off; rapid skip restarts once
  - `NextTick` null when paused-and-hidden/off
- **Palette:** known colour swatches → expected tints; contrast ≥ 7:1 for a sweep of hues; greyscale → neutral.
- **Module:** `ContentKey` stable across ticks; changes on track/pause/form/session; commands routed; disabled controls not invoked; empty-area click activates the app; the volume service is never asked to write; privacy mode changes nothing; drawer content.
- **Volume matching** (pure part): AUMID → candidate exe/package rules.
- **UI** (`--ui-music`, previews `obj/music-*.png`, at 100/125/150 % DPI):
  - normal 200 × 40, art ring at (4,4) 32 DIP, arc at 0/90/359°
  - next-split geometry: segment 157, gap 3, circle 40; text trims
  - expanded controls row widths 36 + 4 + 104 + 4 + 36 = 184; height with and without the album row
  - paused look; no-art glyph; muted ring; live stream (no arc, disabled seek)
  - session badge inside the 40-high card; expanded height with the source row (+22)
- **Manual matrix:** Spotify desktop (Store and installer builds), Chrome/Edge (YouTube, YouTube Music), Firefox, Apple Music, Windows Media Player, VLC; skip, seek, pause, close app, two apps at once, sleep, volume per app, DPI 100/150, the full transition at song end.

## 10. Milestones (behind the module toggle, default off)

| M | Scope | Exit |
|---|---|---|
| U0 | `MediaModels`, `IMediaSource`, `GsmtcMediaSource` (+ a console dump in `--music-probe`) | Real sessions listed from Spotify and a browser |
| U1 | `NowPlayingTracker`, `MusicModule` presentation/timer/lifecycle, settings model, registry | Tracker + module tests; a plain card appears while playing |
| U2 | `AlbumArtLoader`, `ArtPalette`, `RingGeometry`, `ArtRing`, normal + paused views, glyphs | UI previews of normal/paused |
| U3 | Expanded view: controls, `MusicSeekBar`, `AppAudioVolume`, `VolumeRing`, `AppActivator`, session badge + source row | Commands and cycling work in the manual matrix |
| U4 | Next-split view and the transition sequence | Transition previews + manual check at song end |
| U5 | Settings page (incl. ignore list), drawer, README/privacy line, resource check | Full suite + §6 targets |

**Rough effort:** ~1.5 days for U0–U2 (a working card), ~2 days for U3–U4 (controls, volume interop, transition), ~0.5–1 day for U5.

## 11. Risks

| Risk | Mitigation |
|---|---|
| GSMTC timelines are stale or missing for some apps | Extrapolate from `LastUpdatedTime`; hide the arc when the duration is unknown |
| Property updates arrive in pieces | Settle window + art wait (§3.3) |
| AUMID → audio-session matching fails for some apps | Pure matching rules with tests; hide the ring when unmatched |
| Users expect "up next" *before* the song ends | Copy and README say it shows the new song as it starts; §12 path for Spotify |
| Transition feels busy on short tracks or rapid skips | Setting to turn it off; rapid-skip fallback |
| COM event handler leaks from GSMTC | Explicit unsubscribe per session; leak check in the 1-hour run |
| Album tint clashes or is unreadable | 7:1 contrast clamp; setting to use the fixed colour |

## 12. Future: a true "up next" (not v1)

The Spotify Web API's `GET /me/player/queue` returns the next track. With a Spotify connection (OAuth PKCE, like the Google Calendar setup), the tracker could accept an optional `UpNext` and enter the split state **~10 s before the song ends**, then perform the swap at the real change. Costs: a Spotify developer app, its quota rules, token storage, and polling the queue near the end of each song. Other apps would keep the at-change transition.

## 13. Decision register

### Decided by the owner (21 October 2026)

| ID | Decision | Outcome |
|---|---|---|
| — | Source | Windows GSMTC (what the media flyout shows); no accounts or extensions |
| — | Width | L = 200, per the frames |
| M-01 | Next-song circle | Shown at the track change, then slides into the main slot; works for every app |
| M-02 | The "55" ring | First the playing app's mixer volume; after U5 the owner changed it to the **output device's system volume**, muted if the device or app is muted |
| M-03 | Card colour | Light tint from the album art, readable with black; fixed blue fallback |
| M-04 | Paused | Paused look for 30 s, then hide; return on resume |
| M-05 | Clicks | Hover expands; a click on any empty area (or the pill art) brings the source app to the front; playback only via the expanded buttons |
| M-06 | Volume ring | Display only; shows the default device's volume when no session matches the app, hidden only when no device can be read |
| M-07 | Multiple sessions | Automatic choice (Windows' current session if playing, else most recently started), plus a badge and a ‹ app › pill in the expanded card (owner's frame, after U5); a manual pick sticks until that session ends |
| M-08 | Privacy mode | Ignored; Music always shows everything |
| M-09 | Registry order | After Downloads |
| M-10 | Transition timings | 250 ms settle, 300 ms split, 1.0 s hold, 300 ms swap (~1.6 s) |
| M-11 | Seek bar times | Not shown; elapsed/total in the automation name only |
| M-12 | Video sessions | Shown like music; per-app ignore list in Settings |
| M-13 | Default state | Off, like Downloads |

### Still to confirm with design

- The session badge and the source row (§4) aren't in the frames; the plan's versions are placeholders.
- The normal-card type sizes and the 32 DIP art ring were measured from screenshots, not Figma.
