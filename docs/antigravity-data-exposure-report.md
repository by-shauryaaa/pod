# Investigation Report: Data Exposed by Antigravity to Pod

This report documents all data exposed by Google Antigravity to companion widgets, desktop pets, and hook listeners. Every field, structure, and lifecycle event in this report has been verified against **real captured payloads** from active sessions on this machine, live RPC queries to `language_server.exe`, the local SQLite summary store, and conversation transcripts.

---

## 1. Architecture of Data Sources

Antigravity exposes data across **three distinct layers**:

```mermaid
flowchart TD
    subgraph Antigravity ["Google Antigravity Core"]
        LS["Language Server (language_server.exe)\nLocal gRPC-Web / JSON HTTP API\n(127.0.0.1:54723 / 54724)"]
        HOOKS["Hook Dispatcher\n(cmd.exe /c execution of hooks.json)"]
        FS["Disk Persistence\n(~/.gemini/antigravity/)"]
    end

    subgraph Channels ["Data Channels Available to Pod"]
        CH1["Layer 1: Global Lifecycle Hooks\n(PreInvocation, PreToolUse, PostToolUse, PostInvocation, Stop)"]
        CH2["Layer 2: Local Language Server RPC\n(GetAllCascadeTrajectories, GetCascadeTrajectorySteps)"]
        CH3["Layer 3: Local SQLite & Transcripts\n(conversation_summaries.db, transcript_full.jsonl)"]
    end

    subgraph Pod ["Pod Companion App"]
        MONITOR["NativeApprovalMonitor + Named Pipe Server"]
    end

    HOOKS --> CH1
    LS --> CH2
    FS --> CH3
    CH1 --> MONITOR
    CH2 --> MONITOR
    CH3 --> MONITOR
```

### Layer 1: Global Lifecycle Hooks (`~/.gemini/config/hooks.json`)
- **Execution model**: Synchronous, blocking execution via `cmd.exe /c`.
- **Contract**:
  - `PreInvocation`: Receives session metadata; returns `{ "injectSteps": [...] }` or `{}`.
  - `PreToolUse`: Receives tool call & args; returns `{ "decision": "allow" | "deny" | "ask" | "force_ask" }`. Fails closed if missing/malformed.
  - `PostToolUse`: Receives tool call result/error; returns strictly `{}`.
  - `PostInvocation`: Receives model output; returns `{ "injectSteps": [...], "terminationBehavior": "..." }` or `{}`.
  - `Stop`: Receives termination reason & idle state; returns `{ "decision": "continue" }` to block stopping, or `{}`.
- **Gotchas observed**:
  - Antigravity invokes hook commands on Windows via `cmd.exe /c`. If the hook binary takes longer than 2 seconds or if Windows standard input handles are not redirected cleanly, stdin arrives as empty/null.
  - In `hooks.json`, path tilde `~` expansion is not performed by `cmd.exe` on Windows; absolute paths must be used.

### Layer 2: Antigravity Language Server RPC (`language_server.exe`)
- **Discovery**: Locate running process `language_server.exe` under `Antigravity\resources\bin\language_server.exe`. Extract `--csrf_token <token>`.
- **Endpoint**: Local loopback HTTP (`http://127.0.0.1:54724`) and HTTPS (`https://127.0.0.1:54723`).
- **Service**: `exa.language_server_pb.LanguageServerService`.
- **Authentication**: HTTP header `x-codeium-csrf-token: <token>`.
- **Primary Methods**:
  - `GetAllCascadeTrajectories`: Returns all active/historical trajectories across all open workspaces, including run status (`CASCADE_RUN_STATUS_RUNNING` vs `CASCADE_RUN_STATUS_IDLE`), workspace file URIs, step counts, and chat titles.
  - `GetCascadeTrajectorySteps`: Returns the entire step array for a cascade ID, containing structured tool arguments, diff statistics, status transitions, model thinking durations, and pending interactive approval prompts.

### Layer 3: Local Disk Storage (`~/.gemini/antigravity/`)
- `conversation_summaries.db`: SQLite database storing all conversation titles, preview text, workspace URIs, step counts, and timestamps.
- `brain/<conversationId>/.system_generated/logs/transcript_full.jsonl`: Append-only log recording every conversation step, model thinking text, tool calls, and execution status.

---

## 2. Findings Table

| # | Data Item | Available? | Exact Location (Event, Field Path, or File) | Real Example Value | Reliability | Verification Status |
|---|---|---|---|---|---|---|
| **1a** | **Workspace Path** | **YES** | Hook: `payload.workspacePaths[0]`<br>RPC: `workspaces[0].workspaceFolderAbsoluteUri`<br>SQLite: `workspace_uris` | `"c:/Users/Shaurya/Code/pod"`<br>`"file:///c:/Users/Shaurya/Code/pod"` | **Always** | **VERIFIED** (seen in 185 hook payloads, 2 RPCs, SQLite) |
| **1b** | **Project Name** | **DERIVED** | Derived from last path segment of workspace path | `"pod"`, `"dog"`, `"summeroflove"` | **Always** | **VERIFIED** (no separate field; directory basename is authoritative) |
| **2** | **Chat / Conversation Name** | **YES** | RPC: `trajectorySummaries.<id>.summary`<br>SQLite: `conversation_summaries.title` / `preview` | `"Desktop Companion App Architecture"`<br>`"Analyze MD File Implementation Plan"` | **Always** (once generated) | **VERIFIED** (seen in live RPC and SQLite `conversation_summaries.db`) |
| **3a** | **Target File / Folder** | **YES** | Hook: `toolCall.args.AbsolutePath` or `TargetFile`<br>RPC: `viewFile.absolutePathUri` or `codeAction.absoluteUri` | `"c:\\Users\\Shaurya\\Code\\pod\\MainWindow.xaml.cs"`<br>`"file:///c:/Users/Shaurya/Code/pod/MainWindow.xaml.cs"` | **Always** (for file tools) | **VERIFIED** (seen in 38 file tool payloads) |
| **3b** | **Line Ranges** | **YES** | Hook: `toolCall.args.StartLine`, `args.EndLine`<br>RPC: `viewFile.startLine`, `viewFile.endLine` | `StartLine: 549, EndLine: 619`<br>`StartLine: 1, EndLine: 140` | **Always** (on `view_file` / `replace_file_content`) | **VERIFIED** (seen in 24 `view_file` and 14 `replace_file_content` payloads) |
| **3c** | **Edit Counts (+n / -m)** | **YES** | RPC: `codeAction.diffStats.additions`, `codeAction.diffStats.deletions`<br>RPC: `codeAction.unifiedDiff.diffs[].type` | `diffStats: { "additions": 1, "deletions": 0 }` | **Always** (via RPC) | **VERIFIED** (seen in RPC step 901) |
| **4a** | **Command Text (incl. multi-line)** | **YES** | Hook: `toolCall.args.CommandLine`<br>RPC: `runCommand.commandLine`<br>RPC: `requestedInteraction.permission.resource.target` | `"dotnet build --configuration Release"`<br>Multi-line powershell script block preserving `\r\n` | **Always** (for commands) | **VERIFIED** (seen in 58 `run_command` payloads) |
| **4b** | **Working Directory** | **YES** | Hook: `toolCall.args.Cwd`<br>RPC: `runCommand.cwd` | `"c:\\Users\\Shaurya\\Code\\pod"` | **Always** | **VERIFIED** (seen in 58 payloads) |
| **4c** | **Shell Environment** | **YES** | RPC: `runCommand.shellName`<br>RPC: `permission.shellName` | `"powershell"` (or `"bash"`, `"cmd"`) | **Always** (via RPC) | **VERIFIED** (seen in RPC steps 1001, 1003, 1005) |
| **4d** | **Exit Code & Output** | **YES** | RPC: `runCommand.exitCode`, `runCommand.combinedOutput`<br>Hook (Post): `payload.error` (if non-zero) | `exitCode: 0`<br>`error: "exit status 1"` | **Always** (via RPC)<br>**Sometimes** (hooks only send if failed) | **VERIFIED** (seen in RPC steps and hook error payloads) |
| **4e** | **Is Background Task** | **YES** | Hook: `toolCall.args.IsDaemon`<br>RPC: `runCommand.blocking` | `IsDaemon: false`<br>`blocking: true` | **Always** | **VERIFIED** (seen in 58 hook payloads, RPC steps) |
| **5a** | **Model-Written Step Titles** | **YES** | Hook & Transcript: `toolCall.args.toolSummary`<br>Hook & Transcript: `toolCall.args.toolAction` | `"Query GetCascadeTrajectorySteps for recent steps"`<br>`"Querying language server"` | **Always** (on Antigravity tool calls) | **VERIFIED** (seen across all tool calls in transcript and hooks) |
| **5b** | **"Thought for Ns" Duration** | **DERIVED** | RPC: `statusTransitions[DONE].timestamp - statusTransitions[GENERATING].timestamp`<br>Metadata: `modelUsage.thinkingOutputTokens` | `05:28:39.642Z - 05:28:34.476Z = 5.166s` -> `"Thought for 5s"` | **Always** (via RPC / transcript) | **VERIFIED** (no raw string field; calculated from status transition timestamps) |
| **6a** | **Permission Prompt Text & Command** | **YES** | RPC: `step.requestedInteraction.permission.actionDescription`<br>RPC: `step.requestedInteraction.permission.resource.target` | `actionDescription: "Analyzing transcript structure"`<br>`target: "$transcript = ..."` | **Always** (when waiting) | **VERIFIED** (seen in RPC steps 1001, 1003, 1005) |
| **6b** | **Always-Allow Pattern** | **YES** | RPC: `permission.suggestedPersistPattern`<br>RPC: `permission.persistSuggestionType` | `suggestedPersistPattern: "..."`<br>`persistSuggestionType: "PERSIST_SUGGESTION_TYPE_SUGGESTED"` | **Always** (for commands with persistent patterns) | **VERIFIED** (seen in RPC completed interactions) |
| **6c** | **Approval Detection Signal** | **YES** | RPC: `step.status == "CORTEX_STEP_STATUS_WAITING"` and `step.requestedInteraction` present | `status: "CORTEX_STEP_STATUS_WAITING"` | **Always** | **VERIFIED** (currently used by `NativeApprovalMonitor`) |
| **7** | **Observed Tool Schemas** | **YES** | Hook `toolCall.name` + `args`, Transcript `tool_calls` | 8 distinct tools recorded with exact parameter schemas | **Always** | **VERIFIED** (58 run_command, 24 view_file, 14 replace_file, 6 manage_task, 4 write_to_file, 3 schedule, 1 grep, 1 list_dir) |
| **8** | **Simultaneous Conversations & Ordering** | **YES** | RPC: `trajectorySummaries` keys = distinct `cascadeId`<br>Ordering: monotonic `stepIndex` + nanosecond `createdAt` | `cascadeId: 33d3c60f...` (dog)<br>`cascadeId: c713d35b...` (pod) | **Always** | **VERIFIED** (seen 2 active workspaces simultaneously in RPC) |

---

## 3. Detailed Answers to Core Questions

### Question 1: Project / Workspace Name and Path
- **Where available**:
  - In hook payloads: `payload.workspacePaths` is a JSON string array, e.g. `["c:/Users/Shaurya/Code/pod"]`.
  - In language server RPC `GetAllCascadeTrajectories`: `workspaces[0].workspaceFolderAbsoluteUri` is a file URI, e.g. `"file:///c:/Users/Shaurya/Code/pod"`.
  - In SQLite: `workspace_uris` is a JSON string, e.g. `'["file:///c%3A/Users/Shaurya/Code/pod"]'`.
- **Project Name**: Antigravity **never passes an explicit project name property**. The project name shown in the UI is derived strictly by taking the basename of the primary workspace path (e.g. `Path.GetFileName(cleanPath)` -> `"pod"`). If multi-root workspaces are open, `workspacePaths.Length > 1`.
- **Reliability**: **Always**. Present in 100% of hook payloads and RPC trajectory summaries.

### Question 2: Chat / Conversation Name (IDE Chat List Title)
- **Where available**:
  - Language Server RPC: `GetAllCascadeTrajectories` -> `trajectorySummaries[<cascadeId>].summary`.
  - Local SQLite Database: `%USERPROFILE%\.gemini\antigravity\conversation_summaries.db` -> table `conversation_summaries`, columns `title` and `preview`.
- **Real Example Value**:
  - For this conversation (`c713d35b-68dd-49c5-980e-d6ae11fee1e2`): `"Desktop Companion App Architecture"`.
  - For parallel conversation (`33d3c60f-e9f2-4287-9abb-47aeb031f8a6`): `"Analyze MD File Implementation Plan"`.
- **When is it generated or updated?**:
  - It is **not present** at step 0. It is generated asynchronously by a background summarizer model call typically between turns 1 and 3 after the user states their initial objective.
  - Once generated, it is written to `conversation_summaries.db` and held in language server memory. It remains stable unless a major task shift triggers a title regeneration.
- **Reliability**: **Always** available after the initial conversation turn.

### Question 3: Current File/Folder, Line Ranges, and Edit Counts (+n / -m)
- **Target File / Folder**:
  - `view_file`: `toolCall.args.AbsolutePath` (e.g. `c:\Users\Shaurya\Code\pod\MainWindow.xaml.cs`).
  - `replace_file_content`: `toolCall.args.TargetFile`.
  - `write_to_file`: `toolCall.args.TargetFile`.
- **Line Ranges**:
  - `view_file`: `toolCall.args.StartLine` and `toolCall.args.EndLine` (e.g. `549` and `619`).
  - In Language Server RPC: `step.viewFile.startLine` and `step.viewFile.endLine`, plus `lineRangeBytes` and `numLines`.
- **Edit Counts (+n / -m)**:
  - In Hook Payloads: **NOT present directly in the hook payload**. The hook receives the raw `ReplacementContent` and `TargetContent`, not precalculated line delta statistics.
  - In Language Server RPC: **Fully available and verified!** `step.codeAction.diffStats` contains:
    ```json
    { "additions": 1, "deletions": 0 }
    ```
    and `codeAction.unifiedDiff.diffs[]` contains line-by-line annotations (`UNIFIED_DIFF_LINE_TYPE_ADDED`, `UNIFIED_DIFF_LINE_TYPE_DELETED`, `UNIFIED_DIFF_LINE_TYPE_UNCHANGED`).
- **Reliability**: Always present via Language Server RPC; file and line ranges always present in hooks.

### Question 4: Terminal Commands
- **Full Command Text**: Exposed verbatim in `toolCall.args.CommandLine` (hooks) and `runCommand.commandLine` (RPC). Preserves full multi-line scripts (e.g. here-strings, newlines `\r\n`).
- **Working Directory**: Exposed in `toolCall.args.Cwd` and `runCommand.cwd`.
- **Shell Name**:
  - In Hook Payloads: Not explicitly named in `args`, but identifiable via command prefix or launcher.
  - In Language Server RPC: **Explicitly named** in `step.runCommand.shellName` and `step.requestedInteraction.permission.shellName` (verified value: `"powershell"`).
- **Exit Code & Output**:
  - In Language Server RPC: `step.runCommand.exitCode` (e.g. `0` or `1`) and `step.runCommand.combinedOutput` contain stdout + stderr.
  - In Hook Payloads: `PostToolUse` only receives `payload.error` when a tool fails; it does not receive exit code 0 or successful stdout text.
- **Background vs Foreground**:
  - In Hook Payloads: `toolCall.args.IsDaemon` (boolean: `true` for background dev servers/daemons, `false` for normal commands).
  - In Language Server RPC: `step.runCommand.blocking` (`true` for synchronous execution).

### Question 5: Activity Feed Titles & Descriptions
- **Model-Written Titles (e.g. "publish single executable file")**:
  - Generated by the model in tool arguments: `toolCall.args.toolSummary` (noun phrase, e.g. `"Publish single executable file"`) and `toolCall.args.toolAction` (action phrase, e.g. `"Publishing single executable file"`).
  - Antigravity's activity feed renders `toolAction` during execution and `toolSummary` upon completion.
- **Structured Titles (e.g. "Analyzed X #L549-619", "Edited X +1 -0")**:
  - These are **client-rendered by the IDE** from structured step fields:
    - `"Analyzed " + Path.GetFileName(step.viewFile.absolutePathUri) + " #L" + step.viewFile.startLine + "-" + step.viewFile.endLine`
    - `"Edited " + Path.GetFileName(step.codeAction.absoluteUri) + " +" + step.codeAction.diffStats.additions + " -" + step.codeAction.diffStats.deletions`
- **"Thought for Ns" Duration**:
  - **Not a static field**.
  - Derivable from the language server step's `internalMetadata.statusTransitions`:
    - Transition 0: `updatedStatus: "CORTEX_STEP_STATUS_GENERATING"`, timestamp `T1`
    - Transition 1: `updatedStatus: "CORTEX_STEP_STATUS_DONE"`, timestamp `T2`
    - Calculation: `Math.Round((T2 - T1).TotalSeconds)` -> `"Thought for 5s"`.

### Question 6: The Permission Prompt Breakdown
- **Question Text & Command**:
  - In Language Server RPC, when a step is in `CORTEX_STEP_STATUS_WAITING`:
    - `step.requestedInteraction.permission.actionDescription`: contains the question description (e.g. `"Analyzing transcript structure"`, `"Running tests"`).
    - `step.requestedInteraction.permission.resource.target`: contains the exact command line or file target to be executed.
- **Always-Allow Options**:
  - `step.requestedInteraction.permission.suggestedPersistPattern`: contains the pattern that will be saved if the user selects "Always allow".
  - `step.requestedInteraction.permission.persistSuggestionType`: `"PERSIST_SUGGESTION_TYPE_SUGGESTED"`.
- **Detection Signal Used by `NativeApprovalMonitor`**:
  - Signal: Polling `language_server.exe` -> `GetCascadeTrajectorySteps` -> step with:
    `status == "CORTEX_STEP_STATUS_WAITING"` AND `step.requestedInteraction` has `"permission"`, `"filePermission"`, or `"runCommand"`.
  - **When it fires**: Immediately when the Antigravity backend pauses execution awaiting user authorization.
  - **When it clears**: When the user clicks "Allow" or "Deny" in Antigravity (or Pod sends a permission grant RPC), the step transitions to `CORTEX_STEP_STATUS_RUNNING` and moves `requestedInteraction` into `completedInteractions`.
- **False Positives & False Negatives**:
  - **False Positives**: None observed. A step only enters `CORTEX_STEP_STATUS_WAITING` with `requestedInteraction` when an actual interactive prompt is blocking execution.
  - **False Negatives**: The current monitor polls every 1500ms. If an approval is clicked in < 1.5s, Pod may miss the window. Additionally, passing `stepOffset = 0` on conversations with > 1000 steps serializes large JSON payloads unnecessarily; using `stepOffset = stepCount - 10` is significantly more performant.

### Question 7: Every Observed Tool & Args Schema
Across 185 hook payloads, language server steps, and transcripts, 8 distinct tools were observed:

1. **`run_command`** (58 observed):
   - `CommandLine` (string, required): Shell command string.
   - `Cwd` (string, required): Working directory.
   - `IsDaemon` (boolean, optional): Whether it runs indefinitely in the background.
   - `WaitMsBeforeAsync` (integer, required): Milliseconds to wait before running async.
   - `toolAction` (string, required), `toolSummary` (string, required).
2. **`view_file`** (24 observed):
   - `AbsolutePath` (string, required): Full file path.
   - `StartLine` (integer, optional), `EndLine` (integer, optional).
   - `ContentOffset` (integer, optional): Byte offset for large file pagination.
   - `toolAction` (string, required), `toolSummary` (string, required).
3. **`replace_file_content`** (14 observed):
   - `TargetFile` (string, required): Target file path.
   - `Instruction` (string, required), `Description` (string, required).
   - `AllowMultiple` (boolean, required).
   - `TargetContent` (string, required): Exact character-sequence to match.
   - `ReplacementContent` (string, required): Complete replacement string.
   - `StartLine` (integer, required), `EndLine` (integer, required).
   - `TargetLintErrorIds` (array of strings, optional).
   - `toolAction` (string, required), `toolSummary` (string, required).
4. **`write_to_file`** (4 observed):
   - `TargetFile` (string, required): Target file path.
   - `CodeContent` (string, required): Full file content.
   - `Description` (string, required).
   - `Overwrite` (boolean, required), `Append` (boolean, optional).
   - `ArtifactMetadata` (object, optional: `Summary`, `UserFacing`, `RequestFeedback`).
   - `toolAction` (string, required), `toolSummary` (string, required).
5. **`manage_task`** (6 observed):
   - `Action` (string, enum: `"status"`, `"kill"`, `"list"`, `"send_input"`).
   - `TaskId` (string, required for status/kill/input).
   - `Input` (string, required for send_input).
   - `toolAction` (string, required), `toolSummary` (string, required).
6. **`schedule`** (3 observed):
   - `Prompt` (string, required).
   - `DurationSeconds` (integer, optional) / `CronExpression` (string, optional).
   - `TimerCondition` (string, optional: `"never"`, `"any"`, or task ID).
   - `toolAction` (string, required), `toolSummary` (string, required).
7. **`grep_search`** (1 observed):
   - `Query` (string, required), `DirectoryPath` (string, optional).
8. **`list_dir`** (1 observed):
   - `DirectoryPath` (string, required).

### Question 8: Simultaneous Conversations & Event Ordering
- **Simultaneous Conversations**:
  - Fully verified via live RPC: `GetAllCascadeTrajectories` returned two concurrent workspaces:
    1. Workspace `pod`: Cascade ID `c713d35b-68dd-49c5-980e-d6ae11fee1e2`, trajectory `575c1873-0b30-4041-9653-6e010e9917c8`, status `RUNNING`.
    2. Workspace `dog`: Cascade ID `33d3c60f-e9f2-4287-9abb-47aeb031f8a6`, trajectory `eee0b894-a951-49be-8983-586ba61da4ab`, status `IDLE`.
  - All hook payloads and RPC responses carry `conversationId` / `cascadeId` and `trajectoryId`. They are completely isolated.
- **Event Ordering**:
  - Within a conversation: Strictly ordered by `stepIdx` (hooks) / `stepIndex` (RPC/transcripts), which are monotonically increasing integers starting from 0.
  - Across conversations: Strictly ordered by ISO 8601 UTC timestamps with nanosecond precision (`metadata.createdAt`, e.g. `2026-10-08T05:43:54.449946700Z`).

---

## 4. Side-by-Side Mapping (Activity Feed Lines to Exact Payloads)

Below is a side-by-side mapping of 12 real activity feed lines observed during this session to the exact payload elements that produced them:

| # | Activity Feed Display in Antigravity | Producing Event & Data Source | Exact Payload Fields |
|---|---|---|---|
| **1** | `Analyzed MainWindow.xaml.cs #L549-619` | Language Server RPC `CORTEX_STEP_TYPE_VIEW_FILE` | `step.viewFile.absolutePathUri`: `"file:///c:/Users/Shaurya/Code/pod/MainWindow.xaml.cs"`<br>`step.viewFile.startLine`: `549`<br>`step.viewFile.endLine`: `619` |
| **2** | `Analyzed MainWindow.xaml.cs #L100-160` | Language Server RPC `CORTEX_STEP_TYPE_VIEW_FILE` | `step.viewFile.absolutePathUri`: `"file:///c:/Users/Shaurya/Code/pod/MainWindow.xaml.cs"`<br>`step.viewFile.startLine`: `100`<br>`step.viewFile.endLine`: `160` |
| **3** | `Edited MainWindow.xaml.cs +1 -0` | Language Server RPC `CORTEX_STEP_TYPE_CODE_ACTION` | `step.codeAction.absoluteUri`: `"file:///c:/Users/Shaurya/Code/pod/MainWindow.xaml.cs"`<br>`step.codeAction.diffStats`: `{"additions": 1}` |
| **4** | `dotnet build --configuration Release` (completed) | Hook Payload `PostToolUse` / RPC `runCommand` | `toolCall.name`: `"run_command"`<br>`toolCall.args.CommandLine`: `"dotnet build --configuration Release"`<br>`runCommand.exitCode`: `0` |
| **5** | `Thought for 5s` | Language Server RPC `CORTEX_STEP_TYPE_PLANNER_RESPONSE` | `internalMetadata.statusTransitions[0].timestamp`: `05:28:34.476Z` (`GENERATING`)<br>`internalMetadata.statusTransitions[1].timestamp`: `05:28:39.642Z` (`DONE`)<br>`Duration`: `5.166s` |
| **6** | `Analyzing transcript structure` (permission modal) | Language Server RPC `CORTEX_STEP_STATUS_WAITING` | `step.requestedInteraction.permission.actionDescription`: `"Analyzing transcript structure"`<br>`step.requestedInteraction.permission.resource.target`: multi-line powershell command |
| **7** | `Checked task-710 status` | Hook Payload `PostToolUse` (`manage_task`) | `toolCall.name`: `"manage_task"`<br>`toolCall.args.Action`: `"status"`<br>`toolCall.args.TaskId`: `"c713d35b-68dd-49c5-980e-d6ae11fee1e2/task-710"` |
| **8** | `Schedule completion wait` | Hook Payload `PostToolUse` (`schedule`) | `toolCall.name`: `"schedule"`<br>`toolCall.args.DurationSeconds`: `10`<br>`toolCall.args.Prompt`: `"Wait for Inno Setup compiler to complete"` |
| **9** | `Could not successfully apply any edits... chunk 0: target content not found` | Hook Payload `PostToolUse` (`replace_file_content` error) | `payload.error`: `"Could not successfully apply any edits... target content not found in file"`<br>`payload.stepIdx`: `694` |
| **10** | `API error (attempt 1): request failed...` | Transcript `SYSTEM\|ERROR_MESSAGE` (step 811) | `type`: `"ERROR_MESSAGE"`<br>`source`: `"SYSTEM"`<br>`error`: `"API error (attempt 1): request failed: Post \"https://daily-cloudcode-pa.googleapis.com...\""` |
| **11** | `Creating test_run.ps1` | Hook Payload `PostToolUse` (`write_to_file`) | `toolCall.name`: `"write_to_file"`<br>`toolCall.args.TargetFile`: `"...\\scratch\\test_run.ps1"`<br>`toolCall.args.Overwrite`: `true` |
| **12** | `Tool execution was canceled` | Transcript `SYSTEM\|SYSTEM_MESSAGE` (step 972) | `type`: `"SYSTEM_MESSAGE"`<br>`content`: `"Task id \"c713d35b.../task-972\" was canceled with result: Tool execution was canceled"` |

---

## 5. Appendix: Redacted Real Payloads

### Payload A: Real `PostToolUse` Hook Payload (`run_command`)
```json
{
  "conversationId": "c713d35b-68dd-49c5-980e-d6ae11fee1e2",
  "workspacePaths": [
    "c:/Users/Shaurya/Code/pod"
  ],
  "transcriptPath": "C:/Users/Shaurya/.gemini/antigravity/brain/c713d35b-68dd-49c5-980e-d6ae11fee1e2/.system_generated/logs/transcript_full.jsonl",
  "artifactDirectoryPath": "C:/Users/Shaurya/.gemini/antigravity/brain/c713d35b-68dd-49c5-980e-d6ae11fee1e2",
  "modelName": "gemini-3.8-flash-high",
  "stepIdx": 686,
  "error": "",
  "toolCall": {
    "name": "run_command",
    "args": {
      "CommandLine": ".\\dist\\AgyPet.exe install",
      "Cwd": "c:\\Users\\Shaurya\\Code\\pod",
      "IsDaemon": false,
      "WaitMsBeforeAsync": 5000,
      "toolAction": "Installing AgyPet hooks and updating LocalAppData",
      "toolSummary": "Install AgyPet hooks"
    }
  }
}
```

### Payload B: Real `PostToolUse` Hook Payload (`replace_file_content` with Error)
```json
{
  "conversationId": "c713d35b-68dd-49c5-980e-d6ae11fee1e2",
  "workspacePaths": [
    "c:/Users/Shaurya/Code/pod"
  ],
  "modelName": "gemini-3.8-flash-high",
  "stepIdx": 694,
  "error": "Could not successfully apply any edits. Please review the file and try smaller edits that you are more confident about.: chunk 0: target content not found in file",
  "toolCall": {
    "name": "replace_file_content",
    "args": {
      "TargetFile": "c:\\Users\\Shaurya\\Code\\pod\\Hook\\HookHandler.cs",
      "StartLine": 68,
      "EndLine": 77,
      "toolAction": "Fixing HookHandler default case",
      "toolSummary": "Fix HookHandler default case"
    }
  }
}
```

### Payload C: Real `Stop` Hook Payload (`done`)
```json
{
  "conversationId": "c713d35b-68dd-49c5-980e-d6ae11fee1e2",
  "workspacePaths": [
    "c:/Users/Shaurya/Code/pod"
  ],
  "modelName": "gemini-3.8-flash-high",
  "executionNum": 0,
  "fullyIdle": true,
  "terminationReason": "model_stop",
  "error": ""
}
```

### Payload D: Real Permission Prompt Interaction (Language Server RPC Step 1005)
```json
{
  "type": "CORTEX_STEP_TYPE_RUN_COMMAND",
  "completedInteractions": {
    "request": {
      "permission": {
        "actionDescription": "Analyzing transcript structure",
        "shellName": "powershell",
        "triggerSource": {
          "type": "TYPE_DEFAULT_GRANT",
          "detail": "command(*)"
        },
        "persistSuggestionType": "PERSIST_SUGGESTION_TYPE_SUGGESTED",
        "resource": {
          "action": "command",
          "target": "$transcript = \"$HOME\\.gemini\\antigravity\\brain\\c713d35b-68dd-49c5-980e-d6ae11fee1e2\\.system_generated\\logs\\transcript.jsonl\"\n..."
        }
      }
    },
    "response": {
      "trajectoryId": "575c1873-0b30-4041-9653-6e010e9917c8",
      "stepIndex": 1005,
      "permission": {
        "allow": true,
        "scope": "PERMISSION_SCOPE_ONCE"
      }
    }
  }
}
```

### Payload E: Real Trajectory Summary (Language Server RPC `GetAllCascadeTrajectories`)
```json
{
  "c713d35b-68dd-49c5-980e-d6ae11fee1e2": {
    "trajectoryId": "575c1873-0b30-4041-9653-6e010e9917c8",
    "status": "CASCADE_RUN_STATUS_RUNNING",
    "summary": "Desktop Companion App Architecture",
    "stepCount": 1083,
    "workspaces": [
      {
        "workspaceFolderAbsoluteUri": "file:///c:/Users/Shaurya/Code/pod"
      }
    ]
  }
}
```

---

## 6. Open Unknowns and Concrete Experiments

| # | Open Unknown | Why it Matters | Concrete Experiment to Resolve |
|---|---|---|---|
| **1** | **Hook Execution Environment on Windows (`cmd /c` vs UTF-8 Pipes)** | When Antigravity executes hooks via `cmd /c`, stdin occasionally gets dropped if the hook process doesn't read immediately or if `Console.IsInputRedirected` encounters a non-standard Windows pipe handle. | Write a small C++ or Rust console wrapper with standard Win32 `ReadFile(GetStdHandle(STD_INPUT_HANDLE))` to log raw pipe handle attributes and compare against .NET's `Console.In`. |
| **2** | **Language Server Direct Push via SSE / WebSockets** | Currently `NativeApprovalMonitor` polls `GetCascadeTrajectorySteps` every 1500ms. An active stream would eliminate latency entirely. | Inspect `language_server.exe` export table and strings for gRPC server-streaming methods (e.g. `StreamCascadeTrajectorySteps` or `SubscribeCascadeEvents`). |
| **3** | **Handling Multi-Root Workspaces** | `workspacePaths` supports multiple paths, but Pod currently extracts only `workspacePaths[0]`. | Open an Antigravity multi-root workspace containing two folders, trigger a tool call, and observe how `workspacePaths` and `workspaceFolderAbsoluteUri` are structured. |
| **4** | **Subagent Trajectory Hierarchy** | Subagents invoked via `invoke_subagent` create sub-conversations. Where do their trajectory IDs attach? | Run an `invoke_subagent` task and inspect `conversation_summaries.db` (`parent_conversation_id` column, `nesting_depth` column) and `GetAllCascadeTrajectories`. |
