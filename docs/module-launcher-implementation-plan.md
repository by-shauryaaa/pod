# Pod corner launcher: implementation plan

Date: 2026-10-16 (Asia/Calcutta). Status: implemented in the working tree; corrected to transform the main pod in place.

## Intended experience

Enabled modules should remain accessible through an on-demand drawer, including when they have no notification to display. The existing pod's activity presentation and visibility rules must remain unchanged.

Terminology confirmed by the user:

- **Active:** a module has a notification/activity to show. Antigravity examples include working, error, completed and approval; Calendar is active when it has an event reminder/notification to show.
- **Inactive:** a module has no notification/activity to show. Its existing automatic card stays hidden according to current behaviour.
- **Enabled/disabled:** the user's Settings choice, independent of activity. The drawer lists **all enabled modules**, whether active or inactive. It excludes disabled modules.

This feature must not introduce or revise activity detection, notification timing, automatic card visibility or the pod's existing idle/hide behaviour. Preserve any current idle presentation exactly as implemented; defining “active” here is not a request to change Antigravity's Ready presentation.

The attached sketch supplies the interaction reference: approaching a lower corner reveals a black corner by changing its radius from **23 to 6**; clicking it opens **all enabled modules as minis**. The sample labels, repeated icon and green fill are illustrative content, not requirements to replace module names, icons or semantic colours.

Confirmed: clicking a module mini opens its **normal card temporarily**, and hovering that card reveals its controls.

Both bottom corners are implemented, with only the nearest corner changing shape at a time. The earlier proposed launcher fallback is removed: when the existing pod hides, it continues to hide. A tray “All modules” entry explicitly opens the drawer without adding an always-visible pod.

## Interaction specification

1. **Existing view.** Leave notification/activity presentations and automatic visibility rules unchanged. Browsing temporarily replaces their visuals in the main pod; notifications and services keep updating in the background.
2. **Corner reveal.** Entering a lower-corner proximity zone animates only that shell corner from 23 to 6. Keep both top corners and the other bottom corner at 23. Preserve the inner cards' existing 20 radius. The revealed black wedge is the launcher cue; add an “All modules” tooltip and automation name.
3. **All modules.** Clicking the cue transforms the main pod into a strip containing one 40 × 40 mini per enabled card module, in registry order. Include active and inactive modules, without duplicate entries. Minis use each module's identity and surface colour. Hovering a mini shows its name; it does not expand before selection. There is one black shell at the original pod position, with no additional capsule below it.
4. **Temporary selection.** Clicking a mini replaces the strip with that module's normal access view in the same shell. This view is separate from its automatic notification presentation and does not make the module active. Opening a mini does not invoke the module's existing notification-card click action, launch an app, start a timer or toggle a pin. The shell remains 46 high, without a navigation row; expanded content overflows below it like regular cards.
5. **Controls.** After the selection morph settles, hovering the selected access view reveals its controls, following the existing 180/300-ms hover timing. Reset the hover delay after selection so a stationary pointer cannot turn the selection click into an immediate expansion during the morph. Actions in this access view remain explicit module actions.
6. **Dismissal.** Clicking the corner on a selected card returns to minis; clicking it on the mini strip closes browsing. Leaving the visible pod for 300 ms also closes browsing. Re-entry cancels dismissal. Context menus, tooltips and module-owned transient UI suspend dismissal while in use. Dismissal restores the latest automatic notification presentation and visibility.
7. **Urgent activity.** An approval always remains expanded and accessible. If it arrives while browsing modules, dismiss access UI and let the existing approval path handle it immediately. Browsing cannot open while a pointer-critical approval is pending. Do not shrink, cover or reposition the approval to make room.

Proposed tuning values: a roughly 20-DIP zone at each lower shell corner, a short 100-ms reveal delay, a 150-ms radius animation, existing 180/300-ms card hover delays and the existing 300-ms card morph. These are implementation defaults to tune in the live app, not measurements from the sketch. Keep the active corner latched during a click/morph so geometry changes cannot change the target mid-gesture.

The proximity zone is inside the visible pod. Transparent desktop space outside the pod continues to pass input through. All geometry uses WPF device-independent coordinates.

## What the current code already provides

- `Modules/ModuleRegistry.cs` registers Antigravity, Calendar, Pomodoro and Downloads, with `IsEnabled`, stable IDs and normal width presets. The launcher supports new card modules without special casing them.
- `Modules/PodCardModule.cs` defines automatic Hidden/Mini/Normal/Expanded presentations and module lifecycle hooks.
- `Controls/PodCardHost.cs` handles the two content layers, colour/size morphs, content refresh and hover delays.
- `Controls/PodVisualSpec.cs` defines the 46-high shell, shell radius 23, inner radius 20, mini size 40, inset 3 and gap 3.
- `MainWindow.xaml.cs` owns shell layout, rounded native hit testing, drag/click routing, window sizing, visibility and approval anchoring. Currently, it hides the window when every card is hidden.
- Calendar's existing notification presentation and content renderer require a relevant event. Keep that renderer unchanged; supply a separate access view for Calendar without a notification.
- The window uses `WS_EX_NOACTIVATE`. Ordinary WPF keyboard focus cannot be assumed to work for Escape or arrow navigation.

## Implementation structure

### 1. Add independent drawer state

Add `State/PodLauncherController.cs` with explicit closed, corner-revealed, drawer-open and module-selected states. Store the revealed side and selected module ID, and own reveal/dismissal timing. Keep this independent of WPF controls where practical so transitions can be exercised with fake modules and a controllable clock.

Build the drawer catalogue from Settings-backed `IsEnabled`, without filtering by activity or `Presentation.Visibility`. The controller must not resolve overrides for automatic presentations or write activity state. Selection is session UI state and is not written to module settings. Observe activity changes only to keep access content current and protect approvals.

Notification activity, background service lifecycle and Settings enablement are separate. In particular, Calendar's existing `IsActive` field describes its activated background service; do not use it as the user's notification-active definition or as a drawer filter. Opening/closing the drawer never calls lifecycle Start/Stop and never changes IsEnabled. Existing calendar sync, reminders and task state continue unchanged.

### 2. Give modules an explicit manual-access contract

Introduce a separate module-access contract for launcher metadata (icon, name and colour) and creating/updating a temporary normal or expanded access view. Implement it for enabled card modules. Reuse existing visual tokens and reusable content where suitable; keep `IPodCardModule.Presentation`, `ApplyContent`, notification hover/click handlers and activity policies intact.

The access host owns geometry and hover timing; each module owns its access data/actions. A manually opened view can render idle content while the notification presentation remains Hidden. Do not fabricate a working state, calendar reminder or event to open a module.

Module behaviour:

- **Antigravity:** provide a normal access summary of its current state, with last-task information when available. Opening from the drawer must not call `OnCardClicked`, which currently focuses Antigravity and can reset terminal task states. Existing notification-card clicks retain that behaviour. Do not replace working/error/completed/approval state with Ready when accessing an already-active module.
- **Calendar:** manually show its relevant event, or the next available upcoming event outside the automatic visibility window. If there are no upcoming events, provide a normal “No upcoming events” summary; hover can reveal status and Refresh/Open settings actions. If setup is incomplete or the account needs attention, display the actual setup/status and an appropriate settings action. Respect privacy mode across titles, tooltips and actions. Explicitly clear old event content and action targets when switching to an idle/status view.
- **Future Pomodoro:** implement the same access contract when added. Its idle access view can expose Start; its notification/activity policy belongs to that module. Building Pomodoro is a separate feature.

### 3. Implement corner affordance and mini strip

Add shared reveal radius/timing/hit-zone tokens in `PodVisualSpec`. Add a reusable `PodLauncherView` for drawer minis and a temporary module-access host, with real module icons, hover labels and a selection indicator. Do not add a persistent launcher fallback.

Represent launcher minis as launch buttons, not live `PodCardHost` instances: this prevents their hover and click handlers from expanding cards or running module actions. Keep the catalogue derived from enabled `IPodCardModule` instances, not all settings entries.

Animate shell `CornerRadius` per corner in the shared render loop. The animation must run even when no module card is morphing. Compute rounded native hit testing from the currently rendered radius; do not use a constant capsule hit region after revealing a corner. Define the launcher button's hit area from the same visible corner geometry and give it priority over shell background clicks, without intercepting module action buttons.

Use the existing outer capsule and shared mini geometry for the strip. Width for N minis is `6 + 40*N + 3*(N-1)`; four minis produce a 175 × 46 shell. Maintain the shell's capsule ends and module colours. The sketch's source-image scale is not an application size specification.

### 4. Integrate window layout and input

Use the existing main shell for both automatic cards and manual browsing. Hide automatic card visuals and input during browsing while retaining their presentations, morphs and services. Animate the shared shell width and access height over 300 ms, centred at the existing pod position and clamped to the work area. Explicit tray access may show this same shell temporarily; closing it restores the latest automatic visibility.

The pointer interaction area is the visible shell and its currently displayed overflowing content. Hidden automatic cards do not intercept input during browsing. Crossing from a corner into a mini or an expanded action must not trigger collapse. Keep all other transparent window space click-through.

Use dedicated button routing for corner and mini activation. Prevent their mouse gestures from entering the pod drag handler or falling through to the first visible module's `OnCardClicked`. Preserve drag from ordinary pod backgrounds and stop reveal/hover timers during actual dragging. Handle lost capture, closure and settings changes by clearing stale interaction state.

Fit the drawer within the current monitor work area with the existing 8-DIP edge margin. If the complete strip does not fit, keep a single row with paging controls and include their widths in the limit calculation. Fit expanded access content within available space using scrolling if necessary. Do not change the saved pod position or move notification cards to fit the drawer. Protected approvals keep their current screen position.

If a module is disabled in Settings while its mini/access view is open, remove it and clear selection. A module becoming inactive stays in the drawer as long as it remains enabled. If the catalogue becomes empty, close the drawer; retain existing automatic visibility and settings/tray access.

Expose “All modules” through the existing context menu and tray menu as a discoverable alternative to the corner gesture. Keep mouse access working without desktop focus theft. Keyboard navigation needs a separately verified focus strategy because of the nonactivating window; do not promise Escape/Tab/arrow support based only on WPF event handlers.

## Delivery sequence

1. **Controller and module contract:** implement independent drawer transitions, Settings-based catalogue and the separate access contract for Antigravity, Calendar and probe modules. Preserve notification presentations and rendering paths.
2. **Corner and catalogue UI:** implement asymmetric radius morphs, launch buttons and the mini strip. Verify the sketch's hover/click flow with fake module data.
3. **Manual access:** implement temporary normal access views and Calendar's idle/setup rendering. Verify hover controls without changing module activity or automatic cards.
4. **Integration and regression checks:** complete approval protection, native hit testing, dragging, runtime enable/disable, monitor fitting, dismissal and menu access. Add demos and update the user-facing interaction documentation.

## Acceptance and verification

- Every enabled module is listed regardless of notification activity. An enabled module with automatic Hidden presentation opens a populated normal access view while its notification presentation stays Hidden. A disabled module is absent. Repeat selection does not create duplicate access views.
- A mini click opens Normal first; subsequent hover reveals controls. The click neither focuses Antigravity nor triggers a module's primary action.
- Entering/leaving the relevant corner produces only the specified 23-to-6 radius change and reversal. Both visual clipping and native hit testing match during animation.
- Strip and temporary selection dismiss after the grace period; moving within the pod, using controls or entering an owned popup keeps them available.
- Drawer opening, selection and dismissal leave notification activity, automatic presentation and background work unchanged. Disabling through Settings follows existing lifecycle rules.
- The existing all-hidden window behaviour remains intact. Explicit tray access can open the drawer temporarily; closing it returns to existing visibility. No fallback pod is introduced. If both the pod and tray are hidden, this feature adds no new always-visible entry point.
- An approval arriving during browsing is immediately actionable. Opening/closing the launcher or changing other modules does not move its action targets or steal their clicks.
- Calendar with no events, incomplete setup, expired connection and privacy mode has accurate manual content, with no stale meeting actions.
- Verify 1, 2, 4 and overflow module counts; left/centre/right docking; mixed monitor DPI; rapid edge re-entry; drag cancellation; and settings changes during animation.

Add focused drawer/controller tests in the existing `Tests/ApprovalTests.csproj` harness, including activity changing while enablement stays constant. Extend UI host tests for drawer geometry and explicit tray opening. Preserve the existing all-hidden assertion and approval anchoring checks. Add separate Calendar access-view coverage for idle/status states without changing its existing notification UI expectations.

Implementation checks: `dotnet build AgyPet.csproj`, the default `Tests/ApprovalTests.csproj` suite and the `--ui-host`, `--ui-calendar` and `--ui-launcher` modes. The default suite uses fake Calendar services and a throwaway config; its Windows DPAPI tests require the current-user profile outside the sandbox. Launcher previews are saved under the ignored `Tests/Output/` directory.

Implemented entry points: `MainWindow.Launcher.cs` integrates corner animation, drawer bounds, input, dismissal and Settings subscriptions; `State/PodLauncherController.cs` holds independent access state; `Controls/PodLauncherView.cs` renders the mini catalogue and access surface; `Modules/PodModuleAccess.cs` defines the manual-access contract. Calendar implements access separately in `Modules/Calendar/CalendarModule.Access.cs`.

Implementation details: automatic cards, enabled minis and selected access content alternate inside one main shell. Width, access height and content fade transition over 300 ms; corner radii animate over 150 ms. A selected view waits for its selection animation before arming the hover delay. Explicit tray opening gives the pointer up to two seconds to reach the pod before normal 300-ms dismissal applies. Overflow minis use previous/next controls and a horizontal scroll extent. Mouse input and automation labels are supported; keyboard navigation is not added to the nonactivating window.

## Scope and remaining decisions

This feature adds a drawer of all enabled modules and temporary access views, with an extension path for Pomodoro. Settings enablement and notification activity are independent. Existing activity detection, notification card presentation and automatic visibility are explicitly outside the change.

Both corners, the shared-shell transformation and the documented dismissal timing are implemented defaults. The all-inactive fallback proposal is withdrawn to respect the instruction to preserve current pod behaviour. No new persistent pin setting or per-module “always show” setting is introduced. Pomodoro and Downloads register through the same module-access contract.
