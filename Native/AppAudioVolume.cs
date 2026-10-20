using System.Runtime.InteropServices;

namespace AgyPet.Native;

public sealed record AppVolume(int Percent, bool Muted);

// Reads (never changes) an app's volume in the Windows volume mixer: the default output device's audio
// sessions, filtered by process. Hand-written Core Audio interop; every COM object is released per call.
public static class AppAudioVolume
{
    // Returns null when no audio session matches. Several matches (a browser's audio process plus others):
    // an active session wins, else the first.
    public static AppVolume? Read(Func<string, string?, bool> isAppProcess)
    {
        object? enumeratorObject = null, managerObject = null;
        IMMDevice? device = null;
        IAudioSessionEnumerator? sessions = null;
        try
        {
            enumeratorObject = new MMDeviceEnumerator();
            var enumerator = (IMMDeviceEnumerator)enumeratorObject;
            if (enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out device) != 0 || device == null) return null;
            var iid = typeof(IAudioSessionManager2).GUID;
            if (device.Activate(ref iid, 0x17 /* CLSCTX_ALL */, IntPtr.Zero, out managerObject) != 0) return null;
            if (((IAudioSessionManager2)managerObject).GetSessionEnumerator(out sessions) != 0 || sessions == null) return null;
            sessions.GetCount(out int count);
            AppVolume? fallback = null;
            var names = new Dictionary<uint, (string Name, string? Family)>();
            for (int i = 0; i < count; i++)
            {
                if (sessions.GetSession(i, out var control) != 0 || control == null) continue;
                try
                {
                    var session = (IAudioSessionControl2)control;
                    if (session.GetProcessId(out uint pid) != 0 || pid == 0) continue;
                    if (!names.TryGetValue(pid, out var process)) names[pid] = process = AppWindows.Describe(pid);
                    if (process.Name.Length == 0 || !isAppProcess(process.Name, process.Family)) continue;
                    var volume = (ISimpleAudioVolume)control;
                    if (volume.GetMasterVolume(out float level) != 0 || volume.GetMute(out bool muted) != 0) continue;
                    var result = new AppVolume((int)Math.Round(Math.Clamp(level, 0f, 1f) * 100), muted);
                    if (session.GetState(out int state) == 0 && state == 1 /* AudioSessionStateActive */) return result;
                    fallback ??= result;
                }
                finally { Marshal.ReleaseComObject(control); }
            }
            return fallback;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException) { return null; }
        finally
        {
            if (sessions != null) Marshal.ReleaseComObject(sessions);
            if (managerObject != null) Marshal.ReleaseComObject(managerObject);
            if (device != null) Marshal.ReleaseComObject(device);
            if (enumeratorObject != null) Marshal.ReleaseComObject(enumeratorObject);
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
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

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, IntPtr context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute(int mute, IntPtr context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
