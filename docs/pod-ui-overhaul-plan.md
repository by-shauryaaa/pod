# Pod UI overhaul implementation plan

Status: implementation plan only; application changes have not started.

Source: https://www.figma.com/design/GTSaKhVhfxYjiBsqa5yL9Q/pod?node-id=45-166
Inspected Page 1, visible colored states. Existing hidden designs are not the target.

## 1. Scope and invariants

Rebuild the WPF presentation around a fixed black shell and an independently expanding colored card. Use the exact visible Figma palette and Geist/Geist Mono. Error and success expand using the working layout; approval is always expanded.

Preserve all current strings, bindings, conditional visibility, feed ordering/limits, summaries, changed-file data, error details, quota information, approval badges/notices, command preview, and actions. The Figma strings are examples, not replacements for live data. Preserve native approval routing, eligibility, submission handling, state priority, timers, hooks, IPC, notifications, dragging, placement persistence, and foregrounding behavior.

The checkout contains extensive existing edits. Implement on top of that work without resetting or overwriting it. No deployment or installer work is required for this UI overhaul.

## 2. Verified dimensions

Use Figma pixels as WPF device-independent units at 100% scaling. Do not apply an arbitrary enlargement. OS DPI scaling remains responsible for physical pixels.

- Idle/Ready collapsed: shell 42 × 42; inner card 36 × 36. Figma node 55:442.
- Idle/Ready hover: shell 206 × 42; inner card 200 × 36. Node 55:445. This state expands horizontally.
- Working collapsed: shell 206 × 42; card 200 × 36. Node 55:451.
- Working hover: shell 206 × 42; card 200 × 87. Node 55:459. Total visible height is 90, including the card's 3-unit top offset.
- Error collapsed: shell 206 × 42; card 200 × 36. Node 55:523.
- Error hover: shell 206 × 42; card width 200 and baseline height 87, measured upward as required for existing error fields. Derived from the user's instruction, not a separate Figma frame.
- Success collapsed: shell 206 × 42; card 200 × 36. Node 55:531.
- Success hover: shell 206 × 42; card width 200 and baseline height 87, measured upward as required for existing summary/files. Derived from the user's instruction.
- Quota collapsed: shell 206 × 42; card 200 × 36. Node 55:516.
- Quota hover: shell 206 × 42; card 200 × 64 in the example. Node 55:505. Total visible height 67.
- Approval, short command: shell 206 × 42; card 200 × 92 in the example. Node 55:571. Total visible height 95.
- Approval, multiline/truncated: shell 206 × 42; card 200 × 119 in the example. Node 55:488. Total visible height 122.

For expanded states, use max(reference height, measured existing content height). Preserve the fixed card width. This is necessary because production currently displays fields absent from the compact Figma examples. A long command, warning, queue badge, or changed-file list must never disappear just to meet an example height. Measure at the final available width before animating. If content exceeds available monitor height, use a bounded detail scroll region and keep approval actions visible; do not clip the whole window.

## 3. Geometry and layout tokens

- Shell: solid black, corner radius 10, height 42.
- Inner card: left/top inset 3; resting radius 8 on every corner.
- Expanded card radii: top-left/top-right 8; bottom-left/bottom-right 16.
- Resting card padding: top/bottom 5, left/right 8. Expanded padding: top 5, right 8, bottom 8, left 8.
- App mark: 20 × 20, black vector. Export the actual Figma vector; do not approximate it with text or a hand-drawn path.
- Icon/header gap: 6. Resting text column: 158 wide, starting at x=34 within the card.
- Expanded header: 184 × 20, starting at (8,5). Stack project and chat in the header; title starts at (8,29).
- Expanded section gap: 4; full-width title/detail area: 184.
- Working example detail begins at y=46 and uses three 11-unit rows.
- Approval command well: width 184, padding 4, radius 8, height 16 for the one-line example and 43 for the multiline example.
- Approval action row: width 184, height 18, gap 4. Three-button reference widths are 58.667 each with radius 10. Use equal star columns to avoid rounding accumulation. Where the existing UI has two actions or notices, retain those conditions and distribute available space accordingly.

## 4. Palette

- Shell, text, and app mark: #000000.
- Idle/Ready card: #EDEDED.
- Working card: #98C7F3.
- Quota card: #F393C1.
- Error card: #F35A5D.
- Success card: #2DC66B.
- Approval card: #F38040.
- Command well: white at 50% opacity over approval orange.
- Secondary buttons: white background, black text.
- Allow button: black background, white text.

Replace the radial glow and working color pulse with the solid surfaces. Retain state information through these backgrounds and existing text. Add restrained pressed/hover/disabled treatments without replacing the base palette. Preserve any existing warning content with legible styling.

## 5. Typography

Bundle licensed static font files for Geist Medium (500), SemiBold (600), Bold (700), and Geist Mono Medium (500), plus license notices. Verify actual embedded family/style names and WPF resource resolution; do not rely on fonts installed on the development machine. The current project embeds Assets/Fonts/*.ttf and *.otf, but currently uses General Sans and Azeret Mono.

- Project: Geist Bold, 8.
- Chat name and supporting text: Geist Medium, 8.
- Current title/summary: Geist SemiBold, 10.
- Buttons: Geist SemiBold, 8.
- Command/code preview: Geist Mono Medium, 6.
- Idle hover project: Geist SemiBold, 8; summary: Geist SemiBold, 10.

The Figma file still contains General Sans on working history and Azeret Mono on the multiline command. Apply the user's explicit Geist/Geist Mono direction to both. Figma line heights are auto; verify measured WPF line boxes against the 10/11/13-unit examples. Do not scale text with a Viewbox. Preserve full underlying values and existing wrapping/truncation behavior while adapting layout to the narrower width.

## 6. State content mapping

- Ready collapsed: preserve the existing Ready label in the compact 36-unit card. Figma's icon-only idle is a known visual exception because removing Ready conflicts with the content-preservation requirement. Ready hover retains Ready, ReadySummary, and existing project/chat fields; allow measured height if these cannot fit the 36-unit example. Keep the existing no-previous-task hover rule.
- Working: move project/chat above the existing Title; show the same RecentSteps and empty-feed fallback beneath on hover. Keep newest-first ordering and the configured 1–4 entry limit.
- Success: use the working-style header, title, and lower detail area with the green surface. Preserve DoneSummary, ChangedFiles, per-file DiffStats, and DoneMoreFilesText. Do not substitute working feed rows.
- Error: use the same layout with the coral surface. Preserve the existing title, ErrorCommandInfo, and ErrorMessageLines with their current content limits.
- Quota: use the pink surface and retain title, QuotaSubtitle, QuotaRefreshText, QuotaActionText, and project/chat information. The Figma sample's 64-unit card is the minimum reference, not permission to remove these fields.
- Approval: show the orange expanded layout immediately and keep it expanded when the pointer leaves. Preserve Title, DisplayDetail, project information, queue badge, hidden-lines indicator, warning chip, Show full action, waiting notice, conditional Deny/Allow buttons, and CanAnswerApproval. Style Show full like the Figma secondary action but retain its label and existing visibility/action; do not introduce a new More workflow.

Keep ApplySnapshot's data projection and all action handlers intact wherever possible. Add presentation properties only when needed. The 52-character wrapping heuristic in ApplyApprovalDetailTruncation needs review against Geist Mono at the new width: replace fixed character estimation with font-aware measurement only if necessary, preserving the four-line preview policy, omitted-line information, full command, and warning detection.

## 7. WPF implementation sequence

1. Add centralized palette, font, spacing, and geometry resources. Add a small PodVisualSpec/state mapping for shell size, card width/reference height, radii, and surface color. Keep it independent of business-state transitions.
2. Restructure MainWindow.xaml into a top-anchored host containing a black shell and a foreground colored card as sibling layers. Position the card at (3,3). Keep the host unclipped; clip content to the card's own rounded geometry. Keep LayerA/LayerB inside the foreground card for content crossfades. Remove shell glow resources and the current heavy shadow to match the flat Figma presentation.
3. Refactor PillContentView.xaml into shared header styling plus state-specific body templates. Apply the exact tokens, black foregrounds, app mark, and Geist families. Reorder existing fields without replacing their values. Preserve named approval controls needed by code/tests.
4. Replace GetTargetSpecs' single width/height tuple with separate shell/card specifications and measured body height. Current widths are 100/250/312/457; replace them with 42/206 shell widths and 36/200 card widths as appropriate.
5. Update the morph engine to animate card height and lower radii independently. Preserve the current 300 ms ease-out cubic and 180 ms open/300 ms close delays initially. On active-state hover, shell size and position remain unchanged. Ready-to-wide transitions may animate shell/card width around the existing center anchor. Interrupt/reverse from the currently rendered geometry without jumps. Size changes from incoming data should animate without restarting unchanged content.
6. Update hover, native hit testing, drag capture, and context-menu ownership for the two surfaces. WM_NCHITTEST currently tests only PillBorder: test the union of the actual rounded shell and card at the current animated dimensions. Points on the expanded card must receive input; transparent corners/outside areas must pass through. Moving across the shell/card boundary must not start collapse. Buttons must not initiate dragging or bubble into pod foregrounding behavior.
7. Preserve placement anchor and monitor behavior. Account for full card extents in window backing size and work-area calculations. Resize the transparent backing window only as needed, keeping the shell's screen position stable. Verify DPI conversion and avoid an invisible rectangular input blocker.
8. Adapt the existing preview harness to inspect the new shell/card rather than removed GlowStopInner/PillGlowBrush resources. Preserve its detached monitor/hook lifecycle so visual tests remain isolated.

## 8. Expected files

- MainWindow.xaml: shell/card hierarchy, clipping, interaction host, flat appearance.
- MainWindow.xaml.cs: geometry measurement, independent animations, hit regions and placement.
- Controls/PillContentView.xaml: all state presentation and approval styling.
- Controls/PillContentView.xaml.cs: presentation-only properties and any width-aware command formatting; preserve snapshot fields and response actions.
- App.xaml: Geist resources and scoped pod/button styles; avoid unrelated context-menu redesign.
- Controls/PodVisualSpec.cs (new): testable state-to-geometry mapping.
- Controls/StateGlowStyle.cs: retire after removing all references, including test references.
- Assets/Fonts and a vector resource: bundled Geist families, licenses, exported mark.
- Tests/Program.cs: replace glow assertions and extend geometry/content/render checks.

State/PetStateManager.cs, Models, Native approval transport/monitoring, Hook, IPC, and notification logic should require no functional changes.

## 9. Verification and acceptance

Build with dotnet build AgyPet.csproj. Run the existing non-live regression executable with dotnet run --project Tests/ApprovalTests.csproj. Run the updated isolated preview using dotnet run --project Tests/ApprovalTests.csproj -- --ui-style. Do not use --ui-probe as a visual smoke check: it actually answers a live approval.

Add focused assertions for fixed shell height on hover, card overflow dimensions, asymmetric radii, approval forced expansion, and hit-region union/transparent corners. Assert the same snapshot strings, lists, badge visibility, and action eligibility before/after presentation changes. Update obsolete glow-specific checks rather than retaining dead resources just for tests.

Render every resting/expanded state with representative current app data. Also render exact Figma-sized fixtures for visual geometry comparison. Cover empty/max feed, missing/long project/chat names, maximum visible changed files and overflow summary, multiline error, quota text, short/multiline approval commands, queue/warning/truncation badges, notify-only approval, and disabled/submitting actions.

Manually verify entering the lower card, leaving/re-entering during collapse, rapid state switches, approval arrival while hovered, context menus, dragging, monitor edges, and 100/125/150/200% DPI. Use screenshots to compare layout/colors/radii and verify real bundled fonts. Confirm no content disappears, no button overlaps, no outer-shell vertical movement occurs on hover, and no transparent region blocks other apps.

Definition of done: exact Figma palette and base geometry, Geist/Geist Mono throughout pod content, independent downward card expansion, shared working/error/success layout behavior, permanently expanded approval, preserved existing content/actions, passing build/regressions, and verified state screenshots. Implementation may exceed example card heights only to accommodate the retained production content described above.
