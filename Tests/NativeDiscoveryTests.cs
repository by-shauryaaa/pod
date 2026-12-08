using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AgyPet.Models;
using AgyPet.Native;

namespace AgyPet.Tests;

internal static class NativeDiscoveryTests
{
    private sealed class FakeServer : INativeServer
    {
        public NativeEndpoint Endpoint { get; }
        public bool Responded { get; private set; }
        private readonly Func<string, object, JsonDocument> _handler;

        public FakeServer(NativeEndpoint endpoint, Func<string, object, JsonDocument> handler)
        {
            Endpoint = endpoint;
            _handler = handler;
        }

        public Task<JsonDocument> CallAsync(string method, object payload, CancellationToken ct)
        {
            if (method == "HandleCascadeUserInteraction") Responded = true;
            return Task.FromResult(_handler(method, payload));
        }

        public void Dispose() { }
    }

    public static async Task RunAsync(Action<bool, string> check)
    {
        // 1. Path and token helpers
        check(NativeApi.IsAllowedServerPath(@"C:\Users\u\AppData\Local\Programs\Antigravity\resources\bin\language_server.exe"), "Allows Antigravity path");
        check(NativeApi.IsAllowedServerPath(@"C:\Program Files\Antigravity IDE\resources\bin\language_server.exe"), "Allows Antigravity IDE path");
        check(!NativeApi.IsAllowedServerPath(@"C:\Other\language_server.exe"), "Rejects unrelated language_server.exe path");
        check(NativeApi.ExtractCsrfToken("server.exe --csrf_token \"abc-123\" --port 9") == "abc-123", "Extracts quoted CSRF token");
        check(NativeApi.ExtractCsrfToken("server.exe --csrf_token xyz") == "xyz", "Extracts unquoted CSRF token");
        check(NativeApi.ExtractCsrfToken("server.exe --port 9") == null, "Returns null when token missing");

        // 2. Off switch skips discovery completely
        int offCalls = 0;
        using (var offMon = new NativeApprovalMonitor(
            () => false,
            _ => { Interlocked.Increment(ref offCalls); return Task.FromResult(Array.Empty<NativeEndpoint>()); },
            null,
            null))
        {
            offMon.Start();
            await Task.Delay(120);
        }
        check(offCalls == 0, "Discovery is skipped while Antigravity is disabled");

        // 3. Discovery backoff + keeps existing healthy server approvals intact on discovery failure
        var fakeEndpoint = new NativeEndpoint(4242, 4240, "test-tok", "123:456", [50001]);
        string tempCap = Path.Combine(Path.GetTempPath(), $"agpod-cap-{Guid.NewGuid():N}.json");
        string? prevCapOverride = NativeApprovalMonitor.CapabilityPathOverride;
        NativeApprovalMonitor.CapabilityPathOverride = tempCap;
        try
        {
            File.WriteAllText(tempCap, JsonSerializer.Serialize(new { binaryId = fakeEndpoint.BinaryId, permission = true }));

            DateTime clock = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
            int discoverAttempt = 0;
            var approvalClearedCount = 0;
            var firstApproval = new TaskCompletionSource<NativeApproval>(TaskCreationOptions.RunContinuationsAsynchronously);
            var secondDiscoverEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseSecondDiscover = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            bool allowInteraction = false;

            using var mon = new NativeApprovalMonitor(
                () => true,
                async ct =>
                {
                    int attempt = Interlocked.Increment(ref discoverAttempt);
                    if (attempt == 1) return [fakeEndpoint];
                    if (attempt == 2) throw new IOException("Transient lookup failure");
                    if (attempt == 3)
                    {
                        secondDiscoverEntered.TrySetResult();
                        await releaseSecondDiscover.Task.WaitAsync(ct);
                    }
                    return [fakeEndpoint];
                },
                ep => new FakeServer(ep, (method, _) =>
                {
                    if (method == "GetAllCascadeTrajectories")
                    {
                        return JsonDocument.Parse("""{"trajectorySummaries":{"c1":{"status":"CASCADE_RUN_STATUS_WAITING","trajectoryId":"t1","summary":"Test","stepCount":1}}}""");
                    }
                    if (method == "GetCascadeTrajectorySteps" || method == "GetCascadeTrajectory")
                    {
                        string stepStatus = allowInteraction ? "CORTEX_STEP_STATUS_DONE" : "CORTEX_STEP_STATUS_WAITING";
                        var stepObj = new[]
                        {
                            new
                            {
                                status = stepStatus,
                                requestedInteraction = new
                                {
                                    permission = new
                                    {
                                        resource = new { action = "command", target = "echo hi" },
                                        actionDescription = "Run command"
                                    }
                                }
                            }
                        };
                        return JsonDocument.Parse(JsonSerializer.Serialize(new
                        {
                            steps = stepObj,
                            trajectory = new { trajectoryId = "t1", steps = stepObj }
                        }));
                    }
                    if (method == "HandleCascadeUserInteraction")
                    {
                        allowInteraction = true;
                        return JsonDocument.Parse("{}");
                    }
                    return JsonDocument.Parse("{}");
                }),
                () => clock);

            IReadOnlyList<NativeApproval> latest = [];
            mon.Updated += items =>
            {
                latest = items;
                if (items.Count > 0) firstApproval.TrySetResult(items[0]);
                else approvalClearedCount++;
            };

            mon.Start();
            var pending = await firstApproval.Task.WaitAsync(TimeSpan.FromSeconds(5));
            check(discoverAttempt == 1, "Initial discovery ran once");

            // Advance clock past 20s to trigger failing attempt 2
            clock = clock.AddSeconds(21);
            await Task.Delay(950);
            check(discoverAttempt == 2, "Second discovery triggered after 20s");
            check(latest.Count == 1 && approvalClearedCount == 0, "Healthy server approval stays intact when discovery fails");

            // Advance only 1s (< 3s backoff): must not retry yet
            clock = clock.AddSeconds(1);
            await Task.Delay(950);
            check(discoverAttempt == 2, "Discovery respects 3s failure backoff");

            // Advance past 3s backoff: enters attempt 3 and blocks outside _gate
            clock = clock.AddSeconds(3);
            await secondDiscoverEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            // RespondAsync must succeed immediately without waiting for releaseSecondDiscover
            var respondTask = mon.RespondAsync(pending, true);
            var finished = await Task.WhenAny(respondTask, Task.Delay(TimeSpan.FromSeconds(2)));
            check(finished == respondTask && await respondTask, "RespondAsync completes while discovery is blocked");

            releaseSecondDiscover.TrySetResult();
        }
        finally
        {
            NativeApprovalMonitor.CapabilityPathOverride = prevCapOverride;
            if (File.Exists(tempCap)) File.Delete(tempCap);
        }

        Console.WriteLine("NativeDiscovery and NativeApprovalMonitor backoff/gate tests passed.");
    }
}
