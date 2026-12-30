using System.Runtime.InteropServices;

namespace AgyPet.Native;

// The output device's master (system) volume. Muted when the device is muted or the app's own session is.
public sealed record OutputVolume(int Percent, bool Muted);

// What the expanded Music card shows about audio output: the volume of the device the app plays on and that
// device's name. Without a matched app session, both describe the default output device.
// Active: the app is making sound there now. Otherwise it's where the app played last, or the default output.
public sealed record AppAudio(OutputVolume? Volume, string? Device, string? DeviceId = null, bool Active = false)
{
    public static AppAudio None { get; } = new(null, null, null);
}

// Reads (never changes) where an app's audio goes: every active output device's sessions, filtered by process, so an
// app routed to a non-default device (Settings → Sound → Volume mixer) is found there. Hand-written Core Audio interop;
// every COM object is released per call.
public static partial class AppAudioVolume
{
    private static readonly Dictionary<string, string> DeviceNames = new(StringComparer.Ordinal);

    // Several matches (a browser's audio process plus others): an active session wins, else the first.
    public static AppAudio Read(Func<string, string?, bool>? isAppProcess)
    {
        object? enumeratorObject = null;
        IMMDeviceCollection? devices = null;
        try
        {
            enumeratorObject = AudioDevices.CreateEnumerator();
            var enumerator = (IMMDeviceEnumerator)enumeratorObject;
            var fallback = AppAudio.None;
            if (enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var defaultDevice) == 0 && defaultDevice != null)
            {
                try { fallback = Describe(defaultDevice, appMuted: false); }
                finally { Marshal.ReleaseComObject(defaultDevice); }
            }
            if (isAppProcess == null) return fallback;
            if (enumerator.EnumAudioEndpoints(0 /* eRender */, 1 /* DEVICE_STATE_ACTIVE */, out devices) != 0 || devices == null)
                return fallback;

            devices.GetCount(out uint count);
            AppAudio? inactive = null;
            var processes = new Dictionary<uint, (string Name, string? Family)>();
            for (uint i = 0; i < count; i++)
            {
                if (devices.Item(i, out var device) != 0 || device == null) continue;
                try
                {
                    var match = FindSession(device, isAppProcess, processes);
                    if (match == null || (inactive != null && !match.Value.Active)) continue;
                    var audio = Describe(device, match.Value.Muted);
                    if (match.Value.Active) return audio with { Active = true };
                    inactive = audio;
                }
                finally { Marshal.ReleaseComObject(device); }
            }
            return inactive ?? fallback;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException) { return AppAudio.None; }
        finally
        {
            if (devices != null) Marshal.ReleaseComObject(devices);
            if (enumeratorObject != null) Marshal.ReleaseComObject(enumeratorObject);
        }
    }

    public static bool SetDeviceVolume(string deviceId, int percent, bool unmute)
    {
        if (string.IsNullOrEmpty(deviceId)) return false;
        object? enumeratorObject = null;
        IMMDevice? device = null;
        object? endpointObject = null;
        try
        {
            enumeratorObject = AudioDevices.CreateEnumerator();
            var enumerator = (IMMDeviceEnumerator)enumeratorObject;
            if (enumerator.GetDevice(deviceId, out device) != 0 || device == null) return false;
            var iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, 0x17 /* CLSCTX_ALL */, IntPtr.Zero, out endpointObject) != 0 || endpointObject is not IAudioEndpointVolume endpoint)
                return false;
            float scalar = Math.Clamp(percent, 0, 100) / 100f;
            endpoint.SetMasterVolumeLevelScalar(scalar, IntPtr.Zero);
            if (unmute) endpoint.SetMute(0, IntPtr.Zero);
            return true;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException) { return false; }
        finally
        {
            if (endpointObject != null) Marshal.ReleaseComObject(endpointObject);
            if (device != null) Marshal.ReleaseComObject(device);
            if (enumeratorObject != null) Marshal.ReleaseComObject(enumeratorObject);
        }
    }

    // The device's master volume and name; app mute (from its mixer session) also shows as muted.
    private static AppAudio Describe(IMMDevice device, bool appMuted)
    {
        object? endpointObject = null;
        try
        {
            OutputVolume? volume = null;
            var iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, 0x17 /* CLSCTX_ALL */, IntPtr.Zero, out endpointObject) == 0 && endpointObject is IAudioEndpointVolume endpoint
                && endpoint.GetMasterVolumeLevelScalar(out float level) == 0 && endpoint.GetMute(out bool deviceMuted) == 0)
                volume = new OutputVolume((int)Math.Round(Math.Clamp(level, 0f, 1f) * 100), deviceMuted || appMuted);
            string? deviceId = null;
            if (device.GetId(out string? id) == 0) deviceId = id;
            return new AppAudio(volume, NameOf(device), deviceId);
        }
        finally { if (endpointObject != null) Marshal.ReleaseComObject(endpointObject); }
    }

    // Whether the app has a session on this device, whether it's playing (active), and whether the app is muted there.
    private static (bool Muted, bool Active)? FindSession(IMMDevice device, Func<string, string?, bool> isAppProcess,
        Dictionary<uint, (string Name, string? Family)> processes)
    {
        object? managerObject = null;
        IAudioSessionEnumerator? sessions = null;
        try
        {
            var iid = typeof(IAudioSessionManager2).GUID;
            if (device.Activate(ref iid, 0x17 /* CLSCTX_ALL */, IntPtr.Zero, out managerObject) != 0) return null;
            if (((IAudioSessionManager2)managerObject).GetSessionEnumerator(out sessions) != 0 || sessions == null) return null;
            sessions.GetCount(out int count);
            (bool, bool)? first = null;
            for (int i = 0; i < count; i++)
            {
                if (sessions.GetSession(i, out var control) != 0 || control == null) continue;
                try
                {
                    var session = (IAudioSessionControl2)control;
                    if (session.GetProcessId(out uint pid) != 0 || pid == 0) continue;
                    if (!processes.TryGetValue(pid, out var process)) processes[pid] = process = AppWindows.Describe(pid);
                    if (process.Name.Length == 0 || !isAppProcess(process.Name, process.Family)) continue;
                    bool muted = ((ISimpleAudioVolume)control).GetMute(out bool appMuted) == 0 && appMuted;
                    if (session.GetState(out int state) == 0 && state == 1 /* AudioSessionStateActive */) return (muted, true);
                    first ??= (muted, false);
                }
                finally { Marshal.ReleaseComObject(control); }
            }
            return first;
        }
        finally
        {
            if (sessions != null) Marshal.ReleaseComObject(sessions);
            if (managerObject != null) Marshal.ReleaseComObject(managerObject);
        }
    }

    // The device's friendly name ("Headphones (Qualcomm(R) Aqstic(TM) Audio)"), cached by endpoint ID.
    private static string? NameOf(IMMDevice device)
    {
        if (device.GetId(out string? id) != 0 || id == null) return null;
        lock (DeviceNames) { if (DeviceNames.TryGetValue(id, out string? cached)) return cached; }
        if (device.OpenPropertyStore(0 /* STGM_READ */, out var store) != 0 || store == null) return null;
        var value = new PropVariant();
        try
        {
            var key = new PropertyKey { FormatId = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), PropertyId = 14 }; // PKEY_Device_FriendlyName
            if (store.GetValue(ref key, out value) != 0 || value.Type != 31 /* VT_LPWSTR */ || value.Pointer == IntPtr.Zero) return null;
            string? name = Marshal.PtrToStringUni(value.Pointer);
            if (string.IsNullOrWhiteSpace(name)) return null;
            lock (DeviceNames) DeviceNames[id] = name;
            return name;
        }
        finally
        {
            PropVariantClear(ref value);
            Marshal.ReleaseComObject(store);
        }
    }

    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid FormatId; public int PropertyId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Type;
        public ushort Reserved1, Reserved2, Reserved3;
        public IntPtr Pointer;
        public IntPtr Pointer2;
    }


    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string endpointId, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string? id);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, int flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, int flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    // IAudioSessionControl's methods come first in the vtable; only the getters used here are typed.
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out IntPtr name);
        [PreserveSig] int SetDisplayName(IntPtr name, IntPtr context);
        [PreserveSig] int GetIconPath(out IntPtr path);
        [PreserveSig] int SetIconPath(IntPtr path, IntPtr context);
        [PreserveSig] int GetGroupingParam(out Guid grouping);
        [PreserveSig] int SetGroupingParam(IntPtr grouping, IntPtr context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr events);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr events);
        [PreserveSig] int GetSessionIdentifier(out IntPtr id);
        [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
        [PreserveSig] int GetProcessId(out uint processId);
    }

    // Only the getters are called; the setters are typed loosely to keep the vtable order.
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, IntPtr context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, IntPtr context);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, IntPtr context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, IntPtr context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute(int mute, IntPtr context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, IntPtr context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute(int mute, IntPtr context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
