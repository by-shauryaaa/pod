# Calendar design specification

Measured 13 October 2026, Asia/Calcutta. Design-only handoff; no application code or Figma nodes changed.

Source: [pod / calendar page](https://www.figma.com/design/GTSaKhVhfxYjiBsqa5yL9Q/pod?node-id=80-611). Repo reference: commit `0c2a295`, working tree inspected before authoring. Companion: [calendar-design-plan.md](calendar-design-plan.md).

## Evidence and interpretation

**Measured** means read from the four live Figma frame trees and visually checked with screenshots. **Existing** means observed in the repo. **Proposed** means a design recommendation, never a measurement or an approved change. Proposed choices are identified by `Dxx — APPROVAL REQUIRED` in the companion plan. No new frames were created.

Dimensions below are Figma pixels; coordinates are relative to the stated parent. At 100% Windows scale, the proposed implementation maps them to WPF device-independent units (DIPs), subject to D01. Padding order is top/right/bottom/left. Corner order is top-left/top-right/bottom-right/bottom-left. A frame's height is distinct from the union of its visible overflowing children.

All measured paints are solid sRGB. Unless explicitly stated, opacity is 1, nodes are visible, and there are no effects or shadows. Every visible measured text uses black except the white Join label. None of these Calendar nodes use local style references or bound variables; file inspection returned no local variables, paint styles or text styles. No Calendar prototype reactions encode interactions or timings. Typography and behaviour must therefore not be inferred from prototype playback.

The current request supersedes conflicting product decisions in [calendar-module-implementation-plan.md](calendar-module-implementation-plan.md), including Google-first sources, provider-reminder timing, optional duration visibility and background-click behaviour. That older file remains unchanged and is not the specification for this work.

## 1. Frame dimensions and shell

| Frame | Node | Canvas origin | Shell W × H | Card W × H at (3,3) | Visible union W × H |
|---|---|---|---|---|---|
| Upcoming | 80:612 | −211, 0 | 206 × 46 | 200 × 40 | 206 × 46 |
| Now | 95:864 | 10, 0 | 206 × 45 | 200 × 39 | 206 × 45 |
| Now - Hover | 82:685 | 10, 69 | 206 × 46 | 200 × 148 | 206 × 151 |
| Now - Meeting | 95:907 | 231, 0 | 206 × 46 | 200 × 135 | 206 × 138 |

Every shell: black `#000000`, radius 10, horizontal auto-layout, 3 padding on all sides, configured item gap 3 (only one child), top/leading alignment. Shells do not clip overflowing content. The expanded card extends below the fixed shell; do not stretch the black shell to 151 or 138.

Every card: `#EDEDED`, fixed width 200, height hugs content. Upcoming and Now use horizontal layout with children centred vertically. Expanded cards use vertical layout, gap 4, leading alignment across their width. All inspected containers have `clipsContent=false`.

**Borders:** shells, cards, transparent layout frames, chips, description and buttons have no stroke paints, so visible border width is **0**. Their stored `strokeWeight=1` is an unused property, not a visible 1 px border. The coloured 8 × 8 square in expanded headers is the exception: actual black 1 px centred stroke.

## 2. Measured design-token table and repo mapping

These are handoff names, not names that already exist in Figma. An existing equivalent can be a constant, style or repeated literal; do not assume all are centralized tokens.

| Handoff token / role | Measured value | Existing repo equivalent | Disposition |
|---|---|---|---|
| shell.fill | #000000 | `ShellBorder`, MainWindow.xaml | Reuse |
| shell.radius | 10 | `PodVisualSpec.ShellCornerRadius` | Reuse |
| shell.inset | 3 / 3 / 3 / 3 | `CardInsetX`, `CardInsetY`; card top margin 3 | Reuse |
| shell.width.calendar | 206 | Default is 246, not 206 | D01 |
| shell.height | 46; Now 45 | `ShellHeight=46` | D01 normalization |
| calendar.card.width | 200 | `CardWidthDefault=240` | D01 |
| calendar.card.collapsedHeight | 40; Now 39 | `CardHeightCollapsed=40` | D01 |
| calendar.card.hoverHeight.example | 148 | Antigravity working hover base 105 | New content sizing; D04 |
| calendar.card.meetingHeight.example | 135 | No Calendar equivalent | New content sizing; D04 |
| calendar.surface | #EDEDED | `GetCardColor(Ready)` | Reuse neutral surface, separate Calendar identity |
| calendar.foreground | #000000 | PillContentView text literals | Reuse |
| calendar.icon.foreground | #1C1B1F | Antigravity mark is #000000 | New semantic icon brush |
| card.radius.collapsed | 8 / 8 / 8 / 8 | `GetCardCornerRadius` collapsed | Reuse |
| card.radius.expanded | 8 / 8 / 16 / 16 | `GetCardCornerRadius` expanded | Reuse |
| card.padding.collapsed | 5 / 8 / 5 / 8 | PillContentView collapsed margins | Reuse |
| card.padding.expanded | 5 / 8 / 8 / 8 | PillContentView expanded margins | Reuse |
| header.icon.size | 22 × 22 | Existing app mark 22 × 22 | Reuse size; new glyphs |
| header.iconToTextGap | Upcoming/expanded 6; Now 4 | Standard 6 | D01 normalize Now |
| collapsed.lineGap | Upcoming 1; Now 0 | Existing stacked text has implicit metrics | D01 normalize Now |
| metadata.inlineGap | 4 | Existing 4 px section/button gaps | Reuse |
| expanded.sectionGap | 4 | PillContentView expanded sections | Reuse |
| detail.icon.size | 12 × 12 | No Calendar row component | New |
| detail.iconToTextGap | 4 | Existing spacing vocabulary | Reuse value |
| detail.rowHeight.example | 13 | Antigravity history rows are 14 | New Calendar role |
| chip.radius.collapsed | 4 | No equivalent coloured calendar chip | New |
| chip.padding.collapsed | 0 / 2 / 0 / 2 | No Calendar chip | New |
| chip.height.collapsed | 13 | No Calendar chip | New |
| chip.classes.sample | #6CECFA | No calendar colours | New dynamic colour; sample only |
| chip.designClub.collapsed.sample | #D084E7 | No calendar colours | D02 |
| chip.designClub.expanded.sample | #BC77D1 | No calendar colours | D02 |
| chip.swatch.size / radius | 8 × 8 / 2 | No Calendar swatch | New |
| chip.swatch.stroke | #000000, 1 px centred | No Calendar swatch | New; D02 accessibility treatment |
| chip.swatchToLabelGap | 4 | Existing spacing vocabulary | Reuse value |
| description.fill | Black at 20% | Approval command box instead uses white at 50% | New brush, do not reuse command fill |
| description.radius / padding | 8 / 4 all sides | Approval box radius 8 / padding 4 | Reuse geometry |
| button.primary.fill / text | #000000 / #FFFFFF | `AllowButtonStyle` | Extend for Calendar/focus |
| button.secondary.fill / text | Black at 20% / #000000 | `DenyButtonStyle` uses white | Extend with different secondary fill |
| button.radius / height | 12 / 21 | Allow/Deny/SecondaryPillButtonStyle | Reuse geometry |
| button.padding | 4 / 10 / 4 / 10 | Existing pill styles | Reuse |
| button.width.example | 90 each | Approval buttons 72 each | Dynamic equal halves; D01 |
| button.gap | 4 | Existing approval actions | Reuse |
| text.support | Geist Medium, 10, −2%, Auto | Existing Geist Medium 10; tracking not specified in XAML | Reuse font/size; extend tracking |
| text.chip | Geist SemiBold, 10, −2%, Auto | Existing Geist SemiBold 10 | Reuse font/size; extend tracking |
| text.title | Geist SemiBold, 12, −2%, Auto | Existing title role 12/SemiBold | Reuse; extend tracking |
| text.button | Geist SemiBold, 10, 0%, Auto | Existing pill button role | Reuse |

`#EDEDED` is exact 8-bit RGB (237,237,237). Icons are RGB (28,27,31). Non-integer sample colours below must not be described as exact 8-bit hex; the hex column above rounds each channel to the nearest 8-bit value.

| Sample | Exact normalized Figma RGB (R,G,B) | Black-text contrast, computed from source RGB |
|---|---|---|
| Classes chip | 0.4252470135688782, 0.9237748384475708, 0.9791667461395264 | 14.97:1 |
| Design Club collapsed chip | 0.815387487411499, 0.5194721221923828, 0.9054487943649292 | 8.16:1 |
| Design Club expanded swatch | 0.7365379929542542, 0.4658863842487335, 0.8189103007316589 | 6.68:1 |

Description/More paint opacity is `0.20000000298023224`; conceptually 20%. Over the solid card, it composites to approximately `#BEBEBE`. Use opacity over the current surface, not an opaque replacement hex. New focus, dark-card, error and status tokens are proposed in Part B, not extracted here.

## 3. Typography inventory

| Text nodes / role | Family, style, weight | Size | Line-height property | Tracking | Observed text box height |
|---|---|---|---|---|---|
| Relative phase, time ranges, all detail rows, description | Geist Medium, 500 | 10 | Auto | −2% = −0.2 px | 13 per example line; description 26 for two lines |
| Calendar labels in chips or beside swatch | Geist SemiBold, 600 | 10 | Auto | −2% = −0.2 px | 13 |
| All event titles | Geist SemiBold, 600 | 12 | Auto | −2% = −0.24 px | 16 per example line |
| More... and Join | Geist SemiBold, 600 | 10 | Auto | 0% | 13 |

All text aligns left except horizontally centred button labels. Figma's observed 13 and 16 px heights are **not explicit fixed line-height values**. Match glyph metrics and tracking before forcing a line-height. Calendar uses neither Geist Mono nor the repo's legacy General Sans/Azeret Mono.

Most text nodes have truncation disabled and no max-lines limit. Titles, location/attendee/timezone text use height auto-resize and fixed available width; the meeting link hugs width. Description has ending truncation and `maxLines=5`, although its example is two lines. Both button labels have ending truncation and `maxLines=4` despite being single-line labels. Production ellipsis rules are a proposal in D04, not supported by those incidental Figma flags.

## 4. Component specification: Upcoming

Shell 80:612 and card 80:613 follow the shared shell/compact tokens above. Horizontal icon-to-text gap 6. Within the card:

| Element | Node | x, y | W × H | Notes |
|---|---|---|---|---|
| Calendar-arrow icon | 80:649 | 8, 9 | 22 × 22 | `event_upcoming`, #1C1B1F |
| Text stack | 80:616 | 36, 5 | 156 × 30 | Vertical layout, gap 1, no padding |
| First-line layout | 80:651 | 0, 0 in stack | 156 × 13 | Horizontal, gap 4, vertically centred |
| Phase text | 80:650 | 0, 0 in first line | 36 × 13 | `in 5 min` |
| Calendar chip | 93:725 | 40, 0 in first line | 41 × 13 | Classes sample fill; radius 4; 2 px side padding |
| Chip label | 80:617 | 2, 0 in chip | 37 × 13 | `Classes` |
| Title | 80:618 | 0, 14 in stack | 156 × 16 | `Database Systems Lab` |

The icon column is fixed, text stack fills remaining space, and chip width hugs its label. The phase's measured width depends on example copy; it is not a universal width token.

## 5. Component specification: Now

Literal Figma geometry is 206 × 45 shell, 200 × 39 card. Compact card horizontal gap is 4, producing a 2 px difference from Upcoming.

| Element | Node | x, y | W × H | Notes |
|---|---|---|---|---|
| Calendar-dot icon | 95:904 | 8, 8.5 in card | 22 × 22 | `today` |
| Outer text layout | 95:866 | 34, 5 in card | 158 × 29 | Horizontal wrapper; only one child |
| Text stack | 95:870 | 0, 0 in wrapper | 158 × 29 | Vertical, gap 0 |
| First-line layout | 95:893 | 0, 0 in stack | 158 × 13 | Horizontal, gap 4 |
| Phase text | 95:894 | 0, 0 in first line | 58 × 13 | `Starting now` |
| Calendar chip | 95:895 | 62, 0 in first line | 60 × 13 | #D084E7 rounded sample |
| Chip label | 95:896 | 2, 0 in chip | 56 × 13 | `Design Club` |
| Title | 95:875 | 0, 13 in stack | 158 × 16 | `Weekly Design Meet-Up` |

The phase and chip occupy 122 px together; the remainder of the 158 px row is empty. There is no progress indicator in this frame.

## 6. Component specification: Now - Hover

Shell 82:685 is 206 × 46; card 82:686 is 200 × 148 with expanded radii and padding. The layout is a vertical stack with 4 px gaps between present children.

| Element | Node | x, y in card | W × H | Internal geometry/copy |
|---|---|---|---|---|
| Header | 82:695 | 8, 5 | 184 × 26 | Icon 95:903 `today` at (0,2), 22 × 22; text stack at (28,0), 156 × 26 |
| Time | 82:692 | 36, 5 | 80 × 13 | `5:30pm - 7:00pm` |
| Calendar identity row | 93:724 | 36, 18 | 68 × 13 | No background chip: swatch + label |
| Swatch | 93:722 | 36, 20.5 | 8 × 8 | #BC77D1; 1 px centred black stroke; radius 2 |
| Calendar label | 82:693 | 48, 18 | 56 × 13 | `Design Club` |
| Title | 82:694 | 8, 35 | 184 × 16 | `Weekly Design Meet-Up` |
| Location row | 95:789 | 8, 55 | 184 × 13 | `Lab 204 · Engineering Block` |
| Attendees row | 95:795 | 8, 72 | 184 × 13 | `Alicia Keys, Josh Williams, +7` |
| Timezone row | 95:790 | 8, 89 | 184 × 13 | `GMT+5:30` |
| Description container | 95:853 | 8, 106 | 184 × 34 | Black at 20%, radius 8, padding 4 all sides |
| Description text | 95:854 | 12, 110 | 176 × 26 | `Goal: Planning design direction for the upcoming event` |

Each detail row has zero padding: a 12 × 12 icon at (0,0.5), 4 px gap, text at (16,0) with 168 px available width. Icons are `location_on`, `group`, `globe_clock`. No buttons are present. Bottom of description is y=140, followed by 8 bottom padding.

## 7. Component specification: Now - Meeting

Shell 95:907 is 206 × 46; card 95:908 is 200 × 135. Same expanded geometry and 4 px stack gaps.

| Element | Node | x, y in card | W × H | Internal geometry/copy |
|---|---|---|---|---|
| Header | 95:909 | 8, 5 | 184 × 26 | `event_upcoming` icon 95:819 at (0,2), 22 × 22; text stack at (28,0), 156 × 26 |
| Time | 95:914 | 36, 5 | 85 × 13 | `9:00am - 10:00am` |
| Calendar identity row | 95:915 | 36, 18 | 68 × 13 | Same swatch treatment as hover |
| Swatch / calendar label | 95:916 / 95:917 | 36,20.5 / 48,18 | 8 × 8 / 56 × 13 | #BC77D1 / `Design Club` |
| Title | 95:918 | 8, 35 | 184 × 16 | `Final Poster Launch` |
| Attendees row | 95:924 | 8, 55 | 184 × 13 | `Alicia Keys, Josh Williams, +7` |
| Meeting link row | 95:936 | 8, 72 | 184 × 13 | `meeting_room` icon; not a chain-link glyph |
| Meeting link text | 95:940 | 24, 72 | 138 × 13 | `meet.google.com/abc-pqr-xyz`; remaining row width is unused |
| Timezone row | 95:929 | 8, 89 | 184 × 13 | `GMT+5:30` |
| Action row | 95:856 | 8, 106 | 184 × 21 | Horizontal gap 4; equal filling buttons |
| More button | 95:859 | 8, 106 | 90 × 21 | Black at 20%, radius 12 |
| Join button | 95:861 | 102, 106 | 90 × 21 | Black, radius 12 |
| More label | 95:860 | 18, 110 | 70 × 13 | Literal Figma string `More...` (three periods) |
| Join label | 95:862 | 112, 110 | 70 × 13 | `Join`, white |

Button padding is 4/10/4/10. Each detail row has the same 12 px icon, 4 px gap and y=0.5 icon centring as the hover rows. The final action row ends at y=127, with 8 bottom padding. No location or description is present in this example; that is not evidence they must be omitted from all meetings.

## 8. Icon and font assets

Icons are filled vector shapes in a group containing an invisible bounding rectangle. Visible shapes have #1C1B1F fill and no stroke paints; stored vector strokeWeight is about 0.025 and has no visual effect. Glyph names are the literal Figma layer names; their upstream icon library/version has not been established. Do not substitute a same-named library icon and claim an exact match.

| Proposed exported filename | Exact source group | Export viewport | Visible vector bounds relative to viewport, approximate x/y/W/H |
|---|---|---|---|
| calendar-event-upcoming-22.svg | 80:649 (equivalent 95:819) | 22 × 22 | 0.79063 / 1.64702 / 18.64569 / 20.10130 |
| calendar-today-22.svg | 95:903 (equivalent 95:904) | 22 × 22 | 2.56369 / 1.64702 / 16.87263 / 18.70596 |
| calendar-location-on-12.svg | 94:734 | 12 × 12 | 1.89837 / 0.89838 / 8.20325 / 9.84788 |
| calendar-group-12.svg | 94:758 (equivalent 95:925) | 12 × 12 | 0.40738 / 1.84750 / 11.18525 / 8.30500 |
| calendar-globe-clock-12.svg | 94:752 (equivalent 95:930) | 12 × 12 | 0.90137 / 0.89838 / 10.69125 / 10.66138 |
| calendar-meeting-room-12.svg | 95:937 | 12 × 12 | 1.26688 / 1.39838 / 9.46625 / 9.20325 |

Asset manifest only: no asset export or source conversion performed in this design-only task. Export the complete viewport, retain filled paths, and preserve the empty margin; do not crop to the glyph's ink. SVG is the source-of-truth vector format. Optional transparent PNG references: 1× and 2× (22/44 px or 12/24 px). WPF presentation assets may be derived from the SVG later; that work is outside this handoff. The measured meeting icon can be retained; a chain-link replacement would need D15 approval and a separately sourced asset.

Fonts already bundled and included as resources in [AgyPet.csproj](../AgyPet.csproj): `Assets/Fonts/Geist/static/Geist-Medium.ttf`, `Geist-SemiBold.ttf`, `Geist-Bold.ttf`. Calendar requires Medium and SemiBold. Settings uses the existing system family `Segoe UI Variable Text, Segoe UI, sans-serif`; do not switch its typography to Geist without another design decision.

## 9. Repo visual baseline

- [Controls/PodVisualSpec.cs](../Controls/PodVisualSpec.cs): shell 46 high, width 246 for normal content, card 240 wide; compact height 40; 3 px inset; matching card radii. Calendar needs its own presentation state and content-driven heights rather than being labelled Antigravity Ready.
- [Controls/PillContentView.xaml](../Controls/PillContentView.xaml) and [code-behind](../Controls/PillContentView.xaml.cs): matching header columns, title roles, ellipsis patterns, snapshot presentation; data and actions are Antigravity-specific.
- [App.xaml](../App.xaml): shared Geist resources and pill styles. Primary Join shares black/white styling. More needs a 20% black surface; the current secondary style is white. Existing pill styles suppress focus visuals, which does not fulfil the proposed keyboard spec.
- [MainWindow.xaml](../MainWindow.xaml) and [code-behind](../MainWindow.xaml.cs): topmost shell/card layering, downward expansion, two content layers, hit testing over visible shape, hover delays 180/300 ms, morph 300 ms with cubic ease-out and staged cross-fade. The native window is non-activating during ordinary pointer use.
- [docs/pod-updated-dimensions-and-typography.md](pod-updated-dimensions-and-typography.md): latest recorded Antigravity measurements. It documents 240 px cards, different legacy font exceptions, and an older expanded-shell discrepancy. Current code keeps all shells 46 high.
- [Views/SettingsWindow.xaml](../Views/SettingsWindow.xaml): 740 × 560 outer window, minimum 640 × 480; sidebar 200 wide; main scroll area padding 24 horizontal/20 vertical; setting cards radius 6, stroke 1, padding 16 horizontal/12 vertical, bottom gap 8; toggle track 40 × 20 with 12 px thumb; gear 32 × 30. Page headings 20 bold, labels 13 semibold, helpers 11.
- [Views/SettingsWindow.xaml.cs](../Views/SettingsWindow.xaml.cs): `NavigateTo`, `ApplySettingsTheme`, shared module/detail enable behaviour. Actual light sidebar values are #EBEBEB/#E2E2E2/#D8D8D8 (normal/hover/selected), which override slightly different XAML fallbacks.

## 10. Inconsistencies and missing evidence

1. Calendar is 200 wide; current Antigravity is 240. This is a cross-module design mismatch, not a reading error. D01 recommends 240 for implementation.
2. Now is 39 high in a 45 high shell, versus Upcoming 40/46. Its icon/text gap is 4 rather than 6; first-to-second-line gap 0 rather than 1. D01 recommends one compact layout.
3. Design Club's collapsed purple and expanded purple differ. D02 recommends one source colour across phases rather than an implicit colour transformation.
4. Collapsed identity is a filled rounded label; expanded identity is a separate outlined square and plain label. This distinction is measured and can be retained under D02.
5. Now and Now - Hover use `today`; Now - Meeting uses `event_upcoming`. D03 recommends phase-driven glyphs, independently of whether an event has a link.
6. Expanded frame bounds report only shell height. Using those bounds as the complete window footprint would cut off details. The visible union sizes above are authoritative for the reference examples.
7. Time style is lowercase am/pm without a preceding space and a spaced hyphen. System time formatting and cross-midnight formatting are absent; D03 supplies proposed rules.
8. Figma title/location/link overflow is not robustly specified. Most text has no truncation; description supports five lines; buttons oddly permit four. D04 provides production constraints.
9. Figma uses `More...`; the request uses `More…`. D05 proposes the single ellipsis character.
10. There is no actual chain-link icon, despite the request's generic link-icon wording. Literal source is `meeting_room`; D15 addresses alternatives.
11. No light/dark Calendar variants, focus/pressed/disabled buttons, reduced motion, overlap, privacy, progress, ended, error or settings frames exist on the Calendar page. Their plan entries are proposals.
12. Example strings and the omission of location/description in the meeting frame do not establish data limits or visibility rules. The request's hide-empty/content-height requirement governs implementation.
13. No named design tokens or prototype reactions establish timing, theme modes or responsive rules. Proposed token names in this document are a handoff convention only.

Literal Figma reconstruction uses Sections 1–8 as written. The coherent proposed product design uses the companion plan's explicit deviations, subject to approval. An engineer must not silently mix the 200 px reference and the 240 px proposal.
