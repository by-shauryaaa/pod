# Snow — plan

A festive effect: while the pod is active, snow falls, piles up on top of the pod's shell, sprinkles off the ends, and drops to the taskbar when the pod's surface goes away. Mockup: [mockups/snow-pod.html](mockups/snow-pod.html) ("On top" placement).

## Behaviour

- **When it falls.** Only while the pod is *active*: the window is showing, the shell is wider than the idle dot (46), and the shell isn't busy being something else (the All-modules drawer or the always-on display). Never during full-screen apps or games, while the session is locked, while the pod is paused or hidden, or when Animations is set to Off.
- **Where it falls.** Across the whole work area of the pod's display (default), or only a band 50 DIPs wider than the shell on each side.
- **Stacking.** Flakes that land on the shell's top edge add to a height field, one column per DIP. The pile spreads until its surface slope is under ~0.3, so the ends taper into soft shoulders over the rounded caps. The pile's limit is one DIP less than the gap above the pod (the pod sits 8 below the top of the work area, so 7), so snow never touches the screen edge.
- **Leaving the pod.**
  - *Trickles*: snow on the steep part of the caps collects and slides off in small bursts.
  - *Puffs*: occasionally a gust lifts powder off the top and it flutters sideways.
  - *Clumps*: when the pile reaches its limit, a 16–36 DIP clump slides off one end and falls.
- **Surface goes away.** Columns that are no longer over the shell release their snow as grains that fall with gravity. Shrinking (a mod leaving, or everything closing) releases from the ends inward. The pod hiding releases everything after a 0.1 s hang. A mod joining widens the shell under existing snow; the new part starts bare. Dragging the pod carries its snow along.
- **Taskbar drift.** Flakes and spilled snow collect along the bottom of the work area (the top of the taskbar). The drift settles at a depth set by the intensity (about 4 DIPs in Flurries, 11 in a Blizzard, never over 14), thins into patches when the snow stops, and is gone after five to eight minutes. Once only the drift is left it redraws once a second.
- **Frost.** The pod freezes over 25 minutes of being up and thaws over 5 when idle. Crystals creep in from the ends and edges and stay faint over the text. The pointer wipes it clear; it refreezes in 14 seconds. An approval melts it at once. An open card has none over it.
- **Frost as a Pomodoro timer.** During focus the frost is the elapsed share of the period; during the break, the remaining share.
- **Icicles.** Grow once the pod is half frosted, drip dents into the drift, and snap off when a card opens, the pod closes or the shell shrinks past them. Over 2 DIPs of snow they land upright and melt; otherwise they shatter.

## Settings (Settings → Festive)

| Setting | Values | Default |
|---|---|---|
| Let it snow | Off · In December (Dec 1 – Jan 6) · Always | In December |
| Intensity | Flurries · Light · Steady · Heavy · Blizzard | Steady |
| Fall speed | Floaty · Slow · Normal · Brisk · Fast | Normal |
| Where it falls | Whole screen · Around the pod | Whole screen |
| Settle on the pod | on / off | on |
| Settle on the taskbar | on / off | on |
| Frost and icicles | on / off | on |
| Snow on battery | on / off | off |

Stored as `Snow` (`SnowSettings`) in config.json.

## Design

- `Config/SnowSettings.cs` — settings, normalisation, `IsOnAt(local time)`.
- `Controls/Snow/SnowSimulation.cs` — all the physics, no WPF. Coordinates are overlay-local DIPs. Inputs per step: `dt`, the shell rectangle (or none) and options (density, speed factor, coverage, settle, falling). Seedable random, so tests are repeatable.
- `Controls/Snow/SnowLayer.cs` — a `FrameworkElement` that draws the simulation in `OnRender`: the taskbar drift and pile as one polygon each, flakes and grains as ellipses with frozen brushes.
- `Controls/Snow/SnowSimulation.Ice.cs` — icicles, drips and snapped icicles.
- `Controls/Snow/FrostModel.cs` — how frosty the pod is. `FrostField.cs` — the crystal pattern, drawn once into arrays with the level each pixel appears at. `FrostLayer.cs` — paints it over the pod's cards, in the pod's own window, with the wiped parts left out.
- `Views/SnowOverlayWindow.cs` — a borderless, topmost, click-through DirectComposition + Direct2D window over the pod display's work area (`WS_EX_NOREDIRECTIONBITMAP | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`). `WS_EX_NOREDIRECTIONBITMAP` keeps frames on the GPU (no CPU readback), while `WS_EX_LAYERED | WS_EX_TRANSPARENT` lets Windows pass clicks through to normal and elevated windows beneath. Replaced the earlier WPF `AllowsTransparency` window, which cost 63% of one ARM64 core (127% under x64 emulation) on Snapdragon X Plus vs. ~4% of one core at ~20–24 fps with DirectComposition. Kept directly below the pod in z-order.
- `MainWindow.Snow.cs` — decides whether snow is on, feeds the shell rectangle to the simulation every frame, creates the overlay on demand, and closes it once snow is off and everything has landed and melted. When snow is on but the pod isn't active, a 250 ms timer watches for it to become active, so the overlay costs nothing while idle.

Budget: up to ~500 flakes at Steady across a 1920-wide screen, with a hard cap of 3000 flakes and 6000 loose grains.

## Tests

`SnowTests`: settings normalisation and the December window; the pile builds under steady snow and respects its limit; shrinking the shell releases snow from the ends; removing the surface releases everything; moving the shell carries the pile; flakes stay within the cap; the simulation goes idle once snow stops; the drift builds at every intensity and melts; icicles grow, drip, snap, stand and melt; frost freezes, thaws, melts and follows a Pomodoro. `--render-snow <folder>` draws stills without showing a window.
