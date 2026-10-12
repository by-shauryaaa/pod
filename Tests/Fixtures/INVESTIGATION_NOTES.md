# Spike S1 & S2 Investigation Notes & Protocol Evidence

## 1. Scope Inventory (Extracted from language_server.exe binary)
- `PERMISSION_SCOPE_UNSPECIFIED` (0)
- `PERMISSION_SCOPE_ONCE` (1): Tested and confirmed. Grants permission for the current single invocation.
- `PERMISSION_SCOPE_CONVERSATION` (2): Persists grant for the remainder of the conversation.
- `PERMISSION_SCOPE_WORKSPACE` (3): Persists grant for the current workspace.
- `PERMISSION_SCOPE_PROJECT` (4): Persists grant across the project directory.
- `PERMISSION_SCOPE_GLOBAL` (5): Persists grant globally for the user.

> **Pod Rule**: Pod strictly sends `PERMISSION_SCOPE_ONCE`. Pod never grants persistent or global permission overrides.

## 2. Interaction Variants Inventory
From `CascadeUserInteraction` protobuf descriptors in `language_server.exe`:
1. `permission`: Fully supported and verified. Requires `{ allow: bool, scope: "PERMISSION_SCOPE_ONCE" }`.
2. `filePermission`: Unverified external mutation shape -> notify-only amber pill in Pod.
3. `runCommand`: Legacy / unverified direct variant -> notify-only amber pill in Pod.
4. `askQuestion`: User question prompt with options -> rendered in Antigravity IDE, notify-only in Pod.
5. `browser*` / `mcp` / `deploy`: Special interactive tools -> notify-only in Pod.

## 3. Title Normalization Rules
When converting `step.requestedInteraction.permission.actionDescription` to a prompt title:
- Pattern: `"Allow " + description + "?"`
- First-letter capitalization rule: Lowercase description's first character **if and only if** the second character is lowercase:
  - `"Running tests"` -> `"Allow running tests?"`
  - `"PowerShell script"` -> `"Allow PowerShell script?"` (second char is lowercase, but acronyms like "API call" have uppercase second char: `"API call"` -> `"Allow API call?"`)
  - `".NET build"` -> `"Allow .NET build?"` (first char non-alphabetic: untouched)
- Fallback: If `actionDescription` is empty or null, format as `"Allow " + toolName + "?"` (e.g. `"Allow dotnet?"` or `"Allow command?"`).

## 4. Exact RPC Signature
- **Endpoint**: `https://127.0.0.1:<port>/exa.language_server_pb.LanguageServerService/HandleCascadeUserInteraction`
- **Header**: `x-codeium-csrf-token: <csrf_token>`
- **Payload**:
  ```json
  {
    "cascadeId": "<cascade_uuid>",
    "interaction": {
      "trajectoryId": "<trajectory_uuid>",
      "stepIndex": 1005,
      "permission": {
        "allow": true,
        "scope": "PERMISSION_SCOPE_ONCE"
      }
    }
  }
  ```
- **Confirmation Requirement**: The HTTP 200 response alone is NOT proof of completion. Pod must poll `GetCascadeTrajectory` until the step is no longer in `CORTEX_STEP_STATUS_WAITING` before considering the prompt settled.
