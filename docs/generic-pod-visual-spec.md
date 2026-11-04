# Shared generic pod dimensions

Captured from the **pod** page on 13 October 2026 through the read-only `figma-mcp-free` local-plugin/MCP bridge. Source: [pod design](https://www.figma.com/design/GTSaKhVhfxYjiBsqa5yL9Q/pod?node-id=119-108). Figma was not modified.

This is the current shared geometry for Antigravity and future modules. It supersedes the older 240-wide Antigravity geometry references. The Calendar planning documents are historical proposals and were left unchanged while that work is set aside.

## Width rule confirmed by the user

**S = 100, M = 150, L = 200 DIP inner-card width**, in both normal and expanded states. Width is a module preset, never calculated from text/content. Antigravity selects L, so its normal and expanded cards are always 200 wide. The idle Mini is a separate 40-wide card.

The captured `Expanded M` frame is actually 172 wide inside a 178-wide shell. The user explicitly corrected that inconsistency: an M implementation must be 150 wide; Antigravity's L implementation is 200 wide. Expansion changes height and content, not the module's selected width. Existing idle-to-normal animations may interpolate width while transitioning between the Mini and selected preset; settled normal/expanded states use only the three presets.

## Implemented expanded sizes

**Antigravity Expanded L = 200 × (measured content height + 5 top padding + 8 bottom padding).** Its shell is always 206 × 46, with the card inset 3. Expanded S/M/L widths are 100/150/200 respectively, exactly matching their normal widths. None uses 172 or 178 as a target width.

## Raw Figma measurements (not all implementation targets)

| Frame / node | Shell | Inner card | Visible footprint |
|---|---|---|---|
| Mini / 119:109 | 46 × 46 | 40 × 40 | 46 × 46 |
| Normal S / 119:128 | 106 × 46 | 100 × 40 | 106 × 46 |
| Normal M / 119:145 | 156 × 46 | 150 × 40 | 156 × 46 |
| Normal L / 119:153 | 206 × 46 | 200 × 40 | 206 × 46 |
| Expanded M / 119:183 — inconsistent source only, NOT USED | 178 × 46 | 172 × 186 | 178 × 189 |

Expanded example height 186 follows its sample content; it is not a minimum height for every module/state. The shell remains 46 high with card at (3,3), overflowing below it. Live implementation measures each expanded content view, including optional approval notices, command previews and actions.

## Shared tokens

- Shell: black, radius **23**, padding/inset **3** on all sides, no visible stroke or shadow. Its width is selected card width + 6.
- Card: radius **20 on every corner** in Mini, normal and expanded states. There is no former 8/8/16/16 expansion shape.
- Normal padding: left/right 8, top/bottom 5. Expanded: left/right 8, top 5, bottom 8.
- Module icon: **24 × 24**; normal icon at card (8,8), Mini icon centred at (8,8). Normal text starts at x=40, leaving widths 52/102/152 for S/M/L.
- Header icon-to-text gap: **8**. Compact text stack: 13-high subtitle row, 1 gap, 16-high title. Two subtitles on one row have 4 gap; first semibold, second medium. Expanded header is 26 high with the two 13-high subtitle lines stacked with no gap; icon y=1 within header.
- Expanded top-level section gap: **6**. Body rows: Geist Medium 10, nominal line height 13, up to two lines in the generic reference; row icon slot 12 and icon/text gap 4 where a module supplies an icon. Detail lists use 6 gaps between items.
- Main title: Geist SemiBold 12, nominal 16-high line, ending ellipsis. Subtitle 1: Geist SemiBold 10; subtitle 2/body: Geist Medium 10. Figma tracking is −2% (−0.2/−0.24 px); existing WPF TextBlock rendering has no native tracking property, so the existing font shaping remains while explicit line metrics and geometry are updated.
- Description/command box: black at 20%, radius 8, padding 4. Monospaced example text uses Geist Mono Medium 8, zero tracking, approximately 10-high lines, maximum five in the source. Antigravity retains its existing four-line safe preview and More action; preview width now follows its actual card width.
- Actions: **24 high**, radius 12, gap 4. Primary black/white text, padding 10 horizontal/4 vertical. Secondary transparent with inside black stroke 1, padding 9 horizontal/3 vertical; the border adds the remaining inset. Labels Geist SemiBold 10, centred, zero tracking.
- Paired actions divide the available body equally. On Antigravity L: body 184, buttons **90 × 24** separated by 4. On M: body 134, buttons 65 × 24; on S: body 84, buttons 40 × 24 (modules must choose short labels that fit).

The generic source's sample cyan is approximately #9FEEFF (normalized RGB 0.6233972311, 0.9350685477, 1). This update concerns shared dimensions/style; Antigravity retains its existing semantic state colours and its own icon/content, presented as an animated multi-color mesh gradient (drifting when Working, still when settled in Approval, Done, Error, Quota, or Ready; see `docs/antigravity-mesh-gradient-plan.md`). The `variable_add` glyph and placeholder copy in the generic frame are module slots, not replacements for Antigravity's identity or permission information.

## Implementation entry points

- `Controls/PodVisualSpec.cs`: `NormalPodSize`, fixed widths, shell/card corners, shared padding, icon, spacing, font metrics and button dimensions. Invalid presets are rejected.
- `Modules/ModuleRegistry.cs`: `IModule.NormalSize` defaults to L; Antigravity explicitly selects L. Future modules choose S/M/L and reuse the shared tokens.
- `App.xaml`: `PodSubtitleStyle`, `PodBodyTextStyle`, `PodTitleStyle`, `PodDetailBoxStyle`, `PodDetailsListStyle`, `PodPrimaryButtonStyle`, `PodSecondaryButtonStyle`.
- `Controls/PillContentView.xaml`: Antigravity presentation uses the shared geometry/styles. Compact subtitle columns trim within the available width. More/queue context sits above equal-width Allow/Deny actions, avoiding the former three-action overflow at the narrower width. Approval eligibility, command warnings and action targets are preserved.
- `MainWindow.xaml` / `.xaml.cs`: fixed capsule shell, 3 inset, existing 180/300 ms hover delays and 300 ms morph; content height measured before animation, with enough transparent host height to keep expanded actions inside the window.

No Calendar module or data/sync behaviour is implemented by this update.
