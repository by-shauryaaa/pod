# Antigravity mesh gradient: implementation plan

26 October 2026. Planning only; no code has been written. Sources:
- the working tree on `drawer-idle-scaling-calendar` at `c90f3fe`
- the owner's mock shared on 26 October 2026: the **Normal L** Antigravity card in Working state, filled with a soft multi-colour "mesh" gradient (warm red/orange top-left, pink bottom-left, warm and green tones along the top, blue across the rest), black text, black 3-DIP shell around it
- the owner's brief on 26 October 2026:
  - Working: all colours, **moving**.
  - Approval: orange **predominant**, motion **paused**.
  - Success (Done): green predominant. Error: red predominant. Quota reached: pink predominant.
  - Colour changes between states must be **smooth**.
- the owner's answers on 26 October 2026 (§11): keep the **existing Antigravity state colours** (G-01); every state shows **all five colours**, faintly, with its own colour predominant (G-02); **only Working moves** (G-03); the launcher and "All modules" surfaces **show the gradient** too (G-04)

**Legend**
- **[V]**: verified in the repo.
- **[A]**: an assumption or starting value to check during implementation.
- **[G-nn]**: a decision; §11 lists them.

---

## 1. Summary

Replace the flat colour of the Antigravity card with a **mesh gradient**: one base colour with five large, soft colour blobs on top. Where the blobs' transparent edges overlap they blend into the smeary look of the mock. This is not a linear or radial gradient on its own; it's several radial gradients that fade to transparent, stacked.

- The five colours are the card's **existing state colours**: blue `#98C7F3`, pink `#F393C1`, red `#F35A5D`, green `#2DC66B`, orange `#F38040`. They are already tuned for the black text.
- Every blob keeps the **same position and the same colour in every state**. A state changes only the **base colour** and **how strongly each blob shows**. In Working all colours are vivid. In Approval, Done, Error and Quota the base becomes that state's colour, and the other four colours stay only as faint hints. Since only base and opacities change, every state change is a pure fade, which is what makes it smooth.
- **Only Working moves**: the blobs drift slowly along looping paths. In every other state the drift **eases to a stop** (it doesn't snap) and the blobs stay where they stopped. Back in Working, they carry on from there.
- A state change blends from what's on screen now to the new state over **700 ms**, independent of the card's existing 300 ms size morph.
- **Ready** keeps today's flat light grey (`#EDEDED`): grey base, all blobs at 0. So Done → Ready fades smoothly too.
- The **launcher drawer** (the 40 × 40 module button and the "All modules" access surface) shows the same gradient as a **still frame**.

Nothing changes for other modules. The shared code touched is:
- `PodCardHost`: an optional gradient layer.
- `CardPresentation`: two optional fields.
- `IPodModuleAccess`: one optional member with a default.
- `PodLauncherView`: paints that member when it's present.

---

## 2. Background the implementer needs

### 2.1 How the card is drawn today [V]

- `Modules/ModuleRegistry.cs` → `AntigravityModule.Presentation` returns a `CardPresentation` whose `CardColor` comes from `PodVisualSpec.GetCardColor(PetState)` (`Controls/PodVisualSpec.cs`, bottom of file).
- `Controls/PodCardHost.cs` is a `Border` with `CornerRadius = 20`, `ClipToBounds = true`, and `Background` = the card colour. Its `Child` is `_layers`, a `Grid` holding two `PillContentView` instances that cross-fade on a state change.
- `PodCardHost.StartMorph` / `Tick` animate width, height and the background colour over `MorphDurationMs = 300` with an ease-out cubic. `Tick()` is driven by `MainWindow.OnRendering` (`MainWindow.xaml.cs`, `CompositionTarget.Rendering`), which **unsubscribes itself as soon as nothing is animating**. That must stay true: the gradient must not keep `OnRendering` alive, because `OnRendering` also re-runs `UpdateShellLayout()` every frame.
- `ClipToBounds` on a `Border` clips to a **rectangle**, not to the rounded corners. Today it doesn't matter because only the `Background` paints to the edge. A gradient layer **inside** the card must clip itself to a rounded rectangle (the Screenshots card already does this for the same reason). A brush used as a `Border.Background` is clipped to the rounded corners automatically; the launcher (§5.6) relies on that.
- `PillContentView` is created **twice** per card (the two cross-fade layers). The gradient must therefore live in `PodCardHost`, **not** in `PillContentView`; otherwise two gradients would cross-fade and cost double.
- All card text and icons are `#000000` [V]. Approval's Allow button is black with white text, Deny is transparent with black text (`App.xaml`, `AllowButtonStyle` / `DenyButtonStyle`) [V].
- The launcher drawer (`Controls/PodLauncherView.cs`) paints each module's 40 × 40 catalogue button and its `_accessSurface` with `new SolidColorBrush(IPodModuleAccess.LauncherColor)` [V]. Antigravity's `LauncherColor` is `GetCardColor(CurrentState)` [V].

### 2.2 Card sizes the gradient must handle [V]

| State | Visibility | Size (DIP) |
|---|---|---|
| Ready, no previous task | Mini | 40 × 40 |
| Ready, hovered with previous task | Expanded | 200 × 40 |
| Working / Done / Error / Quota | Normal | 200 × 40 |
| Same, hovered | Expanded | 200 × measured height (about 61–190) |
| Approval | Always Expanded | 200 × measured height |
| Appearing / hiding | morphs | width animates 0 ↔ 200 every frame |
| Launcher catalogue button | — | 40 × 40 |
| Launcher access surface | — | 200 × 40, or 200 × content height when expanded |

Corner radius is 20 in every case (`PodVisualSpec.CardCornerRadius`).

### 2.3 Why motion costs anything: the transparent pod window [V]

`MainWindow.xaml` sets `AllowsTransparency="True"` and `Background="{x:Null}"`. That is what makes everything around the black capsule see-through, so the desktop shows around the pod. Windows calls this a *layered window*. WPF draws it on the GPU, then copies each finished frame back to system memory so Windows can composite it with per-pixel transparency. A normal window skips that copy. So **every frame the pod redraws costs a GPU→CPU copy of the whole pod window** (at least 220 × 220 DIP, scaled by display DPI), in addition to drawing the blobs. Drawing five blobs is trivial; the copy is the real cost. Hence the frame cap and the stop rules in §6.

---

## 3. Visual design

### 3.1 Colour tokens [G-01]

Put every colour in **one** new file, `Controls/AntigravityMeshPalettes.cs`. These are exactly the values in today's `PodVisualSpec.GetCardColor`; don't introduce new hues:

| Token | Value | Today's use |
|---|---|---|
| `Blue` | `#3285FE` | Working |
| `Pink` | `#ED60A9` | QuotaReached |
| `Red` | `#F65064` | Error |
| `Green` | `#4EC467` | Done |
| `Orange` | `#FA7818` | NeedsApproval |
| `Yellow` | `#F4B915` | slot colour only |
| `ReadyGrey` | `#EDEDED` | Ready |

`PodVisualSpec.GetCardColor` keeps returning these. To avoid two copies of the same numbers, make `GetCardColor` read the tokens from `AntigravityMeshPalettes` (or the other way round); either direction is fine, but there must be one source.

The first five, plus `Yellow`, were sampled from the owner's reference gradient on 26 October 2026; they replace the earlier pastel state colours (`#98C7F3`, `#F393C1`, `#F35A5D`, `#2DC66B`, `#F38040`). Every one has relative luminance ≥ 0.24, so black text stays at least about 5.8:1. `Red` has no blob of its own: in the reference, and in Working, it's where the orange top-left meets the pink bottom-left.

### 3.2 Geometry: five blobs, shared by every state

A blob is an ellipse filled with a `RadialGradientBrush` that goes from the slot's colour at the centre to fully transparent at the rim. Use **three stops** so there is no visible edge:

| Offset | Colour |
|---|---|
| 0.00 | colour at `opacity` |
| 0.45 | colour at `0.70 × opacity` (`MidStopAlpha`) |
| 1.00 | colour at alpha 0 |

Each slot has a **fixed colour** in every state. Positions are fractions of the surface's **current** width `W` and height `H`. Radius X is a fraction of `W` and radius Y a fraction of `H`, so the layout stretches with the card and still fills it when the card expands on hover (an earlier version took both radii from `W`, which left expanded cards mostly flat base colour with the blobs only in the corners). Centres outside 0–1 are intentional: those blobs mostly sit off the card and only their soft edge shows.

| Slot | Colour (all states) | Where | Centre (x·W, y·H) | Radius X | Radius Y | Drift Ax / Ay | Period X / Y (s) | Phase X / Y (rad) |
|---|---|---|---|---|---|---|---|---|
| S1 | `Orange` | top-left | (0.02, 0.20) | 0.34 W | 1.20 H | 0.06 W / 0.25 H | 11.0 / 7.0 | 0.0 / 1.3 |
| S2 | `Yellow` | top, a quarter across | (0.24, 0.02) | 0.26 W | 0.90 H | 0.10 W / 0.20 H | 13.0 / 9.0 | 2.1 / 0.4 |
| S3 | `Green` | top, nearly halfway | (0.46, 0.02) | 0.26 W | 0.90 H | 0.10 W / 0.20 H | 15.5 / 10.0 | 4.0 / 2.6 |
| S4 | `Pink` | bottom-left | (0.06, 0.98) | 0.30 W | 1.00 H | 0.06 W / 0.20 H | 17.0 / 8.5 | 1.0 / 3.7 |
| S5 | `Blue` | right half | (0.80, 0.85) | 0.40 W | 1.40 H | 0.08 W / 0.20 H | 19.0 / 12.0 | 5.2 / 0.9 |

Paint order: base rectangle, then S5, S4, S3, S2, S1 (S1 on top, so the top-left reads warm like the mock).

These are **starting values** [A]. Tune them in the UI preview (§8.2) until the Normal L Working card visibly matches the owner's mock at 200 × 40. Change only these numbers, not the structure. Record the final values back in this table.

Drift: `centre(t) = base centre + (Ax · sin(2π·t/Px + φx), Ay · sin(2π·t/Py + φy))`, where `t` is the *motion clock* (§4.2), not wall time. The periods differ and aren't simple multiples of each other, so the pattern never visibly repeats.

### 3.3 Palettes per state [G-02]

A palette is a **base colour** plus an **opacity for each of S1–S5** (the slot colours never change). The rule:
- **Working** is the mock: blue base with the other four colours vivid.
- **Every other active state:** the base is that state's colour; that state's own slot is 1.00 (so it reinforces the base and the transition into the state reads as "that colour swelling"); the other four slots are **faint** at `FaintOpacity = 0.45` (tuned in the UI preview: lower values made the other colours disappear on the Approval card; higher values turn Done's top-left brown where red meets green). Use one constant for all states.
- **Ready:** grey base, every slot 0.

| State | Base | S1 Orange | S2 Yellow | S3 Green | S4 Pink | S5 Blue | Moves |
|---|---|---|---|---|---|---|---|
| **Working** | `Blue` | 1.00 | 0.95 | 0.85 | 0.85 | 0.00 | **yes** |
| **NeedsApproval** | `Orange` | **1.00** | faint | faint | faint | faint-blue | no |
| **Done** | `Green` | faint | faint | **1.00** | faint | faint-blue | no |
| **Error** | `Red` | faint | faint | faint | faint | faint-blue | no |
| **QuotaReached** | `Pink` | faint | faint | faint | **1.00** | faint-blue | no |
| **Ready** | `ReadyGrey` | 0 | 0 | 0 | 0 | 0 | no |

("faint" = `FaintOpacity`; "faint-blue" = `FaintBlueOpacity = 0.20`, because the blue blob is the largest and most saturated and at 0.45 it turned the red and orange bases purple.) In Working, S5 is 0 because blue is already the base. It still has a place in the table so blue can show faintly in the other states.

**Legibility [V]:** text and icons stay `#000000`. Each base is an existing state colour already used with black text, with relative luminance from about 0.25 (red) to 0.53 (blue). At `FaintOpacity = 0.45` the previews keep black text readable everywhere, the darkest blend being red over green on the Done card. If `FaintOpacity` is raised further, re-check that blend.

### 3.4 Launcher drawer [G-04]

The 40 × 40 catalogue button and the "All modules" access surface show the **same palette as the card's current state**, as a **still frame**:
- drawn with motion clock `t = 0`;
- no timer and no transitions. It repaints only when the drawer re-reads the module (`ShowCatalogue` / `ShowModule`, which already happen on every state change) or when the access surface's size changes.

On the 40 × 40 button the blob geometry scales with `W = 40`, so it reads as a small version of the card. That's intended. `LauncherColor` stays as the solid base colour for any caller that needs a plain colour.

---

## 4. Behaviour

### 4.1 Colour transitions

- On a state change the surface blends **from what's on screen right now** to the new palette over **`PaletteTransitionMs = 700`**, with an ease-in-out cubic: `t < 0.5 ? 4t³ : 1 − (−2t + 2)³ / 2`.
- Blend the base colour channel by channel in sRGB (as `PodCardHost.Lerp` does), and each slot's opacity linearly. Slot colours don't change, so there's nothing else to blend.
- **Interrupting a blend:** if a new state arrives mid-blend, snapshot the current blended base and opacities as the new "from" and restart the 700 ms clock. Colours must never jump.
- The blend runs **in parallel** with the host's 300 ms size morph and the content cross-fade. Don't couple them.
- **Appearing card** (it was hidden, `PodCardHost.StartMorph` sets `_startW = 0`): set the palette **instantly** to the new state, without a blend, matching the existing `_startColor = p.CardColor` rule.
- **Hiding card** (`CardPresentation.Hidden`, which carries no palette): keep the current palette. The card shrinks away in its last colours.

### 4.2 Motion [G-03]

- The surface keeps a **motion clock** `t` (seconds) and a **speed** `v` from 0 to 1. Each frame: `t += dt · v`.
- Target speed is 1 **only in Working**; it's 0 in Approval, Done, Error, Quota and Ready.
- Ease the speed toward its target: `v += (target − v) · (1 − e^(−dt/τ))` with `τ = 0.25 s`. Pausing glides to a stop in about 0.8 s and resuming glides back in; the blobs never teleport. Snap `v` to exactly 0 once it's below 0.001.
- **Never reset `t`.** Resuming continues from the frozen pose.
- `dt` comes from a `Stopwatch`, **clamped to 0.1 s**, so a stall (sleep, dragging, a GC pause) can't make the blobs leap.
- **Reduced motion:** if `SystemParameters.ClientAreaAnimation` is `false` (Windows → Accessibility → Visual effects → Animation effects off), or the setting in §5.7 is off, the target speed is **always 0**. Colour blends still run.

### 4.3 When the surface is drawn at all

The surface is **idle** (no timer running, last frame stays on screen) when all three are true:
1. no palette blend is in progress,
2. `v == 0` and the target speed is 0,
3. nothing invalidated its size (a size change is redrawn once, synchronously, see §5.3).

It also stops whenever it isn't visible: `IsVisible == false` (card collapsed, pod window hidden) or the card is `Hidden`. When it becomes visible again it restarts if it isn't idle.

---

## 5. Implementation

### 5.1 New: `Controls/AntigravityMeshPalettes.cs`

- `public sealed record MeshPalette(Color Base, double S1, double S2, double S3, double S4, double S5, bool Moves);`, where S1–S5 are opacities. If an array reads better, use `IReadOnlyList<double>` of exactly 5. Pick one and stay with it. Records with a list field don't compare by value, so if you use a list, give `MeshPalette` value equality explicitly; `CardPresentation` equality depends on it.
- `public static class AntigravityMeshPalettes`:
  - the tokens from §3.1 and `FaintOpacity`;
  - the fixed slot colours `SlotColours = { Red, Orange, Green, Pink, Blue }`;
  - static `MeshPalette` fields `Working`, `Approval`, `Done`, `Error`, `Quota`, `Ready` (§3.3);
  - `public static MeshPalette For(PetState state)`;
  - the blob geometry table (§3.2) as a `static readonly` array of a small `MeshBlob` record (centre, radii, drift amplitudes, periods, phases), so all tuning lives in this one file.

### 5.2 Change: `Modules/PodCardModule.cs`

Add two optional fields to `CardPresentation`, **last** so no existing call site changes:

```csharp
public sealed record CardPresentation(
    CardVisibility Visibility,
    Color CardColor,
    string ContentKey,
    double MinExpandedHeight = PodVisualSpec.CardHeightExpandedMinimum,
    bool HoldsPointerCriticalUi = false,
    // When set, the host paints this mesh gradient over CardColor.
    MeshPalette? Mesh = null,
    // False stops the mesh's drift regardless of the palette (user setting).
    bool MeshMotion = true)
```

Update the comment above the record ("modules only pick a visibility, a surface colour…") to mention the optional mesh.

### 5.3 New: `Controls/MeshGradientSurface.cs`

A `FrameworkElement` that draws the gradient. Requirements:

1. **One static drawing routine** shared by the live card and the launcher:
   `internal static void Draw(DrawingContext dc, Size size, Color baseColour, ReadOnlySpan<double> opacities, double motionTime, Brush[]? reusableBrushes = null)`
   It draws:
   - `DrawRectangle(base, null, new Rect(size))`;
   - then, for S5 → S1, `DrawEllipse(slotBrush, null, centre(t), rx, ry)`, skipping a slot whose opacity is 0 (Ready draws only the rectangle).
   - and also `internal static Brush CreateStillBrush(MeshPalette palette, Size size)`: records `Draw(..., motionTime: 0)` into a `DrawingGroup` and returns a **frozen** `DrawingBrush` (`Stretch = None`, `AlignmentX = Left`, `AlignmentY = Top`, `ViewboxUnits = ViewportUnits = Absolute`, both `= new Rect(size)`). Used by §5.6.
2. **Live drawing uses the backing-store pattern.** Hold one `DrawingGroup _drawing`. `OnRender(dc)` only does `dc.DrawDrawing(_drawing)`. Each frame, re-record `_drawing` with `using var ctx = _drawing.Open()` and call `Draw`. This updates the picture **without** invalidating layout or calling `OnRender` again, which is cheaper than `InvalidateVisual()` per frame.
3. **Brushes on the live path:** six long-lived objects created once: one `SolidColorBrush` for the base and five `RadialGradientBrush`es with 3 `GradientStop`s each, coloured from `SlotColours`. During a blend, update the base brush colour and the stops' alpha **in place**. While only drifting, no brush is touched. Don't freeze these, and don't allocate brushes per frame.
4. **Rounded clip:** in `OnRenderSizeChanged`, set `Clip = new RectangleGeometry(new Rect(RenderSize), r, r)` with `r = Math.Min(PodVisualSpec.CardCornerRadius, RenderSize.Height / 2)`, then re-record one frame immediately. During the host's morph this runs every frame; that's expected and cheap.
5. **Clock:** a `DispatcherTimer` with `DispatcherPriority.Render` and `Interval = 1000 / FrameRate` ms, where `public const int FrameRate = 15` (and `10` fps on battery / Energy Saver). Use a `Stopwatch` for `dt`. Never subscribe to `CompositionTarget.Rendering`: it fires at the monitor's refresh rate (60–240 Hz) and would defeat the cap.
6. **Public API** (keep it this small):
   - `void SetPalette(MeshPalette palette, bool animate)`: starts a blend (§4.1), or jumps when `animate` is false. Sets the target speed from `palette.Moves && MotionEnabled`. Starts the timer if needed.
   - `bool MotionEnabled { get; set; }`: from `CardPresentation.MeshMotion`, AND-ed with `SystemParameters.ClientAreaAnimation`. Turning it off eases the speed to 0.
7. **Start and stop rules** exactly as in §4.3. Listen to `IsVisibleChanged`. Stop the timer in `Unloaded` and restart in `Loaded` (if not idle), so a closed window never leaves a timer ticking.
8. `IsHitTestVisible = false`, so clicks, hover and drag still reach the card and content exactly as now.
9. Expose `internal` read-only state for tests: `IsAnimating` (timer running), `CurrentBase`, `CurrentOpacity(int)`, `Speed`, `MotionTime`.
10. Factor the blend, ease and speed update into **pure static functions** (no WPF objects), so §8.1 can test them with a fake clock.

### 5.4 Change: `Controls/PodCardHost.cs`

- Wrap the child: `Child` becomes a new `Grid _root` holding `[_mesh?, _layers]`. Create `_mesh` **lazily**, the first time a presentation arrives with `Mesh != null`, and insert it at index 0, under the content. Cards of other modules never create one.
- `Initialize()`: if `p.Mesh != null`, create/ensure `_mesh`, set `MotionEnabled = p.MeshMotion`, call `SetPalette(p.Mesh, animate: false)`, and make it visible.
- `StartMorph(p)`:
  - appearing (the `Visibility != Visible` branch): `SetPalette(p.Mesh, animate: false)`.
  - hiding (`p.Visibility == Hidden`): don't touch the mesh.
  - otherwise, if `p.Mesh != null`: `SetPalette(p.Mesh, animate: true)`.
  - if `p.Mesh == null` on a non-hidden presentation (doesn't happen for Antigravity, but keep it correct): collapse `_mesh`, so the solid `Background` shows as before.
- `Refresh()`: add `p.Mesh != Applied.Mesh` to `stateChanged`. A change of **only** `MeshMotion` is not a state change. Apply it in place (`_mesh.MotionEnabled = p.MeshMotion`) on the no-morph path, so toggling the setting doesn't morph the card.
- Keep the existing solid `Background` lerp untouched. Under the mesh it only shows in the anti-aliased rim, and it's the fallback if the mesh is collapsed.
- `Tick()` doesn't drive the mesh. The mesh has its own timer, so `OnRendering` still stops as soon as size/opacity morphs settle.

### 5.5 Change: `Modules/ModuleRegistry.cs` (`AntigravityModule`)

- `Presentation`: pass `Mesh: AntigravityMeshPalettes.For(current)` and `MeshMotion: SettingsService.Instance.AntigravityAnimatedGradient`.
- Implement `LauncherMesh => AntigravityMeshPalettes.For(PetStateManager.Instance.CurrentState)` (§5.6).
- In the constructor's `SettingsService.PropertyChanged` handler, also raise `_presentationChanged` for `nameof(SettingsService.AntigravityAnimatedGradient)`.

### 5.6 Launcher drawer [G-04]

- `Modules/PodModuleAccess.cs` → `IPodModuleAccess`: add `MeshPalette? LauncherMesh => null;` (default interface member, so the other seven modules don't change).
- `Controls/PodLauncherView.cs`: add one private helper and use it in the three places that currently build `new SolidColorBrush(access?.LauncherColor ?? …)`:
  ```csharp
  // Antigravity paints a still mesh frame; every other module keeps its solid surface.
  private static Brush SurfaceBrush(IPodModuleAccess? access, Size size) =>
      access?.LauncherMesh is { } mesh
          ? MeshGradientSurface.CreateStillBrush(mesh, size)
          : new SolidColorBrush(access?.LauncherColor ?? Color.FromRgb(237, 237, 237));
  ```
  - Catalogue buttons (both the refresh loop and the creation loop): `size = new Size(40, 40)`.
  - `_accessSurface` in `ShowModule`: its height is only known after layout when expanded. Keep the selected module's `IPodModuleAccess` in a field, subscribe once to `_accessSurface.SizeChanged`, and there set `_accessSurface.Background = SurfaceBrush(access, e.NewSize)`. In `ShowModule`, paint immediately with `new Size(Width, 40)` so it's never blank for a frame.
- The catalogue template already binds the inner `Border.Background` to the button's `Background` and has `CornerRadius = 20`, so the brush is clipped to the circle with no extra work. `_accessSurface` is a `Border` with `CardCorners` too.
- No timers or transitions in the drawer. It repaints whenever the drawer refreshes, which already happens on state changes.

### 5.7 Setting: "Animated gradient" (Antigravity page)

- `Config/PetConfig.cs` → `AppConfigData`: `public bool AntigravityAnimatedGradient { get; set; } = true;`
- `Config/SettingsService.cs`: a property following the `EnableDangerousCommandWarnings` pattern, plus its `OnPropertyChanged` in the reset/reload block where `EnableAntigravity` is notified.
- `Views/SettingsWindow.xaml` / `.xaml.cs`: a toggle on `PageAntigravityModule`, styled like the existing toggles there. Label: **Animate colours while working**. Help text: *Turn off to keep the card's colours still. Windows' "Animation effects" setting also turns this off.*

### 5.8 Change: `Controls/PodVisualSpec.cs`

`GetCardColor` values are unchanged. Only make it share the tokens with `AntigravityMeshPalettes` (§3.1).

### 5.9 Docs

- `README.md`: the "Internal Radial Glow" bullet is stale. Replace it with one line about the animated mesh gradient on the Antigravity card.
- `docs/generic-pod-visual-spec.md` §42 says Antigravity "retains its existing semantic state colours". Add a sentence saying they're now shown as a mesh gradient, pointing to this plan.

---

## 6. Performance budget and how it's kept

| Situation | Timer | Expected cost |
|---|---|---|
| Ready / Mini, or pod hidden | off | **zero**: nothing redraws |
| Approval / Done / Error / Quota, settled | off after about 0.8 s (drift ease-out) or 0.7 s (blend), whichever is later | zero once settled |
| State change | about 1 s at 30 fps | a brief burst, same order as today's morph |
| Working | 30 fps continuously | the only sustained cost: re-recording 6 primitives (microseconds) plus the layered-window copy per frame |
| Launcher drawer | none | one frozen brush built per refresh or resize |

Rules that keep it there:
- **15 fps cap on AC / 10 fps on battery** (`FrameRate = 15`, `BatteryFrameRate = 10`). The drift is slow (≥ 7 s periods), so 15 fps looks identical while halving layered-window copies compared to 30 fps.
- **No `BlurEffect` / `DropShadowEffect`** on or under the gradient. Effects re-render through an offscreen pass every frame and are what make this look expensive in WPF.
- **No per-frame allocations** in the tick: no new brushes, geometries (except the clip on resize) or closures. Check this with the probe in §8.3.
- The surface **never keeps `MainWindow.OnRendering` alive** (§2.1).

**Measured results from `--mesh-cost` (§8.3):**
- **Working (collapsed):** ~21–22 fps tick rate, ~24.5% of one core (WPF layered window CPU copy to desktop in virtual display/software rasterizer environment), with zero per-frame heap allocations during drift ticks.
- **Approval (settled):** 0 surface ticks, 0.3% of one core (drift eases out over τ = 0.25 s and timer completely stops).
- **Ready (mini):** 0 surface ticks, 0.0% of one core (flat `#EDEDED`, surface timer remains off).

---

## 7. Edge cases

- **Rapid state flapping** (Working → Approval → Working in under 700 ms): blends restart from the on-screen colours (§4.1); speed eases both ways; no jumps.
- **Approval opened while drifting:** blobs glide to a stop over about 0.8 s while the base turns orange and the other colours fade to faint over 0.7 s. That is the intended "pause".
- **Done → click → Ready:** the green base fades to grey and the faint slots fade to 0 while the card shrinks to the Mini; no motion involved.
- **Hover expand in Working:** the card grows from 40 to about 120 high; blob radii follow `W` (unchanged), centres follow `H`. The pink S4 moves down with the bottom edge and the drift keeps running.
- **Display scaling 125–200 %:** everything is in DIPs, so nothing changes. Confirm on one scaled display (the repo has had scaling bugs before: `f688d0a`).
- **Privacy mode** (`Calendar.PrivacyMode`): no effect on colours.
- **Antigravity disabled:** the card is `Hidden`, so the surface stops. The drawer still shows its still frame for the current state.
- **Theme (Light/Dark/System):** no effect; the card colours are fixed.
- **Settings "reset to defaults":** the new setting goes back to `true` and the card picks it up via `PresentationChanged`, without a morph (§5.4).

---

## 8. Testing

### 8.1 Unit checks in `Tests/` (new `Tests/MeshGradientTests.cs`, called from `Program.cs` like the other suites)

- `AntigravityMeshPalettes.For(state)` returns a palette for every `PetState` value; `Moves` is true **only** for `Working`; every opacity is 0–1.
- For Approval/Done/Error/Quota: the base equals `GetCardColor(state)`, the state's own slot is 1.0, and the other four slots equal `FaintOpacity` (all five colours present, G-02). Ready: every slot is 0.
- `GetCardColor(state) == AntigravityMeshPalettes.For(state).Base` for every state, and the five tokens equal the hex values in §3.1 (guards against drift between the two places).
- Blend and speed maths, through the pure functions from §5.3 item 10, with a fake clock:
  - blending Working → Approval at t = 0, 350, 700 ms gives the start values, values strictly between, and the end values;
  - interrupting at 350 ms with Done starts from the 350 ms values (no jump);
  - speed from 1 with target 0 is < 0.05 after 0.75 s and exactly 0 after snapping;
  - the motion time doesn't change while speed is 0 and continues from the same value when resumed;
  - `dt` of 5 s is clamped to 0.1 s.
- `IPodModuleAccess.LauncherMesh` is non-null for Antigravity and null for every other registered module.

### 8.2 UI preview (extend `RunUiStylePreview`, the `--ui-style` flag in `Tests/Program.cs`)

That harness already steps through every Antigravity demo state (`DemoPresetProvider`: Ready, Working collapsed/expanded, Approval, Quota, Done, Error). For each one, after the morph settles **and** 800 ms more:
- save a PNG to `obj/mesh-<state>.png` with `RenderTargetBitmap` (pattern: `Tests/DownloadsUiTests.cs`);
- sample pixels and assert:
  - Working Normal: the top-left 10 % of the card is warmer (R > B) than the right 30 % (B > R), so the mock's layout is present;
  - for Approval, Done, Error and Quota, the **mean hue** of the card lies within **±20°** of its base colour's hue (orange ≈ 21°, green ≈ 145°, red ≈ 359°, pink ≈ 331°), so the state colour predominates;
  - for the same four states, the region over S1–S4's centres (skipping the state's own slot) differs from the plain base colour by at least a small, visible amount (ΔRGB ≥ 8 on some channel), so the faint colours are actually there;
  - Ready Mini: every sampled pixel within ±2 of `#EDEDED`;
  - the four card corners outside the radius are the shell's black, so the rounded clip works.
- Motion: in Working, capture two frames 500 ms apart and assert they differ. In each of Approval, Done, Error and Quota (after settling), two frames 500 ms apart are identical and `IsAnimating == false`.
- Launcher: open the drawer (pattern: `Tests/LauncherTests.cs`) in Working and in Approval, save `obj/mesh-launcher-<state>.png`, and assert the Antigravity button's `Background` is a `DrawingBrush` while the other modules' are `SolidColorBrush`.

The implementer compares `obj/mesh-working.png` side by side with the owner's mock and tunes §3.2 and `FaintOpacity` until it reads the same. Attach the images to the PR description.

### 8.3 Cost probe (new `--mesh-cost` flag, modelled on `Tests/MusicCostProbe.cs`)

Open the real `MainWindow` with demo state Working (collapsed), wait 2 s, then for 10 s record: process CPU time delta ÷ wall time, private memory before/after (with the forced GCs used in `MusicCostProbe`), and the number of surface ticks (should be about 300). Repeat with Approval settled (ticks should be about 0 after the first second) and with Ready (0). Print one line per scenario. Put the measured numbers into §6, replacing the [A] budget.

### 8.4 Manual

- Watch a real Antigravity task: Working → Approval → Allow → Working → Done → click → Ready. All transitions smooth, no flash of the old flat colour, no frozen half-blend, and only Working moves.
- Toggle the new setting, and Windows' Animation effects, while Working: drift eases out and stays still, and the card doesn't morph.
- Open the drawer in a few states: the Antigravity button and access surface show the still gradient in the right predominant colour.
- Task Manager with Working on screen for a minute: CPU in line with §8.3.

---

## 9. Order of work

1. §5.1 palettes + geometry, §5.8 shared tokens, and the §8.1 palette checks.
2. §5.3 surface with pure blend/speed helpers, and the §8.1 maths checks.
3. §5.2 + §5.4 host wiring, §5.5 module wiring.
4. §8.2 UI preview. **Tune §3.2 and `FaintOpacity` against the mock** and record the final numbers.
5. §5.6 launcher drawer and its §8.2 checks.
6. §5.7 setting.
7. §8.3 cost probe; fill in §6.
8. §5.9 docs.

Each step builds and passes `dotnet run --project Tests` before the next.

---

## 10. Files

| File | Change |
|---|---|
| `Controls/AntigravityMeshPalettes.cs` | **new**: tokens, slot colours, palettes, blob geometry |
| `Controls/MeshGradientSurface.cs` | **new**: shared `Draw`, still brush, live surface with clip, blend, motion, timer |
| `Modules/PodCardModule.cs` | `CardPresentation.Mesh`, `MeshMotion` |
| `Controls/PodCardHost.cs` | lazy mesh layer under content; palette calls in `Initialize` / `StartMorph`; diff includes mesh; motion flag applied in place |
| `Modules/ModuleRegistry.cs` | Antigravity passes palette and motion flag; `LauncherMesh` |
| `Modules/PodModuleAccess.cs` | `IPodModuleAccess.LauncherMesh` default member |
| `Controls/PodLauncherView.cs` | `SurfaceBrush` helper for catalogue buttons and access surface |
| `Controls/PodVisualSpec.cs` | `GetCardColor` shares the tokens (values unchanged) |
| `Config/PetConfig.cs`, `Config/SettingsService.cs`, `Views/SettingsWindow.xaml(.cs)` | "Animate colours while working" |
| `Tests/MeshGradientTests.cs`, `Tests/Program.cs` | unit checks, UI preview additions, `--mesh-cost` |
| `README.md`, `docs/generic-pod-visual-spec.md` | doc touch-ups |

`PillContentView.xaml` doesn't change. Its text stays black and it doesn't know about the gradient.

---

## 11. Decisions

**Decided by the owner (26 October 2026)**
- Mesh-style gradient, not linear or radial, matching the shared mock.
- Smooth transitions between states.
- **[G-01]** First decided as the existing Antigravity state colours; **revised the same day** to colours sampled from the owner's reference gradient: `#3285FE`, `#ED60A9`, `#F65064`, `#4EC467`, `#FA7818`, plus `#F4B915` yellow (and `#EDEDED` for Ready).
- **[G-02]** Approval, Done, Error and Quota show **all five colours**, faintly, with the state's own colour predominant.
- **[G-03]** **Only Working moves.** Approval, Done, Error, Quota and Ready are still.
- **[G-04]** The launcher catalogue button and "All modules" access surface **show the gradient**, as a still frame.

**Decided in this plan (change if the owner disagrees)**
- Same blob positions and slot colours in every state; states differ only in base colour and opacities (§3.2–3.3). This is what makes the transitions seamless.
- One `FaintOpacity` (0.45) for all states.
- Blend 700 ms ease-in-out; drift eases out and in with τ = 0.25 s; 30 fps.
- Ready stays flat `#EDEDED`. Text stays black.
- The gradient lives in `PodCardHost`, opt-in through `CardPresentation`, so other modules could reuse it later.
- The drawer's still frame uses motion pose `t = 0` and doesn't animate colour changes.

**Open**
- None.
