# Edge light — plan

A soft ring of light around the screen's edges that lights your face on video calls, like macOS Edge Light. It shows on the pod's display, under the pod, and you can click through it.

## Behaviour

- **When it's on.** Settings → Edge light → Turn on: *Off*, *With the camera* (on while any app uses a camera), or *Always*. Never on the lock screen.
- **Camera.** Windows records camera use per app in the privacy consent store (`HKCU`/`HKLM\…\CapabilityAccessManager\ConsentStore\webcam`, packaged apps plus `NonPackaged\<exe>`). An app is using the camera while its `LastUsedTimeStop` is 0. Polled once a second while the mode is *With the camera*. The light stays on for 3 s after the camera stops, so apps that reopen the camera while joining a call don't make it blink.
- **Tray toggle.** Tray menu → Edge light turns it on or off now, whatever Settings says. It lasts until what Settings asks for changes (the camera turns on or off, or the mode changes).
- **Preview.** Settings → Preview shows it for 10 s. Moving the Brightness, Warmth or Width sliders shows it for 4 s.
- **Area.** The pod display's work area, or the whole display while a full-screen app is in front (often the call itself).
- **Moves out of the way.** When the pointer comes onto the light or within 60 DIPs inside it, a soft patch of the light around the pointer fades to 8% over 0.2 s, and comes back when the pointer leaves.
- **Fades.** In over 0.35 s, out over 0.45 s; instant when Animations is Off.

## Settings (Settings → Edge light)

| Setting | Values | Default |
|---|---|---|
| Turn on | Off · With the camera · Always | Off |
| Brightness | Dim · Soft · Medium · Bright · Max (45–100% opacity) | Bright |
| Warmth | Candle 2700 K · Warm 3500 K · Soft 4500 K · White 6500 K · Cool 8000 K | White |
| Width | Slim · Medium · Wide · Wider · Widest (7 / 10 / 14 / 19 / 25% of the display's shorter side) | Medium |
| Move out of the way | on / off | on |

Stored as `EdgeLight` (`EdgeLightSettings`) in config.json.

## Design

- `Config/EdgeLightSettings.cs`: settings, normalising, colour temperature to RGB.
- `Native/CameraActivity.cs`: reads the consent store.
- `Controls/EdgeLight/EdgeLightLayer.cs`: draws the band. Straight edges are linear gradients and the corners are radial gradients with the same profile, concentric with the band, so it's smooth all the way round with no blur effect. The layer is static, so it costs nothing between changes.
- `Controls/EdgeLight/EdgeLightRules.cs`: when it shows and when the pointer is near. No WPF window, so tests cover it.
- `Views/ClickThroughOverlayWindow.cs`: the layered, `WS_EX_TRANSPARENT` topmost window shared with snow, kept just below the pod.
- `Views/EdgeLightOverlayWindow.cs`: fades, and the pointer patch (a radial opacity mask that exists only while the light is dodging).
- `MainWindow.EdgeLight.cs`: the 1 s watch (camera, preview end, settings), the pointer poll (33 ms, 16 ms while fading, only while showing) and the tray toggle.

## Tests

`EdgeLightTests`: settings defaults and normalising, colour temperature, the band's shape (bright core on every side, rounded outer corner, no step where edge meets corner), show rules, pointer reach, camera key values. `--ui-edgelight`: the real overlay follows a pretend camera, lingers after it, obeys the tray toggle, dodges, applies settings, previews, and never takes the pointer.
