using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DictationProbe;

// How long the default microphone takes from "open" to the first sound. The sound itself is never read.
internal static unsafe class MicTiming
{
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator { void _EnumAudioEndpoints(); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device); }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice { [PreserveSig] int Activate(in Guid iid, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object client); }

    [ComImport, Guid("726778CD-F60A-4EDA-82DE-E47610CD78AA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioClient2
    {
        [PreserveSig] int Initialize(int shareMode, uint flags, long buffer, long period, nint format, nint session);
        void _GetBufferSize(); void _GetStreamLatency(); void _GetCurrentPadding(); void _IsFormatSupported(); [PreserveSig] int GetMixFormat(out nint format); void _GetDevicePeriod();
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        void _Reset(); void _SetEventHandle();
        [PreserveSig] int GetService(in Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        void _IsOffloadCapable();
        [PreserveSig] int SetClientProperties(in ClientProperties properties);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioCaptureClient { [PreserveSig] int GetBuffer(out nint data, out uint frames, out uint flags, out ulong devicePosition, out ulong time);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames); }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct WaveFormat { public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort BlockAlign, Bits, Extra; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ClientProperties { public uint Size; public int Offload, Category, Options; }

    // Opened as 16 kHz mono with half a second of room, not started.
    public static (IAudioClient2, IAudioCaptureClient) Open(int category, int options)
    {
        var enumerator = (IMMDeviceEnumerator)AgyPet.Native.AudioDevices.CreateEnumerator();
        Check(enumerator.GetDefaultAudioEndpoint(1, 0, out var device), "find microphone");
        Check(device.Activate(typeof(IAudioClient2).GUID, 23, 0, out object o), "activate");
        var client = (IAudioClient2)o;
        Check(client.SetClientProperties(new ClientProperties { Size = (uint)sizeof(ClientProperties), Category = category, Options = options }), "setup");
        var format = new WaveFormat { Tag = 3, Channels = 1, Rate = 16000, BytesPerSecond = 64000, BlockAlign = 4, Bits = 32 };
        Check(client.Initialize(0, 0x88000000, 5_000_000, 0, (nint)(&format), 0), "open at 16 kHz mono");
        Check(client.GetService(typeof(IAudioCaptureClient).GUID, out object c), "capture");
        return (client, (IAudioCaptureClient)c);
    }

    private static void Check(int hr, string what) { if (hr < 0) throw new InvalidOperationException($"Microphone, {what}: 0x{hr:X8}"); }

    // "missed" is what matters: how long after the key press the first recorded moment is, however late it arrives.
    public static void Run(int times)
    {
        foreach (var (name, prepared, raw, native) in new[] {
            ("open on key press", false, false, false), ("same, raw", false, true, false), ("same, microphone's own format", false, false, true),
            ("prepared, start on key press", true, false, false), ("prepared, raw", true, true, false) })
        {
            var missed = new List<double>(); var arrived = new List<double>();
            for (int i = 0; i < times; i++)
            {
                try { var (m, a) = Once(prepared, raw, native); missed.Add(m); arrived.Add(a); }
                catch (InvalidOperationException ex) { Console.WriteLine($"{name}: {ex.Message}"); break; }
                Thread.Sleep(500);
            }
            if (missed.Count > 0) Console.WriteLine($"{name}: missed {string.Join(" ", missed.Select(m => m.ToString("F0")))} ms, first arrived {string.Join(" ", arrived.Select(m => m.ToString("F0")))} ms");
        }
    }

    private static (double Missed, double Arrived) Once(bool prepared, bool raw, bool native)
    {
        long pressed = Stopwatch.GetTimestamp();
        var enumerator = (IMMDeviceEnumerator)AgyPet.Native.AudioDevices.CreateEnumerator();
        Check(enumerator.GetDefaultAudioEndpoint(1, 0, out var device), "find microphone");
        Check(device.Activate(typeof(IAudioClient2).GUID, 23, 0, out object o), "activate");
        var client = (IAudioClient2)o;
        if (raw) Check(client.SetClientProperties(new ClientProperties { Size = (uint)sizeof(ClientProperties), Options = 1 }), "raw");
        // 16 kHz mono float: Windows converts from whatever the microphone gives.
        var format = new WaveFormat { Tag = 3, Channels = 1, Rate = 16000, BytesPerSecond = 64000, BlockAlign = 4, Bits = 32 };
        const uint autoConvert = 0x80000000, goodConversion = 0x08000000;
        if (native) { Check(client.GetMixFormat(out nint own), "format"); Check(client.Initialize(0, 0, 2_000_000, 0, own, 0), "open"); Marshal.FreeCoTaskMem(own); }
        else Check(client.Initialize(0, autoConvert | goodConversion, 2_000_000, 0, (nint)(&format), 0), "open at 16 kHz mono");
        Check(client.GetService(typeof(IAudioCaptureClient).GUID, out object c), "capture");
        var capture = (IAudioCaptureClient)c;
        if (prepared) { Thread.Sleep(300); pressed = Stopwatch.GetTimestamp(); }
        Check(client.Start(), "start");
        uint frames = 0;
        var clock = Stopwatch.StartNew();
        while (frames == 0 && clock.ElapsedMilliseconds < 4000) { Check(capture.GetNextPacketSize(out frames), "read"); if (frames == 0) Thread.Sleep(1); }
        if (frames == 0) throw new InvalidOperationException("no sound arrived");
        double arrived = Stopwatch.GetElapsedTime(pressed).TotalMilliseconds;
        Check(capture.GetBuffer(out _, out frames, out _, out _, out ulong time), "time"); // Only the timestamp is used.
        capture.ReleaseBuffer(frames);
        double missed = time / 10_000.0 - pressed * 1000.0 / Stopwatch.Frequency;
        client.Stop();
        Marshal.FinalReleaseComObject(capture); Marshal.FinalReleaseComObject(client);
        return (missed, arrived);
    }
}
