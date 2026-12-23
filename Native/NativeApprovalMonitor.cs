using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AgyPet.Config;
using AgyPet.Models;
using AgyPet.State;

namespace AgyPet.Native;

public sealed class NativeApprovalMonitor : IDisposable
{
    private static readonly int[] DiscoveryBackoffSeconds = [3, 6, 12, 20];
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, INativeServer> _servers = new();
    private readonly Dictionary<string, (string stamp, IReadOnlyList<NativeApproval> pending)> _cache = new();
    private readonly HashSet<string> _failedResponses = new();
    private readonly Func<bool> _isAntigravityEnabled;
    private readonly Func<CancellationToken, Task<NativeEndpoint[]>> _discoverAsync;
    private readonly Func<NativeEndpoint, INativeServer> _createServer;
    private readonly Func<DateTime> _utcNow;
    private Task? _loop;
    public event Action<IReadOnlyList<NativeApproval>>? Updated;
    public event Action<string>? Diagnostic;

    public NativeApprovalMonitor() : this(null, null, null, null) { }

    internal NativeApprovalMonitor(
        Func<bool>? isAntigravityEnabled,
        Func<CancellationToken, Task<NativeEndpoint[]>>? discoverAsync,
        Func<NativeEndpoint, INativeServer>? createServer,
        Func<DateTime>? utcNow)
    {
        _isAntigravityEnabled = isAntigravityEnabled ?? (() => PetConfig.Load().EnableAntigravity);
        _discoverAsync = discoverAsync ?? NativeApi.DiscoverAsync;
        _createServer = createServer ?? (e => new NativeApi(e));
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    // While the pod is paused: Antigravity isn't looked at.
    public bool Paused { get => _pausedFlag; set => _pausedFlag = value; }
    private volatile bool _pausedFlag;

    public void Start() => _loop ??= Task.Run(RunAsync);

    internal static string? CapabilityPathOverride { get; set; }

    public static string CapabilityPath
    {
        get
        {
            if (CapabilityPathOverride != null) return CapabilityPathOverride;
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string newPath = Path.Combine(appData, "agPod", "native-capabilities.json");
            if (File.Exists(newPath)) return newPath;
            string legacyPath = Path.Combine(appData, "AgyPet", "native-capabilities.json");
            if (File.Exists(legacyPath)) return legacyPath;
            return newPath;
        }
    }
    
    private readonly HashSet<string> _loggedUnavailableApprovals = new();

    public static (bool canRespond, string? reason) GetServerCapability(NativeEndpoint endpoint)
    {
        try
        {
            var config = PetConfig.Load();
            if (!config.EnableNativeApprovals)
                return (false, "Native approvals disabled in settings");

            if (!File.Exists(CapabilityPath))
                return (false, "Capability verification file missing");

            using var doc = JsonDocument.Parse(File.ReadAllText(CapabilityPath));
            string knownBinary = NativeApproval.Text(doc.RootElement, "binaryId");
            bool perm = doc.RootElement.TryGetProperty("permission", out var value) && value.ValueKind == JsonValueKind.True;

            if (string.IsNullOrWhiteSpace(knownBinary) || knownBinary != endpoint.BinaryId)
                return (false, "Antigravity binary unverified");

            if (!perm)
                return (false, "Permission action unverified");

            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, $"Verification check error ({ex.Message})");
        }
    }

    private static bool CanRespond(NativeEndpoint endpoint) => GetServerCapability(endpoint).canRespond;

    private async Task RunAsync()
    {
        DateTime discoverAt = DateTime.MinValue;
        int discoveryFailures = 0;
        int nextDelayMs = 750;

        while (!_stop.IsCancellationRequested)
        {
            try
            {
                if (Paused || !_isAntigravityEnabled())
                {
                    await _gate.WaitAsync(_stop.Token);
                    try
                    {
                        if (_cache.Count > 0)
                        {
                            _cache.Clear();
                            Updated?.Invoke([]);
                        }
                    }
                    finally { _gate.Release(); }
                    nextDelayMs = 3000;
                    try { await Task.Delay(nextDelayMs, _stop.Token); }
                    catch (OperationCanceledException) { break; }
                    continue;
                }

                if (_utcNow() >= discoverAt)
                {
                    NativeEndpoint[]? endpoints = null;
                    try
                    {
                        // Run discovery outside _gate so RespondAsync never blocks behind a lookup.
                        endpoints = await _discoverAsync(_stop.Token);
                        discoveryFailures = 0;
                        discoverAt = _utcNow().AddSeconds(20);
                    }
                    catch (OperationCanceledException) when (_stop.IsCancellationRequested) { break; }
                    catch (Exception)
                    {
                        int delaySec = DiscoveryBackoffSeconds[Math.Min(discoveryFailures, DiscoveryBackoffSeconds.Length - 1)];
                        discoveryFailures++;
                        discoverAt = _utcNow().AddSeconds(delaySec);
                        Diagnostic?.Invoke("Native approval discovery failed; retrying with backoff.");
                    }

                    if (endpoints != null)
                    {
                        await _gate.WaitAsync(_stop.Token);
                        try
                        {
                            var ids = endpoints.Select(e => e.Id).ToHashSet();
                            foreach (string id in _servers.Keys.Where(k => !ids.Contains(k)).ToArray())
                            {
                                _servers[id].Dispose();
                                _servers.Remove(id);
                            }
                            foreach (var endpoint in endpoints)
                            {
                                if (!_servers.ContainsKey(endpoint.Id))
                                    _servers.Add(endpoint.Id, _createServer(endpoint));
                            }
                        }
                        finally { _gate.Release(); }
                    }
                }

                await _gate.WaitAsync(_stop.Token);
                try
                {
                    nextDelayMs = await PollAsync(_stop.Token);
                }
                finally { _gate.Release(); }
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { break; }
            catch (Exception)
            {
                // Fail closed: a disconnected server is never a pending prompt
                Updated?.Invoke([]);
                _cache.Clear();
                Diagnostic?.Invoke("Native approval monitor unavailable; retrying.");
                nextDelayMs = 3000;
            }

            try { await Task.Delay(nextDelayMs, _stop.Token); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task<int> PollAsync(CancellationToken ct)
    {
        if (!_isAntigravityEnabled())
        {
            if (_cache.Count > 0)
            {
                _cache.Clear();
                Updated?.Invoke([]);
            }
            return 3000;
        }

        var all = new List<NativeApproval>();
        var seen = new HashSet<string>();
        bool hasActiveWork = false;

        foreach (var server in _servers.Values)
        {
            try
            {
                using var summaries = await server.CallAsync("GetAllCascadeTrajectories", new { }, ct);
                if (!summaries.RootElement.TryGetProperty("trajectorySummaries", out var trajSummaries)) continue;

                foreach (var summary in trajSummaries.EnumerateObject())
                {
                    string cascadeId = summary.Name;
                    string key = server.Endpoint.Id + ":" + cascadeId;
                    seen.Add(key);
                    string stamp = summary.Value.GetRawText();
                    string status = NativeApproval.Text(summary.Value, "status");
                    bool idle = status == "CASCADE_RUN_STATUS_IDLE";
                    if (!idle) hasActiveWork = true;

                    if (idle && _cache.TryGetValue(key, out var cachedIdle) && cachedIdle.stamp == stamp && cachedIdle.pending.Count == 0)
                    {
                        continue;
                    }

                    string terminationReason = NativeApproval.Text(summary.Value, "latestExecutorTerminationReason");
                    string trajectoryId = NativeApproval.Text(summary.Value, "trajectoryId");
                    string chatTitle = NativeApproval.Text(summary.Value, "summary");
                    string path = "";
                    if (summary.Value.TryGetProperty("workspaces", out var workspaces) && workspaces.GetArrayLength() > 0 &&
                        Uri.TryCreate(NativeApproval.Text(workspaces[0], "workspaceFolderAbsoluteUri"), UriKind.Absolute, out var uri) && uri.IsFile)
                    {
                        path = uri.LocalPath;
                    }

                    int stepCount = 0;
                    if (summary.Value.TryGetProperty("stepCount", out var sc) && sc.TryGetInt32(out var parsedCount))
                    {
                        stepCount = parsedCount;
                    }

                    // Incremental tail fetch (last 10 steps)
                    int stepOffset = Math.Max(0, stepCount - 10);
                    using var steps = await server.CallAsync("GetCascadeTrajectorySteps", new { cascadeId, stepOffset }, ct);
                    var (capOk, capReason) = GetServerCapability(server.Endpoint);
                    bool prevFailed = _failedResponses.Contains(server.Endpoint.Id);
                    bool canRespond = capOk && !prevFailed;
                    string? serverReason = !capOk ? capReason : (prevFailed ? "Previous response failed" : null);
                    steps.RootElement.TryGetProperty("steps", out var stepList);

                    var pending = NativeApproval.Parse(stepList, server.Endpoint.Id,
                        server.Endpoint.WindowProcessId, cascadeId, trajectoryId, path, canRespond, serverReason, offset: stepOffset);

                    // Reconcile non-terminal steps: if cache had pending approvals for this conversation outside the tail, check them
                    if (_cache.TryGetValue(key, out var cached) && cached.pending.Count > 0)
                    {
                        var outsideTail = cached.pending.Where(p => p.StepIndex < stepOffset).ToList();
                        if (outsideTail.Count > 0)
                        {
                            using var fullCheck = await server.CallAsync("GetCascadeTrajectorySteps", new { cascadeId, stepOffset = outsideTail.Min(p => p.StepIndex) }, ct);
                            if (fullCheck.RootElement.TryGetProperty("steps", out var fullList))
                            {
                                var fullPending = NativeApproval.Parse(fullList, server.Endpoint.Id,
                                    server.Endpoint.WindowProcessId, cascadeId, trajectoryId, path, canRespond, serverReason, offset: outsideTail.Min(p => p.StepIndex));
                                foreach (var p in fullPending)
                                {
                                    if (!pending.Any(x => x.Id == p.Id)) pending = pending.Concat(new[] { p }).ToList();
                                }
                            }
                        }
                    }

                    foreach (var p in pending)
                    {
                        if (!p.CanRespond && _loggedUnavailableApprovals.Add(p.Id))
                        {
                            Diagnostic?.Invoke($"Approval for {cascadeId} step {p.StepIndex} ({p.Title}) cannot be answered from pod: {p.UnavailableReason}");
                        }
                    }

                    _cache[key] = (stamp, pending);
                    all.AddRange(pending);

                    // Process activity feed and state update on the UI thread
                    ProcessConversationActivity(cascadeId, trajectoryId, chatTitle, path, status, terminationReason, stepList, stepOffset);
                }
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                foreach (string key in _cache.Keys.Where(k => k.StartsWith(server.Endpoint.Id + ":", StringComparison.Ordinal)).ToArray()) 
                    _cache.Remove(key);
                Diagnostic?.Invoke("An Antigravity server is unavailable; its approvals were cleared.");
            }
        }

        foreach (string key in _cache.Keys.Where(k => !seen.Contains(k)).ToArray()) 
            _cache.Remove(key);

        _loggedUnavailableApprovals.IntersectWith(all.Select(a => a.Id));
        Updated?.Invoke(all);

        // Adaptive polling interval: 750ms when busy or waiting for approval, 3000ms when idle
        if (all.Count > 0 || hasActiveWork) return 750;
        return 3000;
    }

    private static void ProcessConversationActivity(string cascadeId, string trajectoryId, string chatTitle, string path, string status, string terminationReason, JsonElement stepList, int offset)
    {
        if (stepList.ValueKind != JsonValueKind.Array) return;

        // Parse step data on the background thread before marshaling to UI state.
        var parsedSteps = new List<StepItem>();
        int idx = offset;
        foreach (var step in stepList.EnumerateArray())
        {
            var item = ParseStepItem(step, idx);
            if (item != null)
            {
                parsedSteps.Add(item);
            }
            idx++;
        }

        var stateManager = PetStateManager.Instance;
        stateManager.RunOnUiAction(() =>
        {
            var conversation = stateManager.GetOrCreateConversation(cascadeId);
            conversation.TrajectoryId = trajectoryId;
            if (!string.IsNullOrWhiteSpace(chatTitle))
            {
                conversation.Title = chatTitle;
                conversation.ChatName = chatTitle;
            }
            if (!string.IsNullOrWhiteSpace(path))
            {
                conversation.ProjectPath = path;
                conversation.Project = Path.GetFileName(path.TrimEnd('\\', '/'));
            }

            foreach (var item in parsedSteps)
            {
                stateManager.ConversationTracker.AddOrUpdateStep(cascadeId, item, updatePriority: false);
            }

            bool wasWorking = conversation.State == PetState.Working;
            if (status == "CASCADE_RUN_STATUS_RUNNING")
            {
                conversation.State = PetState.Working;
                conversation.LastActiveTime = DateTime.UtcNow;
                stateManager.UpdatePriorityState();
            }
            else if (status == "CASCADE_RUN_STATUS_IDLE" && wasWorking)
            {
                if (terminationReason.Contains("USER_CANCELED", StringComparison.OrdinalIgnoreCase))
                {
                    conversation.State = PetState.Ready;
                    if (stateManager.SelectedConversation == conversation && stateManager.PendingApprovals.Count == 0)
                    {
                        stateManager.ResetToReady();
                    }
                    else
                    {
                        stateManager.UpdatePriorityState();
                    }
                }
                else if (terminationReason.Contains("ERROR", StringComparison.OrdinalIgnoreCase) ||
                         parsedSteps.LastOrDefault()?.Type == "CORTEX_STEP_TYPE_ERROR_MESSAGE")
                {
                    conversation.State = PetState.Error;
                    conversation.LastActiveTime = DateTime.UtcNow;
                    var errStep = parsedSteps.LastOrDefault(s => s.Type == "CORTEX_STEP_TYPE_ERROR_MESSAGE");
                    if (errStep != null && !string.IsNullOrWhiteSpace(errStep.Detail))
                    {
                        conversation.FailedErrorMessage = errStep.Detail;
                    }
                    stateManager.UpdatePriorityState();
                }
                else
                {
                    conversation.State = PetState.Done;
                    conversation.TaskEndTime = DateTime.UtcNow;
                    conversation.LastTaskFinishedTime = DateTime.UtcNow;
                    conversation.LastTaskEditedFilesCount = conversation.EditedFiles.Count;
                    conversation.LastActiveTime = DateTime.UtcNow;
                    stateManager.UpdatePriorityState();
                }
            }
        });
    }

    private static StepItem? ParseStepItem(JsonElement step, int index)
    {
        string type = NativeApproval.Text(step, "type");
        string status = NativeApproval.Text(step, "status");
        if (string.IsNullOrEmpty(type)) return null;

        var item = new StepItem
        {
            StepIndex = index,
            Type = type,
            Status = status,
            Timestamp = DateTime.UtcNow
        };

        if (step.TryGetProperty("metadata", out var meta))
        {
            if (meta.TryGetProperty("createdAt", out var created) && DateTime.TryParse(created.GetString(), out var dt))
            {
                item.Timestamp = dt;
            }
        }

        switch (type)
        {
            case "CORTEX_STEP_TYPE_VIEW_FILE":
                if (step.TryGetProperty("viewFile", out var vf))
                {
                    string uriStr = NativeApproval.Text(vf, "absolutePathUri");
                    int startLine = vf.TryGetProperty("startLine", out var sl) && sl.TryGetInt32(out var slv) ? slv : 0;
                    int endLine = vf.TryGetProperty("endLine", out var el) && el.TryGetInt32(out var elv) ? elv : 0;
                    string fileName = "";
                    if (Uri.TryCreate(uriStr, UriKind.Absolute, out var uri) && uri.IsFile)
                        fileName = Path.GetFileName(uri.LocalPath);
                    else
                        fileName = Path.GetFileName(uriStr);

                    item.Title = startLine > 0 && endLine > 0
                        ? $"Analyzed {fileName} #L{startLine}-{endLine}"
                        : $"Analyzed {fileName}";
                    item.Detail = uriStr;
                }
                break;

            case "CORTEX_STEP_TYPE_CODE_ACTION":
                if (step.TryGetProperty("codeAction", out var ca))
                {
                    string uriStr = NativeApproval.Text(ca, "absoluteUri");
                    if (string.IsNullOrEmpty(uriStr)) uriStr = NativeApproval.Text(ca, "absolutePathUri");
                    string fileName = "";
                    if (Uri.TryCreate(uriStr, UriKind.Absolute, out var uri) && uri.IsFile)
                        fileName = Path.GetFileName(uri.LocalPath);
                    else
                        fileName = Path.GetFileName(uriStr);

                    int adds = 0, dels = 0;
                    if (ca.TryGetProperty("diffStats", out var stats))
                    {
                        if (stats.TryGetProperty("additions", out var a) && a.TryGetInt32(out var av)) adds = av;
                        if (stats.TryGetProperty("deletions", out var d) && d.TryGetInt32(out var dv)) dels = dv;
                    }
                    item.Additions = adds;
                    item.Deletions = dels;
                    item.Title = $"Edited {fileName} +{adds} −{dels}";
                    item.Detail = uriStr;
                }
                break;

            case "CORTEX_STEP_TYPE_RUN_COMMAND":
                if (step.TryGetProperty("runCommand", out var rc))
                {
                    string cmd = NativeApproval.Text(rc, "commandLine");
                    if (string.IsNullOrEmpty(cmd)) cmd = NativeApproval.Text(rc, "proposedCommandLine");
                    string shell = NativeApproval.Text(rc, "shellName");
                    int? exitCode = rc.TryGetProperty("exitCode", out var ec) && ec.TryGetInt32(out var ecv) ? ecv : null;
                    item.Shell = string.IsNullOrEmpty(shell) ? "PowerShell" : shell;
                    item.ExitCode = exitCode;
                    item.Detail = cmd;
                    item.IsError = exitCode.HasValue && exitCode.Value != 0;
                    item.CommandHash = NativeApproval.ComputeHash(cmd);

                    // Check toolSummary from metadata if present
                    string summary = "";
                    if (step.TryGetProperty("metadata", out var m) && m.TryGetProperty("toolCall", out var tc) &&
                        tc.TryGetProperty("argumentsJson", out var argsStr))
                    {
                        try
                        {
                            using var argsDoc = JsonDocument.Parse(argsStr.GetString() ?? "{}");
                            if (argsDoc.RootElement.TryGetProperty("toolSummary", out var ts)) summary = ts.GetString() ?? "";
                        }
                        catch { }
                    }

                    item.Title = !string.IsNullOrEmpty(summary) ? summary : (cmd.Length > 40 ? cmd[..37] + "..." : cmd);
                }
                break;

            case "CORTEX_STEP_TYPE_GENERIC":
                if (step.TryGetProperty("metadata", out var mGen) && mGen.TryGetProperty("toolCall", out var tcGen))
                {
                    string toolName = NativeApproval.Text(tcGen, "name");
                    string summary = "";
                    if (tcGen.TryGetProperty("argumentsJson", out var argsStr) && argsStr.ValueKind == JsonValueKind.String)
                    {
                        try
                        {
                            using var argsDoc = JsonDocument.Parse(argsStr.GetString() ?? "{}");
                            if (argsDoc.RootElement.TryGetProperty("toolSummary", out var ts))
                                summary = ts.GetString() ?? "";
                            else if (toolName == "update_focus" && argsDoc.RootElement.TryGetProperty("focus", out var fc))
                                summary = fc.GetString() ?? "";
                            else if (argsDoc.RootElement.TryGetProperty("Description", out var desc))
                                summary = desc.GetString() ?? "";
                        }
                        catch { }
                    }
                    if (string.IsNullOrWhiteSpace(summary) && !string.IsNullOrWhiteSpace(toolName))
                    {
                        summary = toolName.Replace('_', ' ');
                        if (summary.Length > 1) summary = char.ToUpperInvariant(summary[0]) + summary[1..];
                    }
                    if (string.IsNullOrWhiteSpace(summary)) return null;
                    item.Title = summary;
                }
                else
                {
                    return null;
                }
                break;

            case "CORTEX_STEP_TYPE_PLANNER_RESPONSE":
                item.IsThinking = true;
                double durationSec = 0;
                if (step.TryGetProperty("metadata", out var mPlanner) && 
                    mPlanner.TryGetProperty("internalMetadata", out var intMeta) &&
                    intMeta.TryGetProperty("statusTransitions", out var trans) && trans.ValueKind == JsonValueKind.Array)
                {
                    DateTime tStart = DateTime.MinValue, tDone = DateTime.MinValue;
                    foreach (var tr in trans.EnumerateArray())
                    {
                        string s = NativeApproval.Text(tr, "updatedStatus");
                        if (s == "CORTEX_STEP_STATUS_GENERATING" && tr.TryGetProperty("timestamp", out var tsG))
                            DateTime.TryParse(tsG.GetString(), out tStart);
                        else if (s == "CORTEX_STEP_STATUS_DONE" && tr.TryGetProperty("timestamp", out var tsD))
                            DateTime.TryParse(tsD.GetString(), out tDone);
                    }
                    if (tStart > DateTime.MinValue)
                    {
                        DateTime tEnd = tDone > tStart ? tDone : DateTime.UtcNow;
                        durationSec = (tEnd - tStart).TotalSeconds;
                    }
                }
                item.ThinkingDurationSeconds = durationSec;
                if (status == "CORTEX_STEP_STATUS_GENERATING")
                {
                    item.Title = durationSec > 0 ? $"Thinking… {Math.Round(durationSec)}s" : "Thinking…";
                }
                else
                {
                    item.Title = durationSec >= 1.0 ? $"Thought for {Math.Round(durationSec)}s" : "Thought for 0s";
                }
                break;

            case "CORTEX_STEP_TYPE_ERROR_MESSAGE":
                item.IsError = true;
                item.Title = "Task failed";
                item.Detail = NativeApproval.Text(step, "error");
                if (string.IsNullOrEmpty(item.Detail) && step.TryGetProperty("errorMessage", out var em))
                    item.Detail = NativeApproval.Text(em, "error");
                break;

            default:
                return null;
        }

        return item;
    }

    public async Task<bool> RespondAsync(NativeApproval approval, bool allow)
    {
        await _gate.WaitAsync(_stop.Token);
        try
        {
            if (!approval.CanRespond || !_servers.TryGetValue(approval.ServerId, out var server) ||
                !CanRespond(server.Endpoint) || _failedResponses.Contains(approval.ServerId)) return false;

            // Fetch the whole trajectory to verify identity, step and exact target hash
            using var fresh = await server.CallAsync("GetCascadeTrajectory", new { cascadeId = approval.CascadeId }, _stop.Token);
            var trajectory = fresh.RootElement.GetProperty("trajectory");
            if (NativeApproval.Text(trajectory, "trajectoryId") != approval.TrajectoryId) return false;

            var pending = NativeApproval.Parse(trajectory.GetProperty("steps"), approval.ServerId, approval.WindowProcessId,
                approval.CascadeId, approval.TrajectoryId, approval.ProjectPath, true);

            var matched = pending.FirstOrDefault(p => p.Id == approval.Id);
            if (matched == null || matched.TargetHash != approval.TargetHash)
            {
                // Target or step changed, or already answered; race-safe rejection
                await PollAsync(_stop.Token);
                return false;
            }

            using var response = await server.CallAsync("HandleCascadeUserInteraction", approval.Response(allow), _stop.Token);

            // Confirm settlement by polling state
            for (int attempt = 0; attempt < 8; attempt++)
            {
                await Task.Delay(300, _stop.Token);
                using var state = await server.CallAsync("GetCascadeTrajectory", new { cascadeId = approval.CascadeId }, _stop.Token);
                var current = state.RootElement.GetProperty("trajectory");
                var remaining = NativeApproval.Parse(current.GetProperty("steps"), approval.ServerId, approval.WindowProcessId,
                    approval.CascadeId, NativeApproval.Text(current, "trajectoryId"), approval.ProjectPath, true);
                if (!remaining.Any(p => p.Id == approval.Id))
                {
                    await PollAsync(_stop.Token);
                    return true;
                }
            }

            _failedResponses.Add(approval.ServerId);
            Diagnostic?.Invoke("Couldn't send — answer in Antigravity");
            await PollAsync(_stop.Token);
            return false;
        }
        catch (Exception) when (!_stop.IsCancellationRequested)
        {
            _failedResponses.Add(approval.ServerId);
            Diagnostic?.Invoke("Couldn't send — answer in Antigravity");
            await PollAsync(_stop.Token);
            return false;
        }
        finally { _gate.Release(); }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _ = Task.Run(async () =>
        {
            try
            {
                if (_loop != null) await _loop;
                await _gate.WaitAsync();
                try { foreach (var server in _servers.Values) server.Dispose(); }
                finally { _gate.Release(); }
            }
            catch { }
            finally
            {
                _stop.Dispose();
                _gate.Dispose();
            }
        });
    }
}
