# v1 checklist

Ideas captured while thinking out loud. Not an implementation plan — each item gets its own plan when we pick it up.

Last reviewed 4 November 2026. Calendar, Weather and Sports are deferred to a later version (see the end of this file). Calendar and Weather show as "Coming soon" in v1.

## Terminology

- **Mini**: the small, glanceable form of a mod (icon + one short label, optionally one tap action). Minis appear on the AOD and in the app drawer.
- **AOD**: the always-on display state of the pod.

Mockups: [Mini — Screenshot](mockups/minis/mini-screenshot.png) (bracket icon + "Capture", teal) and [Normal M — Weather](mockups/minis/normal-m-weather.png) (weather icon + "24°C Sunny", light cyan). Both are a coloured pill with a thick black shell and black content.

## Bugs (found 28 October 2026)

- [x] **AOD shell grows when a mini expands**: the shell now keeps its height; only the mini's frame overflows below it. (Fixed 4 November 2026.)
- [x] **Mini expand is instant**: now grows out of the mini (220 ms) with the content fading in, and shrinks back on close; off when Windows' Animation effects are off. (Fixed 4 November 2026.)
- [x] **Music expanded state is broken**: redo the whole expanded card against the frames. (Fixed 4 November 2026.)
- [x] **Leave delay too long**: `PodVisualSpec.PodLeaveDelayMs` is 3 s; make it about 1 s (expanded cards, expanded minis, drawer, peeking AOD). Configurable in Settings → Pod & tray (0.5s / 1s / 2s / 3s, default 1s).
- [x] **No way to reach the AOD while a mod card is showing**: touching the top centre of the screen now hides the cards at once and shows the AOD; the cards come back when the pointer leaves. Never over an approval. Settings → Always-on display → "Open the AOD over a mod card" (on by default). (4 November 2026.)
- [x] **Too many notifications**: agPod now sends no Windows notifications by default (master switch and every mod's own switch are off); things show in the pod instead. Older configs were switched off once. (4 November 2026.)
- [ ] **Antigravity Working no longer shows the steps.**
- [ ] **Antigravity Done (success) state no longer appears.**
  - Both Antigravity bugs, cause found and fixed in code (4 November 2026): on this Windows build (26300) listening sockets report state 0 instead of Listen, so agPod never found Antigravity's local API and got no steps or task updates. Discovery now accepts both. `--native-probe` checks it read-only. Still to confirm in the rebuilt app.
- [x] **All minis are on by default**: only Date & time should be on by default. (Fixed 4 November 2026; minis you already turned on stay on.)
- [x] **New Settings window** (4 November 2026): every page audited; every switch now saves its setting (a UI test flips all of them).
  - [x] All switches started off whatever their setting; segmented controls showed as radio buttons; text in dark mode, dropdowns and the selected sidebar item was invisible; scrollbars were the old Windows style; "Soon" tiles lost their background.
  - [x] Last.fm box wiped what you typed when its status changed, and lost its error message; Music card switches didn't follow outside changes; minis couldn't be dragged to the bottom; mini previews showed as black blobs; position spots had Windows' hover box.
  - [x] "Pause the pod" did nothing (the pod never checked it). Now it hides the pod, except for a waiting approval.
  - [x] Placeholders that now work: AOD opacity and burn-in protection, Display picker, Hide during full-screen apps, Animations (Follow Windows / Reduced / Off), Antigravity "Hide when idle" and approval notification, Music "Show Scrobbled", what privacy mode hides (now also songs and Antigravity text), Clear cache and logs, Erase everything, update check (manual and daily).
  - [ ] "Report a problem" stays greyed until it has somewhere to go (a URL or email).
  - [ ] The update check reads `version.json` from the agPod website (gh-pages); publish that file with each release.

## Design system

- [ ] **Colour standardization**: one `PodPalette` that every mod reads from; every token ≥ 7:1 against black (black text on colour, and colour on the black shell).
  - [ ] Merge duplicates (three greens, two reds, two greys today).
  - [ ] Lift Antigravity Blue (`#3285FE`, 5.9:1) — the mesh gradient may keep brand colours as decoration.
  - [x] Lift Music art-derived colours to ≥ 7:1 before use (`ArtPalette` contrast clamp).
  - [ ] Test that fails if any token drops below 7:1.
- [ ] **Icons**: switch from the Sharp Material Symbols variant to **Rounded, weight 400, grade normal (0), fill on**, from the updated Material Symbols library.
  - [x] Minis, Music, Pomodoro, Screenshots capture, Wi-Fi and Battery use Rounded fill.
  - [ ] Still Outlined/Sharp or hand-drawn: Screenshots card buttons, Downloads glyphs, drawer arrows, Settings gear, Antigravity — see the icon list in the session notes.
  - [ ] The user will specify exactly which symbol each mod uses — wait for that list; don't pick icons ourselves.
- [x] **Minis**: define the mini form (sizes such as Mini and Normal M, per the mockups) as a shared spec (`PodVisualSpec`, standard-mods-plan §2).

## Pod states

- [x] **AOD state** (replaces the pod hiding when nothing is happening)
  - [x] Shows minis, not a clock/date (the taskbar already has those).
  - [x] Half the height of the collapsed state.
  - [x] Settings: which mods' minis show, and their **order** (drag or Alt+arrows); a mini with nothing to say hides itself.
  - [x] Settings: transparency slider (full opacity on hover).
  - [x] Settings: trigger — always visible, or peek (cursor hits top centre → AOD floats down, goes back up after a while).
  - [x] Burn-in drift when always visible.
  - [x] Real cards still take over from the AOD.
  - [x] Minis can act directly, e.g. start a Pomodoro from the AOD without opening the drawer.
- [ ] **App drawer shows minis** instead of the current entries. Fix the drawer as part of this.
- [ ] **Redesign every mod's home state** as a mini (the default state of every mod).

## Mods

- [x] **Calendar and Weather show as Coming soon** in the pod's Settings (Developer mode in About & updates unlocks Calendar; its stored settings and accounts are kept).
- [x] **Pomodoro mini**: one tap starts a session.
- [x] **Screenshots**: home-state mini shows a few recent screenshots, each draggable.
- [x] **Downloads**
  - [x] Drag and drop for downloaded files, like Screenshots already has.
  - [x] Home-state mini shows a few recent files, each draggable.
- [ ] **Antigravity: complete rebuild.** The app must not be built around it; Antigravity is simply one mod (first run, defaults and idle behaviour should make sense without it).
- [ ] **Polish** every existing mod.
  - [ ] Not yet seen in the running app: Music at 125/150 % scaling, Scrobbler against Last.fm, Screenshots manual matrix.

## App shell

- [x] **Rebuild the Settings window** (it is a mess). Plan: [settings-redesign-plan.md](settings-redesign-plan.md) (new window alongside the old one; note: classic window still reachable from About; also covers both right-click menus and Pause the pod).
- [x] **Right-click menus in dark mode**: background is dark and text is dark too — unreadable. Fix. (Covered by the menu redesign.)
- [x] **Move "Uninstall global hooks"** out of the pod's right-click menu and into Settings (Settings → Antigravity).
- [x] **Tray icon click** opens the AOD or the app drawer — configurable in Settings (Settings → Pod & tray).
- [ ] **First-run experience**: what a new user sees on first launch (which mods are on, where Settings is, no Antigravity assumed).
- [ ] **Privacy mode app-wide**
  - [x] The shortcut is registered by the app, so it works with Calendar off (4 November 2026).
  - [ ] The privacy settings are still stored under Calendar's settings (cosmetic).
- [ ] **Uninstall cleanup** covers the newer mods (Last.fm key, AOD settings, caches).

## Shipping v1

- [x] Commit the outstanding work on the current branch first. (Pushed; open as by-shauryaaa/pod#3.)
- [ ] Start Google verification for our own OAuth client now. It no longer blocks v1, but it blocks shipping Calendar, and it takes weeks.
- [ ] Code signing (avoid the SmartScreen warning).
- [ ] Update check.
- [ ] Local crash/error log. (A crash file exists, but each crash overwrites the last; keep history and rotate.)
- [ ] Security checks:
  - [ ] Approval hook/IPC: pipe restricted to the current user, caller verified, malformed input never becomes "allow".
  - [ ] Hook install/uninstall leaves `hooks.json` valid; offline fallback to `ask` works.
  - [ ] Token/cache storage and purge on uninstall.
  - [ ] Network inputs (captive portal) treated as untrusted; only http/https URLs opened.
  - [ ] Dependency vulnerability scan; installer folder permissions.
- [ ] Website.

## Later (not v1)

- **Calendar**: finish, polish and ship once Google verification is done. Unlock it by making `SettingsService.CalendarAvailable` return `true`.
  - [x] Calendar mini: "3 events today" / next event.
  - [ ] Calendar mini with no events shows "No events today" twice (header and body).
  - [ ] Lift Google Calendar event colours to ≥ 7:1 before use.
  - [ ] Calendar card icons (Rounded fill).
  - [ ] Live Google calls seen in the running app.
- **Weather** (design and plan still to come; not yet in standard-mods-plan.md)
  - [ ] **Mini**: icon + temperature + condition ("24°C Sunny"), as in the [Normal M — Weather](mockups/minis/normal-m-weather.png) mockup.
  - [ ] **Mod card**: current conditions, and possibly today's high/low and the next few hours, when expanded. Needs a design.
  - [ ] **Data**: Open-Meteo (free, no API key), refreshed about every 30 min, only while the mod is on.
  - [ ] **Location**: a city typed in Settings (no location permission) to start with; Windows location as an option later.
  - [ ] **Units**: °C/°F, following the Windows region by default.
  - [ ] **Offline**: keep showing the last reading with its age, then hide it after a few hours.
  - [ ] **Privacy**: only the city's coordinates go to Open-Meteo, and nothing is logged.
- **Sports mod**: F1 and football. Plan: [sports-module-plan.md](sports-module-plan.md).
