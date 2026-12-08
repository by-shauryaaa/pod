# Ultra Festive — plan

The whole screen joins in for Christmas: lights, a snowman, Santa and New Year's fireworks. Snow, frost and icicles are in [snow-plan.md](snow-plan.md).

## When

- **22–31 December** (default), Off, or Always. It runs ten minutes into 1 January so the fireworks are seen.
- **A Christmas song** puts the lights up on any day of the year, until it ends (four seconds' grace between songs). Songs are recognised from their title and album, as the Music mod sees them.
- Never with Animations set to Off, over a full-screen app, or on the lock screen.

## What

- **Lights.** A wire sags along the top of the screen and passes behind the pod. Bulbs come on left to right; patterns change every 24 seconds; now and then the whole string dips, slowly enough not to strobe. One dodgy bulb flickers until the pointer taps it; another works loose minutes later. Bulbs near the pointer dim, so browser tabs stay readable. With reduced motion they stay steady.
- **Snowman.** Three balls roll along the taskbar, taking the drift with them, then he dresses. He watches the pointer, leans away from it, and falls over when it hits him; his snow goes back into the drift. He's rebuilt with a scarf, then a fence, then a hard hat (which takes the first hit), then a "NO MICE" sign.
- **Santa.** Flies past when an Antigravity task of three minutes or more finishes, and on the hour on Christmas Eve. Drawn as a sticker with a white edge, so he shows up on any wallpaper.
- **New Year's Eve.** The bulbs go out one by one over the last minute. At midnight, 26 seconds of fireworks spell the year.
- **Snowflakes.** The larger flakes become six-armed crystals.

Left out on purpose: presents, and songs with side effects beyond the lights.

## Design

- `Config/FestiveSettings.cs` — saved as `Festive` in config.json.
- `Controls/Festive/FestiveRules.cs`, `ChristmasSongs.cs` — dates, long tasks and song matching.
- `Controls/Festive/LightString.cs`, `SnowmanModel.cs`, `SkyShow.cs` — behaviour, with no WPF and seedable randomness. `LightsLayer.cs`, `SnowmanLayer.cs`, `SkyLayer.cs` draw them; all the art is in code.
- `Views/FestiveOverlayWindow.cs` — click-through windows kept under the pod: a 66-DIP strip for the lights, a 150-DIP strip for the snowman, and the whole work area only while Santa or fireworks are up.
- `MainWindow.Festive.cs` — a one-second timer decides what's wanted; a second timer runs while lights or the snowman are showing, every 33 ms while something moves or the pointer is near and every 100 ms otherwise, and redraws only what changed. The pointer is read, never captured.

## Tests

`FestiveTests` (unit); `--ui-festive` (live, about a minute); `--render-festive <folder>` (stills, no window).
