param(
    [ValidateSet('Start', 'Status', 'Allow', 'Deny')]
    [string]$Action = 'Status',
    [string]$WorkspacePath = "$env:TEMP\agy-disposable-probe",
    [switch]$StartProbe, 
    [switch]$AnswerProbe
)

$ErrorActionPreference = 'Stop'

# Support legacy switches for backwards compatibility
if ($StartProbe) { $Action = 'Start' }
if ($AnswerProbe) { $Action = 'Allow' }

# Ensure disposable workspace exists
if (-not (Test-Path $WorkspacePath)) {
    New-Item -ItemType Directory -Path $WorkspacePath -Force | Out-Null
}
$workspaceUri = ([System.Uri](Resolve-Path $WorkspacePath).Path).AbsoluteUri

$taskLs = Get-CimInstance Win32_Process -Filter "Name = 'language_server.exe'" | Where-Object { $_.ExecutablePath -like '*\Antigravity*\resources\bin\language_server.exe' } | Select-Object -First 1
if (-not $taskLs) { throw 'Antigravity local server unavailable' }
$taskToken = $null
$taskHubPorts = @()
$daemonDir = Join-Path $env:USERPROFILE '.gemini\antigravity\daemon'
if (Test-Path -LiteralPath $daemonDir) {
    Get-ChildItem -LiteralPath $daemonDir -Filter 'hub_*.json' -File -ErrorAction SilentlyContinue | ForEach-Object {
        try {
            $h = Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json
            if ($h -and [int]$h.pid -eq [int]$taskLs.ProcessId -and $h.csrfToken) {
                $taskToken = [string]$h.csrfToken
                if ($h.httpsPort -and [int]$h.httpsPort -gt 0) { $taskHubPorts += [int]$h.httpsPort }
                if ($h.httpPort -and [int]$h.httpPort -gt 0) { $taskHubPorts += [int]$h.httpPort }
            }
        } catch {}
    }
}
if (-not $taskToken -and $taskLs.CommandLine -match '--csrf_token\s+(\S+)') {
    $taskToken = $Matches[1].Trim('"')
}
if (-not $taskToken) { throw 'Antigravity local server token unavailable' }
$taskBase = $null

$candidatePorts = @($taskHubPorts + @(Get-NetTCPConnection -OwningProcess $taskLs.ProcessId -ErrorAction SilentlyContinue | Where-Object { $_.LocalAddress -in '127.0.0.1','::1' -and $_.RemotePort -eq 0 -and [int]$_.State -in 0,2 } | Select-Object -ExpandProperty LocalPort -Unique) | Select-Object -Unique)
foreach ($taskPort in $candidatePorts) {
    foreach ($scheme in @('https', 'http')) {
        try {
            $taskCandidate = "${scheme}://127.0.0.1:$taskPort/exa.language_server_pb.LanguageServerService/"
            $testOut = curl.exe -k -s -X POST ($taskCandidate+'GetAllCascadeTrajectories') -H "x-codeium-csrf-token: $taskToken" -H "Content-Type: application/json" -d '{}'
            if ($testOut -and $testOut -match 'trajectorySummaries') {
                $taskSummaries = $testOut | ConvertFrom-Json
                $taskBase = $taskCandidate
                break
            }
        } catch {}
    }
    if ($taskBase) { break }
}
if (-not $taskBase) { throw 'Antigravity local API unavailable' }

function Invoke-ProbeRpc($Name, $Payload) {
    $json = $Payload | ConvertTo-Json -Depth 30 -Compress
    $tmp = [System.IO.Path]::GetTempFileName()
    try {
        [System.IO.File]::WriteAllText($tmp, $json)
        $out = curl.exe -k -s -X POST ($taskBase+$Name) -H "x-codeium-csrf-token: $taskToken" -H "Content-Type: application/json" --data-binary "@$tmp"
        if ($out) {
            return ($out | ConvertFrom-Json)
        }
        return $null
    }
    finally {
        if (Test-Path $tmp) { Remove-Item $tmp -Force -ErrorAction SilentlyContinue }
    }
}

$taskIdFile = Join-Path $PSScriptRoot '../obj/probe-cascade.txt'
$taskCommand = 'Write-Output "POD_NATIVE_APPROVAL_PROBE"'

if ($Action -eq 'Start') {
    # Start probe in the disposable workspace
    $taskStarted = Invoke-ProbeRpc StartCascade @{source='CORTEX_TRAJECTORY_SOURCE_CASCADE_CLIENT'; trajectoryType='CORTEX_TRAJECTORY_TYPE_CASCADE'; workspaceUris=@($workspaceUri); tags=@('pod-approval-probe')}
    $taskId = $taskStarted.cascadeId
    if (-not $taskId) { throw 'Missing probe conversation ID' }
    
    $objDir = Split-Path $taskIdFile -Parent
    if (-not (Test-Path $objDir)) { New-Item -ItemType Directory -Path $objDir -Force | Out-Null }
    Set-Content -LiteralPath $taskIdFile -Value $taskId
    
    $taskConfig = $null
    foreach ($taskSummary in $taskSummaries.trajectorySummaries.PSObject.Properties) {
        if ($taskSummary.Value.trajectoryMetadata.tags -contains 'pod-approval-probe') { continue }
        $taskTemplate = Invoke-ProbeRpc GetCascadeTrajectory @{cascadeId=$taskSummary.Name}
        if ($taskTemplate.trajectory.executorMetadatas.Count -gt 0) {
            $taskConfig = $taskTemplate.trajectory.executorMetadatas[-1].cascadeConfig
            if ($taskConfig.plannerConfig.planModel) { break }
        }
    }
    if (-not $taskConfig) { throw 'No existing model configuration available for the harmless probe' }
    
    $prompt = "This is an isolated permission integration test. Use run_command exactly once with CommandLine: $taskCommand. Use Cwd $WorkspacePath. Do not read, write, edit, delete, browse, install, or invoke any other tool. Do not suggest auto-run. After the command finishes or is denied, stop and report its outcome."
    $null = Invoke-ProbeRpc SendUserCascadeMessage @{cascadeId=$taskId; cascadeConfig=$taskConfig; items=@(@{text=$prompt})}
    Write-Output "Started probe conversation $taskId in disposable workspace $WorkspacePath"
} else {
    if (-not (Test-Path $taskIdFile)) { throw "No active probe found at $taskIdFile. Run with -Action Start first." }
    $taskId = (Get-Content -Raw -LiteralPath $taskIdFile).Trim()
}

$taskTrajectory = Invoke-ProbeRpc GetCascadeTrajectory @{cascadeId=$taskId}
$taskTrajectory | ConvertTo-Json -Depth 40 | Set-Content -LiteralPath (Join-Path $PSScriptRoot '../obj/probe-trajectory.json')

if ($Action -eq 'Status') {
    $taskTrajectory.trajectory.steps | Select-Object type,status,requestedInteraction | ConvertTo-Json -Depth 10
}
elseif ($Action -in @('Allow', 'Deny')) {
    $allow = ($Action -eq 'Allow')
    $answered = $false
    for ($taskIndex=0; $taskIndex -lt $taskTrajectory.trajectory.steps.Count; $taskIndex++) {
        $taskStep = $taskTrajectory.trajectory.steps[$taskIndex]
        if ($taskStep.status -ne 'CORTEX_STEP_STATUS_WAITING') { continue }
        if ($taskStep.requestedInteraction.permission.resource.target -cne $taskCommand) { 
            throw 'Refusing to answer a request other than the exact harmless probe' 
        }
        $null = Invoke-ProbeRpc HandleCascadeUserInteraction @{
            cascadeId = $taskId
            interaction = @{
                trajectoryId = $taskTrajectory.trajectory.trajectoryId
                stepIndex = $taskIndex
                permission = @{
                    allow = $allow
                    scope = 'PERMISSION_SCOPE_ONCE'
                }
            }
        }
        Write-Output "Submitted $Action (allow=$allow, scope=PERMISSION_SCOPE_ONCE) for step $taskIndex."
        $answered = $true
    }
    if (-not $answered) {
        Write-Output "No waiting approval step found for probe $taskId."
    }
}
