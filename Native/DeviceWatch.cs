using System.Runtime.InteropServices;

namespace AgyPet.Native;

// Says who is using the microphone or a camera, each time that changes. Windows tells it, so it costs nothing in between:
// sound sessions for microphones, and the camera pipeline's own reports. Neither opens the device.
// (Windows also keeps a record in the registry, under CapabilityAccessManager, but newer builds stopped writing it.)
internal sealed class DeviceWatch : IDisposable
{
    // By then whatever was going on already has been reported, so it isn't taken for news.
    public static readonly TimeSpan SettlesIn = TimeSpan.FromSeconds(1);

    private readonly object _gate = new();
    private readonly Action<List<DeviceUser>> _changed;
    private readonly Dictionary<(bool Camera, uint Process), DeviceUser> _users = new();
    private readonly Timer _tells;
    private MicSessions? _mic;
    private CameraReports? _camera;
    private uint[] _cameraUsers = Array.Empty<uint>();
    private long _uses;
    private bool _settled, _over;

    // changed runs on a thread-pool thread, for the first time after SettlesIn.
    public DeviceWatch(bool mic, bool camera, Action<List<DeviceUser>> changed)
    {
        _changed = changed;
        _tells = new Timer(_ => Tell());
        // Sound sessions only report to a thread that isn't a window's.
        ThreadPool.QueueUserWorkItem(_ =>
        {
            lock (_gate)
            {
                if (_over) return;
                try { if (mic) _mic = new MicSessions(Changed); }
                catch (Exception ex) when (ex is COMException or InvalidCastException) { Utils.CrashLog.Write("DeviceWatch mic", ex); }
                try { if (camera) _camera = new CameraReports(CameraChanged); }
                catch (Exception ex) when (ex is COMException or InvalidCastException or DllNotFoundException or EntryPointNotFoundException) { Utils.CrashLog.Write("DeviceWatch camera", ex); }
                _tells.Change(SettlesIn, Timeout.InfiniteTimeSpan);
            }
        });
    }

    // Whether any app has a camera on, for Edge light.
    public bool IsCameraOn => Volatile.Read(ref _cameraUsers).Length > 0;

    private void CameraChanged(uint[] processes)
    {
        Volatile.Write(ref _cameraUsers, processes);
        Changed();
    }

    // Called from Windows' own threads, which mustn't wait. Several changes at once are told once.
    private void Changed()
    {
        if (!Volatile.Read(ref _settled)) return;
        try { _tells.Change(20, Timeout.Infinite); } catch (ObjectDisposedException) { }
    }

    private void Tell()
    {
        List<DeviceUser> users;
        lock (_gate)
        {
            if (_over) return;
            Volatile.Write(ref _settled, true);
            var now = _cameraUsers.Select(p => (Camera: true, Process: p)).Concat((_mic?.Processes() ?? Array.Empty<uint>()).Select(p => (Camera: false, Process: p))).ToHashSet();
            foreach (var gone in _users.Keys.Where(k => !now.Contains(k)).ToList()) _users.Remove(gone);
            foreach (var use in now)
                if (!_users.ContainsKey(use) && DeviceUse.AppOf(use.Process) is { Length: > 0 } app) _users[use] = new DeviceUser(use.Camera, app, ++_uses);
            users = _users.Values.ToList();
        }
        try { _changed(users); }
        catch (Exception ex) { Utils.CrashLog.Write("DeviceWatch", ex); }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_over) return;
            _over = true;
            _tells.Dispose();
        }
        ThreadPool.QueueUserWorkItem(_ =>
        {
            lock (_gate)
            {
                try { _mic?.Dispose(); _camera?.Dispose(); }
                catch (Exception ex) when (ex is COMException or InvalidCastException) { }
                (_mic, _camera) = (null, null);
            }
        });
    }
}

// Every app with a recording session on any microphone. A session is active only while the app is really recording.
internal sealed class MicSessions : IDisposable
{
    private const int Capture = 1, ActiveDevices = 1, AllContexts = 23, ActiveSession = 1, ExpiredSession = 2;

    private readonly object _gate = new();
    private readonly Action _changed;
    private readonly IMMDeviceEnumerator _devices;
    private readonly DeviceEvents _deviceEvents;
    private readonly Timer _rebuild;
    private readonly List<(IAudioSessionManager2 Manager, NewSessions Events)> _managers = new();
    private readonly List<Session> _sessions = new();
    private bool _over;

    public MicSessions(Action changed)
    {
        _changed = changed;
        _rebuild = new Timer(_ => { Rebuild(); _changed(); });
        _devices = (IMMDeviceEnumerator)AudioDevices.CreateEnumerator();
        // A headset that's plugged in is another microphone. Its events come in bunches.
        _deviceEvents = new DeviceEvents(() => { try { _rebuild.Change(300, Timeout.Infinite); } catch (ObjectDisposedException) { } });
        _devices.RegisterEndpointNotificationCallback(_deviceEvents);
        Rebuild();
    }

    public uint[] Processes()
    {
        lock (_gate) return _sessions.Where(s => s.State == ActiveSession && s.Process != 0).Select(s => s.Process).Distinct().ToArray();
    }

    private void Rebuild()
    {
        lock (_gate)
        {
            if (_over) return;
            LetGo();
            if (_devices.EnumAudioEndpoints(Capture, ActiveDevices, out var microphones) < 0) return;
            microphones.GetCount(out uint count);
            for (uint i = 0; i < count; i++)
            {
                if (microphones.Item(i, out var microphone) < 0) continue;
                var iid = typeof(IAudioSessionManager2).GUID;
                if (microphone.Activate(ref iid, AllContexts, 0, out object made) >= 0 && made is IAudioSessionManager2 manager)
                {
                    var events = new NewSessions(session => ThreadPool.QueueUserWorkItem(_ => { Track(session); _changed(); }));
                    manager.RegisterSessionNotification(events);
                    _managers.Add((manager, events));
                    // Asking for the count is also what makes Windows report new sessions.
                    if (manager.GetSessionEnumerator(out var existing) >= 0)
                    {
                        existing.GetCount(out int sessions);
                        for (int j = 0; j < sessions; j++)
                            if (existing.GetSession(j, out object session) >= 0) Track(session);
                        Marshal.ReleaseComObject(existing);
                    }
                }
                Marshal.ReleaseComObject(microphone);
            }
            Marshal.ReleaseComObject(microphones);
        }
    }

    private void Track(object made)
    {
        lock (_gate)
        {
            if (_over || made is not IAudioSessionControl2 control) return;
            // Windows' own session, for system sounds, has no process.
            if (control.GetProcessId(out uint process) < 0 || process == 0) { Marshal.ReleaseComObject(made); return; }
            var session = new Session(control, process, this);
            control.RegisterAudioSessionNotification(session);
            if (control.GetState(out int state) >= 0) session.State = state;
            _sessions.Add(session);
        }
    }

    private void StateChanged(Session session)
    {
        _changed();
        if (session.State != ExpiredSession) return;
        // Windows forbids letting go of a session from inside its own event.
        ThreadPool.QueueUserWorkItem(_ => { lock (_gate) if (_sessions.Remove(session)) session.LetGo(); });
    }

    private void LetGo()
    {
        foreach (var session in _sessions) session.LetGo();
        _sessions.Clear();
        foreach (var (manager, events) in _managers) { manager.UnregisterSessionNotification(events); Marshal.ReleaseComObject(manager); }
        _managers.Clear();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_over) return;
            _over = true;
            _rebuild.Dispose();
            LetGo();
            _devices.UnregisterEndpointNotificationCallback(_deviceEvents);
            Marshal.ReleaseComObject(_devices);
        }
    }

    private sealed class Session(IAudioSessionControl2 control, uint process, MicSessions owner) : IAudioSessionEvents
    {
        public readonly uint Process = process;
        public volatile int State;

        public void LetGo()
        {
            control.UnregisterAudioSessionNotification(this);
            Marshal.ReleaseComObject(control);
        }

        public int OnStateChanged(int state) { State = state; owner.StateChanged(this); return 0; }
        public int OnSessionDisconnected(int reason) => OnStateChanged(ExpiredSession);
        public int OnDisplayNameChanged(nint name, nint context) => 0;
        public int OnIconPathChanged(nint path, nint context) => 0;
        public int OnSimpleVolumeChanged(float volume, int muted, nint context) => 0;
        public int OnChannelVolumeChanged(uint channels, nint volumes, uint changed, nint context) => 0;
        public int OnGroupingParamChanged(nint grouping, nint context) => 0;
    }

    private sealed class NewSessions(Action<object> created) : IAudioSessionNotification
    {
        public int OnSessionCreated(object session) { created(session); return 0; }
    }

    private sealed class DeviceEvents(Action changed) : IMMNotificationClient
    {
        public int OnDeviceStateChanged(nint id, int state) { changed(); return 0; }
        public int OnDeviceAdded(nint id) { changed(); return 0; }
        public int OnDeviceRemoved(nint id) { changed(); return 0; }
        public int OnDefaultDeviceChanged(int flow, int role, nint id) => 0;
        public int OnPropertyValueChanged(nint id, PropertyKey key) => 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid Group; public int Id; }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IMMDeviceCollection devices);
        void _GetDefaultAudioEndpoint(); void _GetDevice();
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection { [PreserveSig] int GetCount(out uint count); [PreserveSig] int Item(uint index, out IMMDevice device); }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object made);
    }

    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMNotificationClient
    {
        [PreserveSig] int OnDeviceStateChanged(nint id, int state);
        [PreserveSig] int OnDeviceAdded(nint id);
        [PreserveSig] int OnDeviceRemoved(nint id);
        [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, nint id);
        [PreserveSig] int OnPropertyValueChanged(nint id, PropertyKey key);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        void _GetAudioSessionControl(); void _GetSimpleAudioVolume();
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        [PreserveSig] int RegisterSessionNotification(IAudioSessionNotification events);
        [PreserveSig] int UnregisterSessionNotification(IAudioSessionNotification events);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionNotification { [PreserveSig] int OnSessionCreated([MarshalAs(UnmanagedType.IUnknown)] object session); }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        void _GetDisplayName(); void _SetDisplayName(); void _GetIconPath(); void _SetIconPath(); void _GetGroupingParam(); void _SetGroupingParam();
        [PreserveSig] int RegisterAudioSessionNotification(IAudioSessionEvents events);
        [PreserveSig] int UnregisterAudioSessionNotification(IAudioSessionEvents events);
        void _GetSessionIdentifier(); void _GetSessionInstanceIdentifier();
        [PreserveSig] int GetProcessId(out uint process);
    }

    [ComImport, Guid("24918ACC-64B3-37C1-8CA9-74A66E9957A8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEvents
    {
        [PreserveSig] int OnDisplayNameChanged(nint name, nint context);
        [PreserveSig] int OnIconPathChanged(nint path, nint context);
        [PreserveSig] int OnSimpleVolumeChanged(float volume, int muted, nint context);
        [PreserveSig] int OnChannelVolumeChanged(uint channels, nint volumes, uint changed, nint context);
        [PreserveSig] int OnGroupingParamChanged(nint grouping, nint context);
        [PreserveSig] int OnStateChanged(int state);
        [PreserveSig] int OnSessionDisconnected(int reason);
    }
}

// Every app with a camera on, from the camera pipeline itself.
internal sealed class CameraReports : IDisposable
{
    [DllImport("mfplat.dll")] private static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat.dll")] private static extern int MFShutdown();
    [DllImport("mfsensorgroup.dll")] private static extern int MFCreateSensorActivityMonitor(IMFSensorActivitiesReportCallback callback, out IMFSensorActivityMonitor monitor);

    private readonly IMFSensorActivityMonitor _monitor;

    public CameraReports(Action<uint[]> changed)
    {
        Marshal.ThrowExceptionForHR(MFStartup(0x20070, 1 /* without the network part */));
        int made = MFCreateSensorActivityMonitor(new Reports(changed), out _monitor);
        if (made >= 0) made = _monitor.Start();
        if (made >= 0) return;
        MFShutdown();
        Marshal.ThrowExceptionForHR(made);
    }

    public void Dispose()
    {
        _monitor.Stop();
        Marshal.ReleaseComObject(_monitor);
        MFShutdown();
    }

    private sealed class Reports(Action<uint[]> changed) : IMFSensorActivitiesReportCallback
    {
        // Each report has every camera and who is using it.
        public int OnActivitiesReport(IMFSensorActivitiesReport report)
        {
            var users = new HashSet<uint>();
            if (report.GetCount(out uint cameras) < 0) return 0;
            for (uint i = 0; i < cameras; i++)
            {
                if (report.GetActivityReport(i, out var camera) < 0 || camera.GetProcessCount(out uint processes) < 0) continue;
                for (uint j = 0; j < processes; j++)
                    if (camera.GetProcessActivity(j, out var use) >= 0 && use.GetStreamingState(out int on) >= 0 && on != 0 && use.GetProcessId(out uint process) >= 0)
                        users.Add(process);
            }
            changed(users.ToArray());
            return 0;
        }
    }

    [ComImport, Guid("D0CEF145-B3F4-4340-A2E5-7A5080CA05CB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFSensorActivityMonitor { [PreserveSig] int Start(); [PreserveSig] int Stop(); }

    [ComImport, Guid("DE5072EE-DBE3-46DC-8A87-B6F631194751"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFSensorActivitiesReportCallback { [PreserveSig] int OnActivitiesReport(IMFSensorActivitiesReport report); }

    [ComImport, Guid("683F7A5E-4A19-43CD-B1A9-DBF4AB3F7777"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFSensorActivitiesReport
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetActivityReport(uint index, out IMFSensorActivityReport report);
    }

    [ComImport, Guid("3E8C4BE1-A8C2-4528-90DE-2851BDE5FEAD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFSensorActivityReport
    {
        void _GetFriendlyName(); void _GetSymbolicLink();
        [PreserveSig] int GetProcessCount(out uint count);
        [PreserveSig] int GetProcessActivity(uint index, out IMFSensorProcessActivity use);
    }

    [ComImport, Guid("39DC7F4A-B141-4719-813C-A7F46162A2B8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFSensorProcessActivity
    {
        [PreserveSig] int GetProcessId(out uint process);
        [PreserveSig] int GetStreamingState(out int on);
    }
}
