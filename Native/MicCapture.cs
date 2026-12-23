using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using AgyPet.Modules.Dictation;

namespace AgyPet.Native;

// Records the default microphone as 16 kHz mono. It is opened ahead of time but not started, so nothing is heard until
// Start, and a start then takes a few milliseconds instead of a tenth of a second. Sound only ever lives in memory.
public sealed unsafe class MicCapture : IDictationMic, IDisposable
{
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator { void _EnumAudioEndpoints(); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device); }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(in Guid iid, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object client);
        void _OpenPropertyStore();
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("726778CD-F60A-4EDA-82DE-E47610CD78AA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient2
    {
        [PreserveSig] int Initialize(int shareMode, uint flags, long buffer, long period, in WaveFormat format, nint session);
        void _GetBufferSize(); void _GetStreamLatency(); void _GetCurrentPadding(); void _IsFormatSupported(); void _GetMixFormat(); void _GetDevicePeriod();
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(nint handle);
        [PreserveSig] int GetService(in Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        void _IsOffloadCapable();
        [PreserveSig] int SetClientProperties(in ClientProperties properties);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out nint data, out uint frames, out uint flags, out ulong position, out ulong time);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct WaveFormat { public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort BlockAlign, Bits, Extra; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ClientProperties { public uint Size; public int Offload, Category, Options; }

    private const int AccessDenied = unchecked((int)0x80070005), Capture = 1, ConsoleRole = 0, AllContexts = 23, SpeechSound = 9;
    private const uint EventDriven = 0x00040000, GoodConversion = 0x08000000, AutoConvert = 0x80000000, Silent = 2;
    private const int BatchSamples = 800; // 50 ms

    private readonly Action<Action> _post;
    private readonly Thread _thread;
    private readonly ConcurrentQueue<Action> _commands = new();
    private readonly AutoResetEvent _commandReady = new(false), _soundReady = new(false);
    private readonly List<float> _batch = new();
    private IAudioClient2? _client;
    private IAudioCaptureClient? _capture;
    private string? _deviceId;
    private int _lastId, _recording, _starting;
    private volatile bool _closing;

    // post runs an action on the thread that wants the events.
    public MicCapture(Action<Action> post)
    {
        _post = post;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Microphone", Priority = ThreadPriority.AboveNormal };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
        Send(() => TryOpen());
    }

    public event Action<int, float[]>? Heard;
    public event Action<int, DictationProblem>? Failed;

    public int Start()
    {
        int id = ++_lastId;
        Send(() => StartNow(id));
        return id;
    }

    public void Stop(int id, Action done) => Send(() =>
    {
        if (_recording == id) { Read(); Flush(); StopNow(); }
        _post(done);
    });

    public void Discard(int id) => Send(() => { if (_recording == id) { StopNow(); _batch.Clear(); } });

    private void Send(Action command) { _commands.Enqueue(command); _commandReady.Set(); }

    private void Loop()
    {
        var handles = new WaitHandle[] { _commandReady, _soundReady };
        while (!_closing)
        {
            WaitHandle.WaitAny(handles);
            // A driver can fail in any way it likes; that must end a recording, never pod.
            try
            {
                while (_commands.TryDequeue(out var command)) command();
                if (_recording != 0) Read();
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidOperationException)
            {
                int id = _starting != 0 ? _starting : _recording;
                _recording = _starting = 0;
                if (id != 0) Fail(id, ex.HResult);
            }
        }
        StopNow();
        Close();
    }

    private void StartNow(int id)
    {
        if (_recording != 0) StopNow();
        _starting = id;
        _batch.Clear();
        _soundReady.Reset();
        // Headphones may have been plugged in since it was opened.
        int hr = _client != null && _deviceId == DefaultDevice(out _) ? _client.Start() : -1;
        if (hr < 0)
        {
            hr = TryOpen();
            if (hr >= 0) hr = _client!.Start();
        }
        _starting = 0;
        if (hr >= 0) { _recording = id; return; }
        Fail(id, hr);
    }

    private void Fail(int id, int hr)
    {
        Close();
        var problem = hr == AccessDenied ? DictationProblem.MicrophoneBlocked : DictationProblem.NoMicrophone;
        _post(() => Failed?.Invoke(id, problem));
    }

    private static string? DefaultDevice(out IMMDevice? device)
    {
        device = null;
        var enumerator = (IMMDeviceEnumerator)AudioDevices.CreateEnumerator();
        try { return enumerator.GetDefaultAudioEndpoint(Capture, ConsoleRole, out device) >= 0 && device.GetId(out string id) >= 0 ? id : null; }
        finally { Marshal.ReleaseComObject(enumerator); }
    }

    private int TryOpen()
    {
        Close();
        // Windows' speech setup lowers the noise yet starts at once. Its normal setup loses the first 0.3 s, and raw sound is so
        // noisy that a soft voice comes out as the wrong words. See scripts/Test-Microphone.ps1.
        int hr = Open(forSpeech: true);
        return hr >= 0 || hr == AccessDenied ? hr : Open(forSpeech: false);
    }

    private int Open(bool forSpeech)
    {
        _deviceId = DefaultDevice(out var device);
        if (device == null) return -1;
        int hr = device.Activate(typeof(IAudioClient2).GUID, AllContexts, 0, out object client);
        Marshal.ReleaseComObject(device);
        if (hr < 0) return hr;
        _client = (IAudioClient2)client;
        if (forSpeech) hr = _client.SetClientProperties(new ClientProperties { Size = (uint)sizeof(ClientProperties), Category = SpeechSound });
        var format = new WaveFormat { Tag = 3, Channels = 1, Rate = SpeechGate.SampleRate, BytesPerSecond = SpeechGate.SampleRate * 4, BlockAlign = 4, Bits = 32 };
        if (hr >= 0) hr = _client.Initialize(0, EventDriven | AutoConvert | GoodConversion, 5_000_000, 0, format, 0);
        if (hr >= 0) hr = _client.SetEventHandle(_soundReady.SafeWaitHandle.DangerousGetHandle());
        object? capture = null;
        if (hr >= 0) hr = _client.GetService(typeof(IAudioCaptureClient).GUID, out capture);
        if (hr < 0) { Close(); return hr; }
        _capture = (IAudioCaptureClient)capture!;
        return hr;
    }

    private void Read()
    {
        if (_capture == null) return;
        int hr;
        while ((hr = _capture.GetNextPacketSize(out uint waiting)) >= 0 && waiting > 0)
        {
            if ((hr = _capture.GetBuffer(out nint data, out uint frames, out uint flags, out _, out _)) < 0) break;
            var sound = new ReadOnlySpan<float>((void*)data, (int)frames);
            if ((flags & Silent) != 0) for (int i = 0; i < frames; i++) _batch.Add(0);
            else foreach (float s in sound) _batch.Add(float.IsFinite(s) ? s : 0);
            _capture.ReleaseBuffer(frames);
        }
        if (hr < 0) { int id = _recording; _recording = 0; Fail(id, hr); return; } // unplugged while talking
        if (_batch.Count >= BatchSamples) Flush();
    }

    private void Flush()
    {
        if (_batch.Count == 0) return;
        int id = _recording;
        float[] sound = _batch.ToArray();
        _batch.Clear();
        _post(() => Heard?.Invoke(id, sound));
    }

    private void StopNow()
    {
        if (_recording == 0) return;
        _recording = 0;
        _client?.Stop();
        _client?.Reset();
    }

    private void Close()
    {
        if (_capture != null) Marshal.FinalReleaseComObject(_capture);
        if (_client != null) Marshal.FinalReleaseComObject(_client);
        (_capture, _client, _deviceId) = (null, null, null);
    }

    public void Dispose()
    {
        _closing = true;
        _commandReady.Set();
        _thread.Join(1000);
    }
}
