# Native Antigravity approvals

The pod observes Antigravity's private loopback language-server API. It does not register PreToolUse hooks or make independent permission decisions. Lifecycle hooks continue to record invocations in `%APPDATA%/AgyPet/hooks.jsonl`; raw payloads remain in `payloads.jsonl`.

The monitor discovers the installed Antigravity server process, token and listening ports in memory, reads conversation summaries, and polls steps every 1.5 seconds. Idle, unchanged conversations are cached. A native WAITING step must contain a recognized permission, filePermission or runCommand interaction. Hook activity, timing, WAITING alone and ordinary questions never produce approval UI. Disconnections clear the affected pending state; process discovery refreshes every 20 seconds.

General permission interactions can expose Allow/Deny after the response path has been verified for the installed binary. The marker is `%APPDATA%/AgyPet/native-capabilities.json`, with `binaryId` matching the server executable's size and last-write UTC ticks, and `permission: true`. An Antigravity binary change invalidates the marker and falls back to notification. Legacy command/file interaction variants remain notify-only until independently validated. No persistent grant is added.

Each button captures its displayed request. Before submitting, the adapter re-fetches the trajectory and checks process, conversation, trajectory, step, and literal interaction identity. Submission disables the buttons; a native state change confirms settlement. Stale requests are refused. A failed or unconfirmed response disables responses for that server session and uses the amber “Waiting for approval in Antigravity” notice instead. Clicking the pill focuses the owning Antigravity process. The full native command/file target is scrollable.

## Verified on this installation — 8 October 2026

- A real permission prompt for `Write-Output "POD_NATIVE_APPROVAL_PROBE"` was detected.
- An external allow-once response was recorded in completedInteractions; the command exited 0 and printed the expected marker.
- The production monitor submitted Deny to a second exact harmless request, observed settlement, and rejected a stale Allow afterward.
- The actual WPF Allow button submitted a third harmless request and dismissed its pill after native settlement. A rendered preview was visually inspected.
- Parser/state tests cover idle and automatically executing calls, WAITING without approval, questions, resolved requests, changed request identity, no persistent grants, submission disabling, unsupported variants, and deferred lifecycle state.
- Release build and self-contained Windows publish passed.

Tests: `dotnet run --project Tests/ApprovalTests.csproj -c Release -- --live`.

For a controlled response test, `scripts/Test-NativeApproval.ps1 -StartProbe` creates a tagged test conversation using an existing conversation's model configuration. It requests only the literal harmless command above. `-AnswerProbe` answers only that exact pending test command. `--deny-probe` and `--ui-probe` on the test executable exercise the production adapter and WPF button against the ID saved by the probe script. These integration options are intentionally explicit; normal test runs never answer prompts.

The API is private and version-dependent. On a new installation/version, retain notify-only behavior until a controlled native round trip passes, then enable the matching capability marker. Diagnostic failures are recorded in `%APPDATA%/AgyPet/native-approvals.log`; tokens are never written there.
