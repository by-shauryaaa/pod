using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AgyPet.Boost;

// An app's volume in the Windows volume mixer, as far as saving it and putting it back needs.
internal interface IAppVolume
{
    string Id { get; }
    bool TryGet(out float level);
    bool TrySet(float level);
}

// One entry in the volume mixer. An app can have several. Id holds the output and the app's file path, so it stays the same when the app
// is opened again; Instance is only this one.
internal sealed class AppSession(object control, uint processId, string deviceId, string id, string instance, int state) : IAppVolume
{
    private readonly ISimpleAudioVolume _volume = (ISimpleAudioVolume)control;
    public uint ProcessId => processId;
    public string DeviceId => deviceId;
    public string Id => id;
    public string Instance => instance;
    public bool Playing => state == 1;
    public bool Expired => state == 2;
    public bool TryGet(out float level) => _volume.GetMasterVolume(out level) >= 0;
    public bool TrySet(float level) => _volume.SetMasterVolume(level, 0) >= 0;
    public bool Muted => _volume.GetMute(out int muted) >= 0 && muted != 0;
    public float Peak => control is IAudioMeterInformation meter && meter.GetPeakValue(out float peak) >= 0 ? peak : 0;
    public void Release() => Marshal.ReleaseComObject(control);
}

internal sealed class BoostAudioException(string what, int code) : Exception($"{what}: 0x{code:X8}")
{
    // The output was unplugged or changed, or Windows audio restarted.
    public bool OutputLost => (uint)code is 0x88890004 or 0x88890026 or 0x88890010 or 0x8889000F or 0x80070490;
}

// Windows' audio, as far as volume boost needs it. Every Windows object is released as soon as it isn't needed: left to .NET they pile up.
internal static unsafe class BoostAudio
{
    public const uint Discontinuity = 1, Silent = 2;
    private const uint EventDriven = 0x00040000, Loopback = 0x00020000, AutoConvert = 0x80000000, GoodConversion = 0x08000000;

    [DllImport("Mmdevapi.dll", ExactSpelling = true)]
    private static extern int ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string path, in Guid iid, nint parameters,
        [MarshalAs(UnmanagedType.Interface)] IActivateHandler handler, [MarshalAs(UnmanagedType.Interface)] out IActivateOperation operation);
    [DllImport("avrt.dll", CharSet = CharSet.Unicode)] private static extern nint AvSetMmThreadCharacteristicsW(string task, ref uint index);

    [StructLayout(LayoutKind.Sequential)] private struct LoopbackParameters { public int Type; public uint ProcessId; public int Mode; }
    [StructLayout(LayoutKind.Sequential)] private struct BlobVariant { public ushort Type, A, B, C; public uint Size; public nint Data; }

    private sealed class Handler : IActivateHandler, IAgileObject
    {
        public readonly ManualResetEventSlim Done = new();
        public int ActivateCompleted(IActivateOperation operation) { Done.Set(); return 0; }
    }

    public static void Check(int result, string what) { if (result < 0) throw new BoostAudioException(what, result); }
    public static void Release(object? windowsObject) { if (windowsObject != null) Marshal.ReleaseComObject(windowsObject); }

    // Windows gives this thread its turn on time, even when the PC is busy.
    public static void MakeSoundThread() { uint task = 0; AvSetMmThreadCharacteristicsW("Pro Audio", ref task); }

    private static IMMDeviceEnumerator Enumerator() =>
        (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new("BCDE0395-E52F-467C-8E3D-C4579291692E"))!)!;

    private static T Activate<T>(string deviceId)
    {
        IMMDeviceEnumerator enumerator = Enumerator(); IMMDevice? device = null;
        try
        {
            Check(enumerator.GetDevice(deviceId, out device), "find output");
            Check(device.Activate(typeof(T).GUID, 23, 0, out object result), "open output");
            return (T)result;
        }
        finally { Release(device); Release(enumerator); }
    }

    // Capture and playback both run at the output's own rate, as 32-bit float.
    public static uint RateOf(string deviceId)
    {
        var client = Activate<IAudioClient>(deviceId);
        try
        {
            Check(client.GetMixFormat(out nint format), "output format");
            uint rate = ((WaveFormat*)format)->Rate;
            Marshal.FreeCoTaskMem(format);
            return rate;
        }
        finally { Release(client); }
    }

    // Everything one process and its children play, after their volume in the mixer.
    public static IAudioClient OpenApp(uint processId, uint rate, nint ready)
    {
        var loopback = new LoopbackParameters { Type = 1, ProcessId = processId, Mode = 0 /* with children */ };
        var variant = new BlobVariant { Type = 65 /* VT_BLOB */, Size = (uint)sizeof(LoopbackParameters), Data = (nint)(&loopback) };
        var handler = new Handler();
        Check(ActivateAudioInterfaceAsync("VAD\\Process_Loopback", typeof(IAudioClient).GUID, (nint)(&variant), handler, out var operation), "ask for app sound");
        try
        {
            if (!handler.Done.Wait(5000)) throw new TimeoutException("Windows didn't answer the request for the app's sound");
            Check(operation.GetActivateResult(out int result, out object? activated), "get app sound");
            Check(result, "get app sound");
            var client = (IAudioClient)activated!;
            Check(client.Initialize(0, Loopback | EventDriven | AutoConvert | GoodConversion, 2_000_000, 0, WaveFormat.StereoFloat(rate), 0), "set up app sound");
            Check(client.SetEventHandle(ready), "app sound event");
            return client;
        }
        finally { Release(operation); }
    }

    public static IAudioClient OpenPlayback(string deviceId, uint rate, nint ready)
    {
        var client = Activate<IAudioClient>(deviceId);
        Check(client.Initialize(0, EventDriven | AutoConvert | GoodConversion, 2_000_000, 0, WaveFormat.StereoFloat(rate), 0), "set up playback");
        Check(client.SetEventHandle(ready), "playback event");
        return client;
    }

    public static T Service<T>(IAudioClient client) { Check(client.GetService(typeof(T).GUID, out object service), "audio service"); return (T)service; }

    public static IAudioSessionManager2 ManagerOf(string deviceId) => Activate<IAudioSessionManager2>(deviceId);

    // The mixer entries of one output. The caller releases each one it gets.
    public static List<AppSession> Sessions(IAudioSessionManager2 manager, string deviceId, Func<uint, bool>? wanted = null)
    {
        var found = new List<AppSession>();
        Check(manager.GetSessionEnumerator(out var sessions), "list apps");
        try
        {
            sessions.GetCount(out int count);
            for (int i = 0; i < count; i++)
            {
                if (sessions.GetSession(i, out object session) < 0) continue;
                var control = (IAudioSessionControl2)session;
                if (control.GetProcessId(out uint pid) == 0 && pid != 0 && (wanted == null || wanted(pid)) && control.GetState(out int state) >= 0
                    && control.GetSessionIdentifier(out string id) >= 0 && control.GetSessionInstanceIdentifier(out string instance) >= 0)
                    found.Add(new(session, pid, deviceId, id, instance, state));
                else Release(session);
            }
        }
        finally { Release(sessions); }
        return found;
    }

    // The mixer entries of every connected output, or every microphone. The caller releases each one it gets.
    public static List<AppSession> AllSessions(bool microphones = false)
    {
        var found = new List<AppSession>();
        IMMDeviceEnumerator enumerator = Enumerator(); IMMDeviceCollection? devices = null;
        try
        {
            Check(enumerator.EnumAudioEndpoints(microphones ? 1 : 0, 1, out devices), "list outputs");
            devices.GetCount(out int count);
            for (int i = 0; i < count; i++)
            {
                IMMDevice? device = null; object? manager = null;
                try
                {
                    if (devices.Item(i, out device) < 0 || device.GetId(out string id) < 0) continue;
                    if (device.Activate(typeof(IAudioSessionManager2).GUID, 23, 0, out manager) < 0) continue;
                    found.AddRange(Sessions((IAudioSessionManager2)manager, id));
                }
                catch (BoostAudioException) { } // This output just went away.
                finally { Release(manager); Release(device); }
            }
        }
        finally { Release(devices); Release(enumerator); }
        return found;
    }
}

// Whether a process belongs to an app: the app's own process, or one it started. Browsers play sound from a child process.
internal sealed class ProcessFamily(uint root)
{
    private readonly Dictionary<uint, bool> _known = new() { [root] = true };

    public bool Contains(uint processId) { lock (_known) return Find(processId); }

    private bool Find(uint processId)
    {
        if (_known.TryGetValue(processId, out bool member)) return member;
        var parents = Parents();
        uint at = processId;
        for (int step = 0; step < 16 && at != 0 && at != root; step++) at = parents.GetValueOrDefault(at);
        return _known[processId] = at == root;
    }

    private static Dictionary<uint, uint> Parents()
    {
        var parents = new Dictionary<uint, uint>();
        nint list = CreateToolhelp32Snapshot(2 /* processes */, 0);
        if (list == -1) return parents;
        var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
        for (bool more = Process32FirstW(list, ref entry); more; more = Process32NextW(list, ref entry)) parents[entry.ProcessId] = entry.ParentId;
        CloseHandle(list);
        return parents;
    }

    public static bool Running(uint processId)
    {
        try { using var process = Process.GetProcessById((int)processId); return !process.HasExited; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return true; } // Not allowed to look, so it's there.
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, ProcessId; public nint Heap; public uint Module, Threads, ParentId; public int Priority; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File;
    }
    [DllImport("kernel32.dll")] private static extern nint CreateToolhelp32Snapshot(uint flags, uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern bool Process32FirstW(nint list, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern bool Process32NextW(nint list, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct WaveFormat
{
    public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort BlockAlign, Bits, Extra;
    public static WaveFormat StereoFloat(uint rate) => new() { Tag = 3, Channels = 2, Rate = rate, BytesPerSecond = rate * 8, BlockAlign = 8, Bits = 32 };
}

// Methods that aren't used only keep their place in the list.
[ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioClient
{
    [PreserveSig] int Initialize(int shareMode, uint flags, long buffer, long period, in WaveFormat format, nint session);
    [PreserveSig] int GetBufferSize(out uint frames);
    void _GetStreamLatency();
    [PreserveSig] int GetCurrentPadding(out uint frames);
    void _IsFormatSupported();
    [PreserveSig] int GetMixFormat(out nint format);
    void _GetDevicePeriod();
    [PreserveSig] int Start();
    [PreserveSig] int Stop();
    void _Reset();
    [PreserveSig] int SetEventHandle(nint handle);
    [PreserveSig] int GetService(in Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
}

[ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioCaptureClient
{
    [PreserveSig] int GetBuffer(out nint data, out uint frames, out uint flags, out ulong position, out ulong time);
    [PreserveSig] int ReleaseBuffer(uint frames);
    [PreserveSig] int GetNextPacketSize(out uint frames);
}

[ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioRenderClient
{
    [PreserveSig] int GetBuffer(uint frames, out nint data);
    [PreserveSig] int ReleaseBuffer(uint frames, uint flags);
}

[ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISimpleAudioVolume
{
    [PreserveSig] int SetMasterVolume(float level, nint context);
    [PreserveSig] int GetMasterVolume(out float level);
    [PreserveSig] int SetMute(int mute, nint context);
    [PreserveSig] int GetMute(out int muted);
}

[ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioMeterInformation { [PreserveSig] int GetPeakValue(out float peak); }

[ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionControl2
{
    [PreserveSig] int GetState(out int state);
    void _GetDisplayName(); void _SetDisplayName(); void _GetIconPath(); void _SetIconPath(); void _GetGroupingParam(); void _SetGroupingParam();
    void _Register(); void _Unregister();
    [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
    [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
    [PreserveSig] int GetProcessId(out uint processId);
}

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IMMDeviceCollection devices);
    [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceCollection { [PreserveSig] int GetCount(out int count); [PreserveSig] int Item(int index, out IMMDevice device); }

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    [PreserveSig] int Activate(in Guid iid, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    void _OpenPropertyStore();
    [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
}

[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionManager2
{
    void _GetControl(); void _GetVolume();
    [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    [PreserveSig] int RegisterSessionNotification(IAudioSessionNotification notification);
    [PreserveSig] int UnregisterSessionNotification(IAudioSessionNotification notification);
}

[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionEnumerator
{
    [PreserveSig] int GetCount(out int count);
    [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
}

[ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionNotification { [PreserveSig] int OnSessionCreated(nint session); }

[ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IActivateOperation { [PreserveSig] int GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object? activated); }

[ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IActivateHandler { [PreserveSig] int ActivateCompleted(IActivateOperation operation); }

[ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAgileObject { }
