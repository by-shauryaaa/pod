using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AgyPet.Native;

public sealed record NativeEndpoint(int ProcessId, int WindowProcessId, string Token, string BinaryId, int[] Ports)
{
    public string Id => $"{ProcessId}:{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Token)))[..16]}";
}

public interface INativeServer : IDisposable
{
    NativeEndpoint Endpoint { get; }
    Task<JsonDocument> CallAsync(string method, object payload, CancellationToken ct);
}

public sealed class NativeApi : INativeServer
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

    public static Task<NativeEndpoint[]> DiscoverAsync(CancellationToken ct) =>
        Task.Run(() => DiscoverSync(ct), ct);

    private static NativeEndpoint[] DiscoverSync(CancellationToken ct)
    {
        var processes = EnumerateLanguageServers(ct);
        if (processes.Count == 0) return [];

        var hubs = ReadDaemonHubs();
        var tcpPortsByPid = QueryLoopbackListenerPorts();
        var result = new List<NativeEndpoint>(processes.Count);

        foreach (var proc in processes)
        {
            ct.ThrowIfCancellationRequested();

            string? exePath = TryGetProcessImagePath(proc.ProcessId);
            if (!IsAllowedServerPath(exePath)) continue;

            string? token = null;
            var ports = new List<int>();
            if (hubs.TryGetValue(proc.ProcessId, out var hub))
            {
                token = hub.Token;
                foreach (int port in hub.Ports)
                {
                    if (!ports.Contains(port)) ports.Add(port);
                }
            }

            if (string.IsNullOrWhiteSpace(token))
            {
                // Token and command line stay in memory only; never log them.
                token = ExtractCsrfToken(TryGetProcessCommandLine(proc.ProcessId));
            }
            if (string.IsNullOrWhiteSpace(token)) continue;

            if (tcpPortsByPid.TryGetValue(proc.ProcessId, out var tcpPorts))
            {
                foreach (int port in tcpPorts)
                {
                    if (!ports.Contains(port)) ports.Add(port);
                }
            }

            try
            {
                var file = new FileInfo(exePath!);
                if (!file.Exists) continue;
                string binaryId = $"{file.Length}:{file.LastWriteTimeUtc.Ticks}";
                result.Add(new NativeEndpoint(proc.ProcessId, proc.ParentProcessId, token, binaryId, ports.ToArray()));
            }
            catch
            {
                // Process exited or binary inaccessible between enumeration and stat.
            }
        }

        return result.ToArray();
    }

    internal static bool IsAllowedServerPath(string? exePath) =>
        !string.IsNullOrWhiteSpace(exePath) &&
        (exePath.EndsWith(@"\Antigravity\resources\bin\language_server.exe", StringComparison.OrdinalIgnoreCase) ||
         exePath.EndsWith(@"\Antigravity IDE\resources\bin\language_server.exe", StringComparison.OrdinalIgnoreCase));

    internal static string? ExtractCsrfToken(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return null;
        var match = Regex.Match(commandLine, @"--csrf_token\s+(\S+)");
        if (!match.Success) return null;
        string token = match.Groups[1].Value.Trim('"');
        return string.IsNullOrWhiteSpace(token) ? null : token;
    }

    private sealed record HubEntry(string Token, int[] Ports);

    private static Dictionary<int, HubEntry> ReadDaemonHubs()
    {
        var hubs = new Dictionary<int, HubEntry>();
        try
        {
            string daemonDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".gemini", "antigravity", "daemon");
            if (!Directory.Exists(daemonDir)) return hubs;

            foreach (string path in Directory.EnumerateFiles(daemonDir, "hub_*.json"))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(path));
                    var root = doc.RootElement;
                    if (!root.TryGetProperty("pid", out var pidProp) || !pidProp.TryGetInt32(out int pid) || pid <= 0)
                        continue;
                    if (!root.TryGetProperty("csrfToken", out var tokProp) || tokProp.ValueKind != JsonValueKind.String)
                        continue;
                    string? token = tokProp.GetString();
                    if (string.IsNullOrWhiteSpace(token)) continue;

                    var ports = new List<int>(2);
                    if (root.TryGetProperty("httpsPort", out var httpsProp) && httpsProp.TryGetInt32(out int httpsPort) && httpsPort > 0)
                        ports.Add(httpsPort);
                    if (root.TryGetProperty("httpPort", out var httpProp) && httpProp.TryGetInt32(out int httpPort) && httpPort > 0 && !ports.Contains(httpPort))
                        ports.Add(httpPort);

                    hubs[pid] = new HubEntry(token, ports.ToArray());
                }
                catch { }
            }
        }
        catch { }
        return hubs;
    }

    private readonly record struct ServerProcessCandidate(int ProcessId, int ParentProcessId);

    private static List<ServerProcessCandidate> EnumerateLanguageServers(CancellationToken ct)
    {
        var list = new List<ServerProcessCandidate>();
        IntPtr snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return list;
        try
        {
            var entry = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
            if (!Process32FirstW(snap, ref entry)) return list;
            do
            {
                ct.ThrowIfCancellationRequested();
                if (string.Equals(entry.szExeFile, "language_server.exe", StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(new ServerProcessCandidate((int)entry.th32ProcessID, (int)entry.th32ParentProcessID));
                }
            }
            while (Process32NextW(snap, ref entry));
        }
        finally
        {
            CloseHandle(snap);
        }
        return list;
    }

    private static string? TryGetProcessImagePath(int pid)
    {
        IntPtr handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var buffer = new char[1024];
            uint size = (uint)buffer.Length;
            if (!QueryFullProcessImageNameW(handle, 0, buffer, ref size) || size == 0) return null;
            return new string(buffer, 0, (int)size);
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static string? TryGetProcessCommandLine(int pid)
    {
        IntPtr handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            int size = 512;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                IntPtr mem = Marshal.AllocHGlobal(size);
                try
                {
                    int status = NtQueryInformationProcess(handle, ProcessCommandLineInformation, mem, size, out int needed);
                    if (status == 0)
                    {
                        var us = Marshal.PtrToStructure<UNICODE_STRING>(mem);
                        if (us.Buffer == IntPtr.Zero || us.Length == 0) return null;
                        return Marshal.PtrToStringUni(us.Buffer, us.Length / 2);
                    }
                    if ((uint)status is 0xC0000004 or 0xC0000023 && needed > size)
                    {
                        size = needed;
                        continue;
                    }
                    return null;
                }
                finally
                {
                    Marshal.FreeHGlobal(mem);
                }
            }
            return null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static Dictionary<int, List<int>> QueryLoopbackListenerPorts()
    {
        var byPid = new Dictionary<int, List<int>>();
        QueryTcpFamily(AF_INET, isV6: false, byPid);
        QueryTcpFamily(AF_INET6, isV6: true, byPid);
        return byPid;
    }

    private static void QueryTcpFamily(int addressFamily, bool isV6, Dictionary<int, List<int>> byPid)
    {
        int size = 0;
        uint err = GetExtendedTcpTable(IntPtr.Zero, ref size, false, addressFamily, TCP_TABLE_OWNER_PID_ALL, 0);
        if (err != ERROR_INSUFFICIENT_BUFFER || size <= 0) return;

        for (int attempt = 0; attempt < 2; attempt++)
        {
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                err = GetExtendedTcpTable(buffer, ref size, false, addressFamily, TCP_TABLE_OWNER_PID_ALL, 0);
                if (err == ERROR_INSUFFICIENT_BUFFER) continue;
                if (err != 0) return;

                int count = Marshal.ReadInt32(buffer);
                IntPtr rowPtr = IntPtr.Add(buffer, 4);
                int rowSize = isV6 ? Marshal.SizeOf<MIB_TCP6ROW_OWNER_PID>() : Marshal.SizeOf<MIB_TCPROW_OWNER_PID>();

                for (int i = 0; i < count; i++)
                {
                    if (!isV6)
                    {
                        var row = Marshal.PtrToStructure<MIB_TCPROW_OWNER_PID>(rowPtr);
                        // Build 26300 reports some listeners as state 0 instead of Listen (2).
                        if ((row.dwState == 0 || row.dwState == MIB_TCP_STATE_LISTEN) &&
                            row.dwRemotePort == 0 &&
                            row.dwLocalAddr == LoopbackV4NetworkOrder)
                        {
                            AddPidPort(byPid, (int)row.dwOwningPid, NetworkToHostPort(row.dwLocalPort));
                        }
                    }
                    else
                    {
                        var row = Marshal.PtrToStructure<MIB_TCP6ROW_OWNER_PID>(rowPtr);
                        if ((row.dwState == 0 || row.dwState == MIB_TCP_STATE_LISTEN) &&
                            row.dwRemotePort == 0 &&
                            IsLoopbackV6(row.ucLocalAddr))
                        {
                            AddPidPort(byPid, (int)row.dwOwningPid, NetworkToHostPort(row.dwLocalPort));
                        }
                    }
                    rowPtr = IntPtr.Add(rowPtr, rowSize);
                }
                return;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    private static void AddPidPort(Dictionary<int, List<int>> byPid, int pid, int port)
    {
        if (port <= 0) return;
        if (!byPid.TryGetValue(pid, out var list))
        {
            list = new List<int>(2);
            byPid[pid] = list;
        }
        if (!list.Contains(port)) list.Add(port);
    }

    private static int NetworkToHostPort(uint rawPort) =>
        (int)(((rawPort & 0xFF) << 8) | ((rawPort >> 8) & 0xFF));

    private static bool IsLoopbackV6(byte[] addr)
    {
        if (addr == null || addr.Length != 16) return false;
        for (int i = 0; i < 15; i++) if (addr[i] != 0) return false;
        return addr[15] == 1;
    }

    private const uint TH32CS_SNAPPROCESS = 0x00000002;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const int ProcessCommandLineInformation = 60;
    private const int AF_INET = 2;
    private const int AF_INET6 = 23;
    private const int TCP_TABLE_OWNER_PID_ALL = 5;
    private const uint ERROR_INSUFFICIENT_BUFFER = 122;
    private const uint MIB_TCP_STATE_LISTEN = 2;
    private const uint LoopbackV4NetworkOrder = 0x0100007F; // 127.0.0.1

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UNICODE_STRING
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_TCPROW_OWNER_PID
    {
        public uint dwState;
        public uint dwLocalAddr;
        public uint dwLocalPort;
        public uint dwRemoteAddr;
        public uint dwRemotePort;
        public uint dwOwningPid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_TCP6ROW_OWNER_PID
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] ucLocalAddr;
        public uint dwLocalScopeId;
        public uint dwLocalPort;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] ucRemoteAddr;
        public uint dwRemoteScopeId;
        public uint dwRemotePort;
        public uint dwState;
        public uint dwOwningPid;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, [Out] char[] lpExeName, ref uint lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr processHandle, int processInformationClass, IntPtr processInformation, int processInformationLength, out int returnLength);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int pdwSize, [MarshalAs(UnmanagedType.Bool)] bool bOrder, int ulAf, int tableClass, uint reserved);

    public void Dispose() => _http.Dispose();
}
