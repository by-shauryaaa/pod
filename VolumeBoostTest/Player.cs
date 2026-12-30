using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using AgyPet.Boost;

namespace VolumeBoostTest;

// A pretend music player: a separate program that plays a very quiet test sound until its input closes. "late" starts a second sound, with
// its own entry in the mixer, when told to: what a browser does when another tab starts playing.
internal sealed unsafe class Player : IDisposable
{
    public const double Tone = 997;
    private readonly Process _process;
    public uint ProcessId => (uint)_process.Id;
    public string DeviceId { get; }

    public Player(string sound, double loudness, string? device = null)
    {
        _process = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "BoostTestPlayer.exe"),
            ["player", sound, loudness.ToString(CultureInfo.InvariantCulture), device ?? ""]) { RedirectStandardInput = true, UseShellExecute = false })!;
        var clock = Stopwatch.StartNew(); string? found;
        while ((found = Look(all => all.FirstOrDefault(s => s.Playing)?.DeviceId)) == null)
        {
            if (clock.ElapsedMilliseconds > 8000 || _process.HasExited) throw new InvalidOperationException("The test player didn't start");
            Thread.Sleep(50);
        }
        DeviceId = found;
        Thread.Sleep(300);
    }

    private T Look<T>(Func<List<AppSession>, T> read)
    {
        var all = BoostAudio.AllSessions();
        try { return read(all.Where(s => s.ProcessId == ProcessId).ToList()); }
        finally { foreach (var s in all) s.Release(); }
    }

    // The volume in the mixer.
    public float Level
    {
        get => Look(all => all.Count > 0 && all[0].TryGet(out float level) ? level : -1);
        set => Look(all => { foreach (var s in all) s.TrySet(value); return 0; });
    }
    public string Levels => Look(all => string.Join(" and ", all.Select(s => s.TryGet(out float level) ? $"{level:P1}" : "?")));

    public void PlaySecondSound() { _process.StandardInput.Write('2'); _process.StandardInput.Flush(); }
    public void Kill() { _process.Kill(); _process.WaitForExit(); }
    public void Dispose() { if (!_process.HasExited) { _process.StandardInput.Close(); if (!_process.WaitForExit(2000)) Kill(); } _process.Dispose(); }

    public static float[] Chirp(uint rate)
    {
        var chirp = new float[rate / 25]; // 40 ms, 500 to 4000 Hz
        for (int i = 0; i < chirp.Length; i++)
        {
            double t = (double)i / rate, length = 0.04;
            chirp[i] = (float)(Math.Sin(2 * Math.PI * (500 * t + 3500 * t * t / (2 * length))) * Math.Pow(Math.Sin(Math.PI * t / length), 2));
        }
        return chirp;
    }

    public static void Play(string sound, float loudness, string? device)
    {
        using var closing = new ManualResetEventSlim(); using var second = new ManualResetEventSlim();
        new Thread(() => { int key; while ((key = Console.In.Read()) >= 0) if (key == '2') second.Set(); closing.Set(); second.Set(); }) { IsBackground = true }.Start();
        if (string.IsNullOrEmpty(device)) device = Recorder.DefaultDevice();
        if (sound == "late") new Thread(() => { second.Wait(); if (!closing.IsSet) PlayOne("tone", loudness, device, closing, Guid.NewGuid()); }) { IsBackground = true }.Start();
        PlayOne(sound == "late" ? "tone" : sound, loudness, device, closing, Guid.Empty);
    }

    private static void PlayOne(string sound, float loudness, string device, ManualResetEventSlim closing, Guid entry)
    {
        uint rate = BoostAudio.RateOf(device);
        var client = Recorder.Activate(device);
        BoostAudio.Check(client.Initialize(0, 0x80000000 | 0x08000000, 2_000_000, 0, WaveFormat.StereoFloat(rate), (nint)(&entry)), "set up player");
        var render = BoostAudio.Service<IAudioRenderClient>(client);
        BoostAudio.Check(client.GetBufferSize(out uint room), "size");
        float[] chirp = Chirp(rate);
        long at = 0;
        void Fill(uint frames)
        {
            if (frames == 0) return;
            BoostAudio.Check(render.GetBuffer(frames, out nint data), "play");
            var span = new Span<float>((void*)data, (int)frames * 2);
            for (int i = 0; i < span.Length; i += 2, at++)
            {
                double value = sound == "tone" ? Math.Sin(2 * Math.PI * (Tone * at / rate % 1)) : at % (rate / 2) is var c && c < chirp.Length ? chirp[c] : 0;
                span[i] = span[i + 1] = (float)(value * loudness);
            }
            BoostAudio.Check(render.ReleaseBuffer(frames, 0), "play");
        }
        Thread.CurrentThread.Priority = ThreadPriority.Highest;
        Fill(room);
        BoostAudio.Check(client.Start(), "start");
        while (!closing.Wait(10)) { BoostAudio.Check(client.GetCurrentPadding(out uint queued), "queue"); Fill(room - queued); }
        client.Stop();
    }
}

// Listens to what a process and its children play. Never to other apps.
internal static unsafe class Recorder
{
    private static IMMDeviceEnumerator Enumerator() => (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new("BCDE0395-E52F-467C-8E3D-C4579291692E"))!)!;

    public static string DefaultDevice()
    {
        BoostAudio.Check(Enumerator().GetDefaultAudioEndpoint(0, 1, out var device), "find output");
        BoostAudio.Check(device.GetId(out string id), "output id");
        return id;
    }

    public static IAudioClient Activate(string deviceId)
    {
        BoostAudio.Check(Enumerator().GetDevice(deviceId, out var device), "find output");
        BoostAudio.Check(device.Activate(typeof(IAudioClient).GUID, 23, 0, out object client), "open output");
        return (IAudioClient)client;
    }

    // The left channel.
    public static float[] Record(uint processId, uint rate, double seconds)
    {
        using var ready = new AutoResetEvent(false);
        var client = BoostAudio.OpenApp(processId, rate, ready.SafeWaitHandle.DangerousGetHandle());
        var capture = BoostAudio.Service<IAudioCaptureClient>(client);
        var sound = new List<float>((int)(rate * seconds) + 4800);
        BoostAudio.Check(client.Start(), "start recording");
        var clock = Stopwatch.StartNew();
        while (sound.Count < rate * seconds && clock.Elapsed.TotalSeconds < seconds + 2)
        {
            Thread.Sleep(5);
            while (capture.GetNextPacketSize(out uint waiting) >= 0 && waiting > 0)
            {
                if (capture.GetBuffer(out nint data, out uint frames, out uint flags, out _, out _) < 0) break;
                var span = new ReadOnlySpan<float>((void*)data, (int)frames * 2);
                for (int i = 0; i < span.Length; i += 2) sound.Add((flags & BoostAudio.Silent) != 0 ? 0 : span[i]);
                capture.ReleaseBuffer(frames);
            }
        }
        client.Stop();
        BoostAudio.Release(capture); BoostAudio.Release(client);
        return sound.ToArray();
    }
}
