using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using AgyPet.Modules.Dictation;
using AgyPet.Native;

namespace DictationProbe;

// Records the same words through every way of opening the microphone at once, so nothing but the setup differs.
internal static unsafe class MicCompare
{
    public const string Passage =
        "On Tuesday morning, Priya moved the meeting from quarter past nine to eleven thirty, because the train was running late again. " +
        "She asked whether three or four people could bring their own laptops, and said the total would be about two hundred and fifty dollars. " +
        "If the weather holds up, we could walk to the river after lunch and take a few photographs. " +
        "Otherwise, let's finish the design, check the settings page, and send everybody a short summary before the weekend.";

    public sealed record Take(string Name, float[] Sound, double MissedMs, double LagMs, int Gaps);

    private static readonly (string Name, int Category, int Options)[] Setups =
        [("without clean-up", 0, 1), ("normal", 0, 0), ("made for speech", 9, 0), ("made for calls", 3, 0)];

    // Levels, delays and gaps only. No sound is kept.
    public static void Measure()
    {
        Console.WriteLine("All at once:");
        foreach (var t in Record(() => Thread.Sleep(4000))) Show(t);
        Console.WriteLine("Each on its own:");
        foreach (var s in Setups)
        {
            var recorder = new Recorder(s.Name, s.Category, s.Options);
            Thread.Sleep(1000);
            recorder.Start();
            Thread.Sleep(2000);
            Show(recorder.Finish());
        }

        static void Show(Take t)
        {
            var (quiet, loud) = Levels(t.Sound);
            Console.WriteLine($"{t.Name,-24} {t.Sound.Length / 16000.0:F2} s, starts {t.MissedMs:F0} ms after the key, arrives {t.LagMs:F0} ms late, {t.Gaps} gaps, quietest {quiet:P3}, loudest {loud:P3}");
        }
    }

    public static void Read(Func<float[], string> transcribe, string folder)
    {
        Console.WriteLine("\nRead this aloud, the way you normally dictate:\n");
        foreach (string line in Wrap(Passage, 76)) Console.WriteLine("  " + line);
        Console.Write("\nPress Enter to start...");
        Console.ReadLine();
        var takes = Record(() => { Console.Write("Recording. Press Enter when you've finished..."); Console.ReadLine(); });
        Directory.CreateDirectory(folder);
        string[] said = Words(Passage);
        var report = new StringBuilder();
        foreach (var t in takes)
        {
            string text = transcribe(t.Sound).Trim();
            WriteWav(Path.Combine(folder, t.Name.Replace(' ', '-').Replace("'", "") + ".wav"), t.Sound);
            var (quiet, loud) = Levels(t.Sound);
            report.AppendLine($"\n{t.Name}: {Differences(said, Words(text))} of {said.Length} words wrong  (starts {t.MissedMs:F0} ms after the key, arrives {t.LagMs:F0} ms late, {t.Gaps} gaps, quietest {quiet:P3}, loudest {loud:P2})");
            foreach (string line in Wrap(text, 76)) report.AppendLine("  " + line);
        }
        Console.WriteLine(report);
        File.WriteAllText(Path.Combine(folder, "result.txt"), report.ToString());
        Console.WriteLine($"The recordings stay on this PC, in {folder}");
    }

    private static List<Take> Record(Action during)
    {
        var recorders = Setups.Select(s => new Recorder(s.Name, s.Category, s.Options)).ToList();
        // Pod's own recorder too, in case the fault is there and not in the setup.
        var posted = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        using var pod = new MicCapture(posted.Enqueue);
        var podSound = new List<float>();
        pod.Heard += (_, s) => podSound.AddRange(s);
        pod.Failed += (_, p) => Console.WriteLine($"pod's recorder: {p}");
        Thread.Sleep(500);
        foreach (var r in recorders) r.Start();
        int id = pod.Start();
        during();
        Thread.Sleep(600); // lets the slowest setup hand over the last word
        bool done = false;
        pod.Stop(id, () => done = true);
        var takes = recorders.Select(r => r.Finish()).ToList();
        for (var w = Stopwatch.StartNew(); !done && w.ElapsedMilliseconds < 1000; Thread.Sleep(5)) while (posted.TryDequeue(out var a)) a();
        takes.Insert(0, new Take("pod today", podSound.ToArray(), 0, 0, 0));
        return takes;
    }

    private sealed class Recorder
    {
        private readonly string _name;
        private readonly MicTiming.IAudioClient2? _client;
        private readonly MicTiming.IAudioCaptureClient? _capture;
        private readonly List<float> _sound = [];
        private readonly List<double> _lags = [];
        private Thread? _thread;
        private volatile bool _stop;
        private double _missed;
        private int _gaps;

        public Recorder(string name, int category, int options)
        {
            _name = name;
            try { (_client, _capture) = MicTiming.Open(category, options); }
            catch (InvalidOperationException ex) { Console.WriteLine($"{name}: {ex.Message}"); }
        }

        public void Start()
        {
            if (_client == null) return;
            double pressed = Now();
            _client.Start();
            _thread = new Thread(() =>
            {
                bool first = true;
                while (!_stop)
                {
                    while (_capture!.GetNextPacketSize(out uint waiting) >= 0 && waiting > 0 && _capture.GetBuffer(out nint data, out uint frames, out uint flags, out _, out ulong time) >= 0)
                    {
                        double captured = time / 10_000.0;
                        if (first) _missed = captured - pressed;
                        else if ((flags & 1) != 0) _gaps++;
                        first = false;
                        _lags.Add(Now() - captured - frames / 16.0);
                        if ((flags & 2) != 0) _sound.AddRange(new float[frames]); else _sound.AddRange(new ReadOnlySpan<float>((void*)data, (int)frames));
                        _capture.ReleaseBuffer(frames);
                    }
                    Thread.Sleep(3);
                }
            }) { Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }

        public Take Finish()
        {
            _stop = true;
            _thread?.Join();
            _client?.Stop();
            if (_capture != null) Marshal.FinalReleaseComObject(_capture);
            if (_client != null) Marshal.FinalReleaseComObject(_client);
            _lags.Sort();
            return new Take(_name, _sound.ToArray(), _missed, _lags.Count > 0 ? _lags[_lags.Count / 2] : 0, _gaps);
        }

        private static double Now() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    }

    private static (float Quiet, float Loud) Levels(float[] sound)
    {
        var levels = sound.Chunk(480).Select(c => (float)Math.Sqrt(c.Sum(s => (double)s * s) / c.Length)).Order().ToArray();
        return levels.Length == 0 ? (0, 0) : (levels[levels.Length / 10], levels[levels.Length * 95 / 100]);
    }

    private static string[] Words(string s) => s.ToLowerInvariant().Replace('-', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('.', ',', '?', '!')).ToArray();

    private static int Differences(string[] a, string[] b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int corner = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++) (corner, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1)));
        }
        return row[^1];
    }

    private static IEnumerable<string> Wrap(string text, int width)
    {
        var line = new StringBuilder();
        foreach (string word in text.Split(' '))
        {
            if (line.Length + word.Length >= width) { yield return line.ToString().TrimEnd(); line.Clear(); }
            line.Append(word).Append(' ');
        }
        yield return line.ToString().TrimEnd();
    }

    private static void WriteWav(string path, float[] sound)
    {
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + sound.Length * 4); w.Write("WAVEfmt "u8); w.Write(16);
        w.Write((ushort)3); w.Write((ushort)1); w.Write(16000); w.Write(64000); w.Write((ushort)4); w.Write((ushort)32);
        w.Write("data"u8); w.Write(sound.Length * 4); w.Write(MemoryMarshal.AsBytes(sound.AsSpan()));
    }
}
