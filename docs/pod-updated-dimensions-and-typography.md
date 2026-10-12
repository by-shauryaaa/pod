# Updated pod dimensions and typography

Captured from the live Figma file on 2026-10-09 (Asia/Calcutta).

Source: [pod — Page 1](https://www.figma.com/design/GTSaKhVhfxYjiBsqa5yL9Q/pod?node-id=45-166).

This is a fresh reference for the visible colored designs. It supersedes the measured dimensions and font sizes in `pod-ui-overhaul-plan.md`; it does not replace that plan's content-preservation requirements. All measurements are Figma pixels. Positions below are relative to the immediate parent unless stated otherwise. No Figma or application changes were made.

## Latest revision

- Idle collapsed shell is now 46 × 46, with a 40 × 40 inner card.
- All inspected app icons are now 22 × 22, including idle and approval.
- Resting text blocks now start at x=36 and are 196 wide; expanded project/chat stacks start at x=28 within the header and are also 196 wide.
- Quota hover card height increased from 70 to 72; its visible footprint is now 246 × 75.
- Font sizes, weights, tracking, and line-height settings are unchanged from the preceding document revision, as verified against the live file.
- The 46 px resting / 42 px expanded shell-height discrepancy remains in the file.

## Cumulative changes from the original implementation plan

- Standard shell width: 206 → 246; card width: 200 → 240.
- Resting wide shell height: 42 → 46; resting card height: 36 → 40.
- Working hover card: 200 × 87 → 240 × 105.
- Quota hover card: 200 × 64 → 240 × 72.
- Short-command approval card: 200 × 92 → 240 × 106.
- Multiline approval card: 200 × 119 → 240 × 141.
- Supporting/project/chat text: 8 → 10; titles: 10 → 12; commands: 6 → 8; buttons: 8 → 10.
- Approval buttons: approximately 58.667 × 18 → 72 × 21; corner radius: 10 → 12.
- Idle collapsed: 42 × 42 → 46 × 46 outside; 36 × 36 → 40 × 40 inside.

## Exact state dimensions

| State | Figma node | Black shell | Inner card | Visible footprint |
|---|---|---|---|---|
| Ideal | 55:442 | 46 × 46 | 40 × 40 | 46 × 46 |
| Ideal - Hover | 55:445 | 246 × 46 | 240 × 40 | 246 × 46 |
| Working | 55:451 | 246 × 46 | 240 × 40 | 246 × 46 |
| Working - Hover | 55:459 | 246 × 42 | 240 × 105 | 246 × 108 |
| Approval — multiline/truncated | 55:488 | 246 × 42 | 240 × 141 | 246 × 144 |
| Approval — short command | 55:571 | 246 × 42 | 240 × 106 | 246 × 109 |
| Model quota - Hover | 55:505 | 246 × 42 | 240 × 72 | 246 × 75 |
| Model quota | 55:516 | 246 × 46 | 240 × 40 | 246 × 46 |
| Error | 55:523 | 246 × 46 | 240 × 40 | 246 × 46 |
| Success | 55:531 | 246 × 46 | 240 × 40 | 246 × 46 |

Visible footprint is the union of the shell and overflowing card, without shadow. Every card starts at (3,3) inside its shell.

### Fixed-shell discrepancy

The live file has **246 × 46 resting shells** but **246 × 42 shells for Working hover, Quota hover, and both Approval examples**. This is recorded literally, not silently normalized. It conflicts with the earlier instruction that the black shell stays unchanged during hover. Before implementation, reconcile the 4 px difference; retaining 46 px across the corresponding resting/expanded states would preserve that behavior, but is a recommendation rather than a Figma measurement.

### Error hover and success hover

No separate visible frames exist for these states. Per the earlier user instruction, derive their expanded card geometry from Working hover: **240 × 105**, top inset 3, radii 8/8/16/16. Preserve their own error/success content. Their shell height is subject to the same fixed-shell discrepancy above; do not describe a derived value as independently measured.

Approval remains always expanded. Expanded example heights may grow to preserve existing production content; they are not instructions to remove fields or change the displayed data.

## Shared geometry

- Black shell radii: 10 on all corners; padding: 3 on all sides.
- Resting card radii: 8 on all corners.
- Expanded card radii, clockwise from top-left: 8, 8, 16, 16.
- Resting card padding (top/right/bottom/left): 5 / 8 / 5 / 8.
- Expanded card padding: 5 / 8 / 8 / 8.
- All inspected app icons: 22 × 22. Idle collapsed icon starts at (9,9) inside its 40 × 40 card.
- Header icon/text gap: 6; expanded section gap: 4.
- Standard resting text block: 196 × 30 at (36,5); standard resting icon at (8,9).
- Idle hover text block: 196 × 30 at (36,5); its 22 × 22 icon starts at (8,9).
- Working/error/success resting first text row: 196 × 13; project/chat gap 4; second row begins at y=14 and is 16 tall. The project occupies 35 px; chat starts at x=39 and has 157 px available.

## Expanded body layout

### Working hover

- Header: 224 × 26 at (8,5).
- Icon: 22 × 22 at (0,2) within header.
- Project/chat stack: 196 × 26 at (28,0); each line is 13 tall.
- Title: 224 × 16 at (8,35) in the card.
- Activity list: 224 × 42 at (8,55); three measured 14 px rows.
- Card bottom padding: 8; total card height: 105.

### Quota hover

- Header: 224 × 22 at (8,5), with 22 × 22 icon at (0,0) within header.
- Action text block: 196 × 13 at (28,4.5) within header.
- Main title: 224 × 16 at (8,31).
- Refresh row: 224 × 13 at (8,51).
- Card bottom padding: 8; total card height: 72.

### Approval (both examples)

- Header: 224 × 26 at (8,5); same icon/project/chat structure as Working hover.
- Title: 224 × 16 at (8,35).
- Command container starts at (8,55), width 224, padding 4, radius 8.
- Short command: container 224 × 18; text 216 × 10 at (4,4).
- Multiline command: container 224 × 53; text 216 × 45 at (4,4).
- Short-command action row: 224 × 21 at (8,77).
- Multiline action row: 224 × 21 at (8,112).
- Each of three buttons: 72 × 21, radius 12, padding top/right/bottom/left 4/10/4/10.
- Button x positions within row: 0, 76, 152; gap 4.
- Button text bounds: 52 × 13 at (10,4).

Both approval frames are currently named `Approval - Truncated` in Figma. Node 55:571 is the short-command example; node 55:488 is the multiline example.

## Typography measured in Figma

| Role | Family/style in file | Size | Letter spacing | Measured text height |
|---|---|---|---|---|
| Project (working/error/success/approval) | Geist Bold | 10 | −2% | 13 |
| Chat name | Geist Medium | 10 | −2% | 13 |
| Main title / summary | Geist SemiBold | 12 | −2% | 16 |
| Idle hover project | Geist SemiBold | 10 | −2% | 13 |
| Idle hover summary | Geist SemiBold | 12 | −2% | 16 |
| Quota action / refresh | Geist Medium | 10 | −2% | 13 |
| Working history | General Sans Medium | 10 | 0% | 14 per row |
| Short approval command | Geist Mono Medium | 8 | 0% | 10 |
| Multiline approval command | Azeret Mono Medium | 8 | 0% | 45 for the preview block |
| Approval button labels | Geist SemiBold | 10 | 0% | 13 |

All inspected text nodes use **Auto line height**. Measured text-box heights above are observations, not explicit fixed line-height settings. Geist weights are Medium 500, SemiBold 600, Bold 700. −2% tracking corresponds to −0.2 px at size 10 and −0.24 px at size 12.

### Font-family exceptions

The file still uses General Sans on the three working-history lines and Azeret Mono in the multiline approval command. The earlier implementation direction specifies Geist and Geist Mono. Preserve the newly measured sizes, but migrate those residual families to Geist Medium and Geist Mono Medium when implementing; remeasure their height after substitution. This document distinguishes current file values from that intended implementation choice.

## Application guidance

- Treat the new width, sizes, spacing, and radii as the latest measurement reference.
- Preserve the existing pod's text, lists, notices, badges, approval eligibility, and actions; example text is not a content specification.
- Keep the black shell and expanding card as separate visual elements, with hit testing extending to the visible card below the shell.
- At 100% scale, map Figma measurements to WPF device-independent units; account for OS DPI without adding an arbitrary scale factor.
- This update records dimensions and typography only. It does not re-verify or change the previously documented palette.

