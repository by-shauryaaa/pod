using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace AgyPet.Native;

public sealed record NativeEndpoint(int ProcessId, int WindowProcessId, string Token, string BinaryId, int[] Ports)
{
    public string Id => $"{ProcessId}:{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Token)))[..16]}";
}

public sealed class NativeApi : IDisposable
{
    private readonly HttpClient _http;
    public NativeEndpoint Endpoint { get; }
    private string? _baseUrl;
    public NativeApi(NativeEndpoint endpoint)
    {
        Endpoint = endpoint;
        _http = new HttpClient(new HttpClientHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            // Antigravity issues its own certificate. Requests stay on the exact
            // loopback endpoint discovered from this process; never follow redirects.
            ServerCertificateCustomValidationCallback = (message, _, _, _) =>
                message.RequestUri?.Host == "127.0.0.1"
        }) { Timeout = TimeSpan.FromSeconds(5) };
    }

    public async Task<JsonDocument> CallAsync(string method, object payload, CancellationToken ct)
    {
        if (_baseUrl != null) return await SendAsync(_baseUrl, method, payload, ct);
        // Only discover with a read RPC. Never retry a mutation on other listeners.
        foreach (int port in Endpoint.Ports)
        {
            foreach (string scheme in new[] { "https", "http" })
            {
                string url = $"{scheme}://127.0.0.1:{port}/exa.language_server_pb.LanguageServerService/";
                try
                {
                    using var probe = await SendAsync(url, "GetAllCascadeTrajectories", new { }, ct);
                    if (!probe.RootElement.TryGetProperty("trajectorySummaries", out _)) continue;
                    _baseUrl = url;
                    break;
                }
                catch (Exception) when (!ct.IsCancellationRequested) { }
            }
            if (_baseUrl != null) break;
        }
        if (_baseUrl == null) throw new IOException("Antigravity local API unavailable.");
        return await SendAsync(_baseUrl, method, payload, ct);
    }

    private async Task<JsonDocument> SendAsync(string url, string method, object payload, CancellationToken ct)
    {
        if (!url.StartsWith("https://127.0.0.1:", StringComparison.Ordinal) && !url.StartsWith("http://127.0.0.1:", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Non-loopback destination rejected.");
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, url + method);
        request.Headers.Add("x-codeium-csrf-token", Endpoint.Token);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var response = await _http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
    }

    public static async Task<NativeEndpoint[]> DiscoverAsync(CancellationToken ct)
    {
        // Process metadata stays in memory. Do not log the command line or token.
        const string script = """
        $ErrorActionPreference='Stop'
        $daemonDir = Join-Path $env:USERPROFILE '.gemini\antigravity\daemon'
        $hubs = @{}
        if (Test-Path -LiteralPath $daemonDir) {
            Get-ChildItem -LiteralPath $daemonDir -Filter 'hub_*.json' -File -ErrorAction SilentlyContinue | ForEach-Object {
                try {
                    $h = Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json
                    if ($h -and $h.pid -and $h.csrfToken) {
                        $hubs[[int]$h.pid] = $h
                    }
                } catch {}
            }
        }
        $items=@(Get-CimInstance Win32_Process -Filter "Name = 'language_server.exe'" | ForEach-Object {
            $p=$_
            if ($p.ExecutablePath -notlike '*\Antigravity\resources\bin\language_server.exe' -and
                $p.ExecutablePath -notlike '*\Antigravity IDE\resources\bin\language_server.exe') { return }
            $token = $null
            $hubPorts = @()
            if ($hubs.ContainsKey([int]$p.ProcessId)) {
                $h = $hubs[[int]$p.ProcessId]
                $token = [string]$h.csrfToken
                if ($h.httpsPort -and [int]$h.httpsPort -gt 0) { $hubPorts += [int]$h.httpsPort }
                if ($h.httpPort -and [int]$h.httpPort -gt 0) { $hubPorts += [int]$h.httpPort }
            } elseif ($p.CommandLine -match '--csrf_token\s+(\S+)') {
                $token = $Matches[1].Trim('"')
            }
            if (-not $token) { return }
            # Loopback listeners. Some Windows builds (26300) report a listener's state as 0 instead of Listen (2).
            $tcpPorts=@(Get-NetTCPConnection -OwningProcess $p.ProcessId -ErrorAction SilentlyContinue | Where-Object { $_.LocalAddress -in '127.0.0.1','::1' -and $_.RemotePort -eq 0 -and [int]$_.State -in 0,2 } | Select-Object -ExpandProperty LocalPort -Unique)
            $ports = @($hubPorts + $tcpPorts | Select-Object -Unique)
            $file=Get-Item -LiteralPath $p.ExecutablePath
            [pscustomobject]@{ProcessId=[int]$p.ProcessId; WindowProcessId=[int]$p.ParentProcessId; Token=$token; BinaryId=($file.Length.ToString()+':'+$file.LastWriteTimeUtc.Ticks.ToString()); Ports=$ports}
        })
        ConvertTo-Json -InputObject $items -Depth 5 -Compress
        """;
        var info = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.ArgumentList.Add("-NoProfile");
        info.ArgumentList.Add("-NonInteractive");
        info.ArgumentList.Add("-EncodedCommand");
        info.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
        using var process = Process.Start(info) ?? throw new IOException("Cannot discover Antigravity.");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            var outputTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var errorTask = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            string output = await outputTask;
            _ = await errorTask;
            if (process.ExitCode != 0) throw new IOException("Antigravity process discovery failed.");
            if (string.IsNullOrWhiteSpace(output)) return [];
            return JsonSerializer.Deserialize<NativeEndpoint[]>(output) ?? [];
        }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
    }

    public void Dispose() => _http.Dispose();
}
