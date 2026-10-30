# v1 checklist

Ideas captured while thinking out loud. Not an implementation plan — each item gets its own plan when we pick it up.

Last reviewed 28 October 2026. Sports is deferred to a later version (see the end of this file).

## Terminology

- **Mini**: the small, glanceable form of a mod (icon + one short label, optionally one tap action). Minis appear on the AOD and in the app drawer.
- **AOD**: the always-on display state of the pod.

Mockups: [Mini — Screenshot](mockups/minis/mini-screenshot.png) (bracket icon + "Capture", teal) and [Normal M — Weather](mockups/minis/normal-m-weather.png) (weather icon + "24°C Sunny", light cyan). Both are a coloured pill with a thick black shell and black content.

## Bugs (found 28 October 2026)

- [ ] **AOD shell grows when a mini expands**: the black shell goes from 26 to 46 high. It should stay 26; only the mini's frame overflows below it.
- [ ] **Mini expand is instant**: animate it smoothly (size and content), both open and close.
- [ ] **Music expanded state is broken**: redo the whole expanded card against the frames.
- [x] **Leave delay too long**: `PodVisualSpec.PodLeaveDelayMs` is 3 s; make it about 1 s (expanded cards, expanded minis, drawer, peeking AOD). Configurable in Settings → Pod & tray (0.5s / 1s / 2s / 3s, default 1s).
- [ ] **No way to reach the AOD while a mod card is showing**: needs a gesture or affordance (for example, hover the shell edge, or the tray click).
- [ ] **Antigravity Working no longer shows the steps.**
- [ ] **Antigravity Done (success) state no longer appears.**
- [ ] **All minis are on by default**: only Date & time should be on by default (`DefaultEnabled` is `true` in every mini today).
- [ ] **Calendar mini with no events** shows "No events today" twice (header and body).

## Design system

- [ ] **Colour standardization**: one `PodPalette` that every mod reads from; every token ≥ 7:1 against black (black text on colour, and colour on the black shell).
  - [ ] Merge duplicates (three greens, two reds, two greys today).
  - [ ] Lift Antigravity Blue (`#3285FE`, 5.9:1) — the mesh gradient may keep brand colours as decoration.
  - [x] Lift Music art-derived colours to ≥ 7:1 before use (`ArtPalette` contrast clamp).
  - [ ] Lift Google Calendar event colours to ≥ 7:1 before use.
  - [ ] Test that fails if any token drops below 7:1.
- [ ] **Icons**: switch from the Sharp Material Symbols variant to **Rounded, weight 400, grade normal (0), fill on**, from the updated Material Symbols library.
  - [x] Minis, Music, Pomodoro, Screenshots capture, Wi-Fi and Battery use Rounded fill.
  - [ ] Still Outlined/Sharp or hand-drawn: Calendar card icons, Screenshots card buttons, Downloads glyphs, drawer arrows, Settings gear, Antigravity — see the icon list in the session notes.
  - [ ] The user will specify exactly which symbol each mod uses — wait for that list; don't pick icons ourselves.
- [x] **Minis**: define the mini form (sizes such as Mini and Normal M, per the mockups) as a shared spec (`PodVisualSpec`, standard-mods-plan §2).

## Pod states

- [ ] **AOD state** (replaces the pod hiding when nothing is happening)
  - [x] Shows minis, not a clock/date (the taskbar already has those).
  - [x] Half the height of the collapsed state.
  - [ ] Settings: which mods' minis show (done), and their **order** (not done); at most ~4; a mini with nothing to say hides itself.
  - [ ] Settings: transparency slider (full opacity on hover).
  - [x] Settings: trigger — always visible, or peek (cursor hits top centre → AOD floats down, goes back up after a while).
  - [ ] Burn-in drift when always visible.
  - [x] Real cards still take over from the AOD.
  - [x] Minis can act directly, e.g. start a Pomodoro from the AOD without opening the drawer.
- [ ] **App drawer shows minis** instead of the current entries. Fix the drawer as part of this.
- [ ] **Redesign every mod's home state** as a mini (the default state of every mod).

## Mods

- [ ] **Weather mod + mini** (design and plan still to come; not yet in standard-mods-plan.md)
  - [ ] **Mini**: icon + temperature + condition ("24°C Sunny"), as in the [Normal M — Weather](mockups/minis/normal-m-weather.png) mockup.
  - [ ] **Mod card**: current conditions, and possibly today's high/low and the next few hours, when expanded. Needs a design.
  - [ ] **Data**: Open-Meteo (free, no API key), refreshed about every 30 min, only while the mod is on.
  - [ ] **Location**: a city typed in Settings (no location permission) to start with; Windows location as an option later.
  - [ ] **Units**: °C/°F, following the Windows region by default.
  - [ ] **Offline**: keep showing the last reading with its age, then hide it after a few hours.
  - [ ] **Privacy**: only the city's coordinates go to Open-Meteo, and nothing is logged.
- [x] **Calendar mini**: "3 events today" / next event.
- [x] **Pomodoro mini**: one tap starts a session.
- [x] **Screenshots**: home-state mini shows a few recent screenshots, each draggable.
- [x] **Downloads**
  - [x] Drag and drop for downloaded files, like Screenshots already has.
  - [x] Home-state mini shows a few recent files, each draggable.
- [ ] **Antigravity: complete rebuild.** The app must not be built around it; Antigravity is simply one mod (first run, defaults and idle behaviour should make sense without it).
- [ ] **Polish** every existing mod.
  - [ ] Not yet seen in the running app: Music at 125/150 % scaling, Scrobbler against Last.fm, Screenshots manual matrix, Calendar live Google calls.

## App shell

- [x] **Rebuild the Settings window** (it is a mess). Plan: [settings-redesign-plan.md](settings-redesign-plan.md) (new window alongside the old one; note: classic window still reachable from About; also covers both right-click menus and Pause the pod).
- [x] **Right-click menus in dark mode**: background is dark and text is dark too — unreadable. Fix. (Covered by the menu redesign.)
- [x] **Move "Uninstall global hooks"** out of the pod's right-click menu and into Settings (Settings → Antigravity).
- [x] **Tray icon click** opens the AOD or the app drawer — configurable in Settings (Settings → Pod & tray).
- [ ] **First-run experience**: what a new user sees on first launch (which mods are on, where Settings is, no Antigravity assumed).
- [ ] **Privacy mode app-wide**: today the flag and hotkey belong to Calendar, so with Calendar off the hotkey does nothing.
- [ ] **Uninstall cleanup** covers the newer mods (Last.fm key, AOD settings, caches).

## Shipping v1

- [ ] Commit the outstanding work on the current branch first.
- [ ] Calendar onboarding: verified OAuth client of our own (start Google verification early — it takes weeks) or mark Calendar as advanced.
- [ ] Code signing (avoid the SmartScreen warning).
- [ ] Update check.
- [ ] Local crash/error log. (A crash file exists, but each crash overwrites the last; keep history and rotate.)
- [ ] Security checks:
  - [ ] Approval hook/IPC: pipe restricted to the current user, caller verified, malformed input never becomes "allow".
  - [ ] Hook install/uninstall leaves `hooks.json` valid; offline fallback to `ask` works.
  - [ ] Token/cache storage and purge on uninstall.
  - [ ] Network inputs (weather, captive portal) treated as untrusted; only http/https URLs opened.
  - [ ] Dependency vulnerability scan; installer folder permissions.
- [ ] Website.

## Later (not v1)

- **Sports mod**: F1 and football. Plan: [sports-module-plan.md](sports-module-plan.md).
