using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DictationProbe;

// How long the default microphone takes from "open" to the first sound. The sound itself is never read.
internal static unsafe class MicTiming
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class DeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator { void _EnumAudioEndpoints(); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device); }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice { [PreserveSig] int Activate(in Guid iid, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object client); }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint flags, long buffer, long period, in WaveFormat format, nint session);
        void _GetBufferSize(); void _GetStreamLatency(); void _GetCurrentPadding(); void _IsFormatSupported(); void _GetMixFormat(); void _GetDevicePeriod();
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        void _Reset(); void _SetEventHandle();
        [PreserveSig] int GetService(in Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient { void _GetBuffer(); void _ReleaseBuffer(); [PreserveSig] int GetNextPacketSize(out uint frames); }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct WaveFormat { public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort BlockAlign, Bits, Extra; }

    public static void Run(int times)
    {
        for (int i = 0; i < times; i++)
        {
            var clock = Stopwatch.StartNew();
            var enumerator = (IMMDeviceEnumerator)new DeviceEnumerator();
            Check(enumerator.GetDefaultAudioEndpoint(1, 0, out var device), "find microphone");
            Check(device.Activate(typeof(IAudioClient).GUID, 23, 0, out object o), "activate");
            var client = (IAudioClient)o;
            // 16 kHz mono float: Windows converts from whatever the microphone gives.
            var format = new WaveFormat { Tag = 3, Channels = 1, Rate = 16000, BytesPerSecond = 64000, BlockAlign = 4, Bits = 32 };
            const uint autoConvert = 0x80000000, goodConversion = 0x08000000;
            Check(client.Initialize(0, autoConvert | goodConversion, 2_000_000, 0, format, 0), "open at 16 kHz mono");
            Check(client.GetService(typeof(IAudioCaptureClient).GUID, out object c), "capture");
            var capture = (IAudioCaptureClient)c;
            double opened = clock.Elapsed.TotalMilliseconds;
            Check(client.Start(), "start");
            uint frames = 0;
            while (frames == 0 && clock.ElapsedMilliseconds < 5000) { Check(capture.GetNextPacketSize(out frames), "read"); if (frames == 0) Thread.Sleep(1); }
            Console.WriteLine($"mic {i + 1}: opened {opened:F0} ms, first sound {clock.Elapsed.TotalMilliseconds:F0} ms{(frames == 0 ? " (none arrived)" : "")}");
            client.Stop();
            Marshal.FinalReleaseComObject(capture); Marshal.FinalReleaseComObject(client);
            Thread.Sleep(700);
        }
        static void Check(int hr, string what) { if (hr < 0) throw new InvalidOperationException($"Microphone, {what}: 0x{hr:X8}"); }
    }
}
