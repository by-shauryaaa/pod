using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using AgyPet.Boost;
using VolumeBoostTest;

// Measures pod's volume boost on a real output, with sounds far too quiet to hear. "crash", "soak" and "live" use pod's own helper, so build pod first.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
string? One(int i) => args.ElementAtOrDefault(i);
try
{
    switch (args.FirstOrDefault())
    {
        case "player": Player.Play(args[1], float.Parse(args[2]), One(3)); break;
        case "standin": Checks.StandIn(uint.Parse(args[1]), args[2], args[3]); break;
        case "boost": return BoostHelper.Run(args);
        case "delay": Measurements.Delay(One(1)); break;
        case "quality": Measurements.Quality(One(1)); break;
        case "noise": Measurements.Noise(One(1)); break;
        case "slider": Measurements.Slider(One(1)); break;
        case "newsound": Measurements.NewSound(One(1)); break;
        case "stretch": Measurements.Stretch(); break;
        case "drift": Measurements.Drift(One(1)); break;
        case "clicks": Measurements.Clicks(One(1)); break;
        case "crash": Checks.Crash(One(1)); break;
        case "soak": Checks.Soak(double.Parse(One(1) ?? "30"), One(2), args.Contains("now")); break;
        case "apo-remove": return HiddenSetup.Guarded(() => HiddenSetup.Remove(args[1]));
        default: Console.WriteLine("delay | quality | slider | newsound | stretch | drift | clicks | crash [output] | soak [minutes] [output] [now]"); return 2;
    }
    return 0;
}
catch (InvalidOperationException ex) { Console.WriteLine("Failed: " + ex.Message + (ex.InnerException != null ? " (" + ex.InnerException.Message + ")" : "")); return 1; }

internal static class Measurements
{
    private const double Quietly = 0.0003; // -70 dB: these play on the real output, and nobody should hear them.
    private const float SafeCeiling = 0.005f; // Nothing in an automatic test may ever be loud.
    private static readonly SavedVolumes Saved = new(Checks.Folder);
    private static uint Me => (uint)Environment.ProcessId;

    private static double Db(double ratio) => ratio <= 0 ? double.NegativeInfinity : 20 * Math.Log10(ratio);

    // The loudness of the test tone, and of everything else.
    private static (double Tone, double Noise) Fit(ReadOnlySpan<float> sound, uint rate)
    {
        double w = 2 * Math.PI * Player.Tone / rate, ss = 0, cc = 0, sc = 0, xs = 0, xc = 0;
        for (int i = 0; i < sound.Length; i++) { var (s, c) = Math.SinCos(w * i); ss += s * s; cc += c * c; sc += s * c; xs += sound[i] * s; xc += sound[i] * c; }
        double det = ss * cc - sc * sc, a = (xs * cc - xc * sc) / det, b = (xc * ss - xs * sc) / det, rest = 0;
        for (int i = 0; i < sound.Length; i++) { var (s, c) = Math.SinCos(w * i); double e = sound[i] - a * s - b * c; rest += e * e; }
        return (Math.Sqrt(a * a + b * b), Math.Sqrt(2 * rest / sound.Length));
    }

    // The original stays on, so both copies are in the output and the gap between them is the added delay.
    public static void Delay(string? device)
    {
        using var player = new Player("chirp", Quietly * 2, device);
        uint rate = BoostAudio.RateOf(player.DeviceId);
        float[] chirp = Player.Chirp(rate);
        using var engine = new BoostEngine(player.ProcessId, player.DeviceId, 1, Saved, SafeCeiling, keepOriginal: true);
        Thread.Sleep(1500);
        float[] mix = Recorder.Record(Me, rate, 6);
        int half = (int)rate / 2;
        var gaps = new List<double>();
        var match = new double[mix.Length - chirp.Length];
        for (int i = 0; i < match.Length; i++) { double sum = 0; for (int k = 0; k < chirp.Length; k++) sum += mix[i + k] * chirp[k]; match[i] = sum; }
        double most = match.Max();
        for (int i = 0; i < match.Length - half; i++)
        {
            if (match[i] < most * 0.5) continue;
            int first = Peak(match, i, (int)rate / 500), second = Peak(match, first + (int)rate / 400, (int)rate / 5);
            if (match[second] > most * 0.5) gaps.Add((second - first) * 1000.0 / rate);
            i = first + half - (int)rate / 10;
        }
        gaps.Sort();
        Console.WriteLine($"Added delay {(gaps.Count == 0 ? "not found" : $"{gaps[gaps.Count / 2]:F1} ms (from {gaps[0]:F1} to {gaps[^1]:F1}, {gaps.Count} chirps)")}, queue {engine.Stats.WaitingMs:F1} ms, ran dry {engine.Stats.RanDry}");
    }

    private static int Peak(double[] values, int from, int length)
    {
        int best = from;
        for (int i = from; i < Math.Min(from + length, values.Length); i++) if (values[i] > values[best]) best = i;
        return best;
    }

    // What the boosted copy sounds like at the output, at each level, and how long the music is gone when boost turns on.
    public static void Quality(string? device)
    {
        using var player = new Player("tone", Quietly, device);
        uint rate = BoostAudio.RateOf(player.DeviceId);
        foreach (float user in new[] { 1f, 0.4f })
        {
            player.Level = user;
            foreach (var (name, gain) in new[] { ("Low", 1.413f), ("Medium", 1.995f), ("High", 2.818f) })
            {
                using var engine = new BoostEngine(player.ProcessId, player.DeviceId, gain, Saved, SafeCeiling) { Correct = false }; // A changing speed would look like noise here.
                float[] start = Recorder.Record(Me, rate, 2.5);
                int window = (int)rate / 200, silent = 0, longest = 0;
                for (int i = 0; i + window < start.Length; i += window) { bool gone = Fit(start.AsSpan(i, window), rate).Tone < Quietly * user * 0.1; silent = gone && i > rate / 5 ? silent + 5 : 0; longest = Math.Max(longest, silent); }
                double loudest = start.Max(Math.Abs);
                var (tone, noise) = Fit(Recorder.Record(Me, rate, 1.5).AsSpan((int)(rate / 4)), rate);
                Console.WriteLine($"App at {user,4:P0}, {name,-6} {Db(tone / Quietly / user),5:F1} dB (wanted {Db(gain):F1}), everything else {Db(noise / Quietly),6:F0} dB, gone for {longest} ms at the start, loudest moment {Db(loudest / Quietly / user):F1} dB, ran dry {engine.Stats.RanDry}, blocked {engine.Stats.Blocked}");
            }
            Console.WriteLine($"Volume afterwards: {player.Level:P0}, {(Saved.Any ? "STILL SAVED" : "nothing left on disk")}");
        }
        player.Level = 1;
    }

    // Where any distortion comes from: the player alone, the copy at normal volume, and the real thing.
    public static void Noise(string? device)
    {
        using var player = new Player("tone", Quietly, device);
        uint rate = BoostAudio.RateOf(player.DeviceId);
        Console.WriteLine($"Output runs at {rate} Hz: {player.DeviceId}");
        foreach (var (name, boost, keep, gain) in new[] { ("player alone", false, false, 1f), ("copy, original left alone", true, true, 2f), ("boosted", true, false, 2f) })
        {
            using var engine = boost ? new BoostEngine(player.ProcessId, player.DeviceId, gain, Saved, SafeCeiling, keep) { Correct = false } : null;
            Thread.Sleep(2500);
            var sound = Recorder.Record(Me, rate, 3).AsSpan((int)rate / 2);
            string line = "";
            for (int i = 0; i + rate / 4 < sound.Length; i += (int)rate / 4) { var part = Fit(sound.Slice(i, (int)rate / 4), rate); line += $" {Db(part.Tone / Quietly),7:F4}/{Db(part.Noise / Quietly),4:F0}"; }
            Console.WriteLine($"{name,-26} tone/rest every 0.25 s: {line}");
        }
    }

    // The app's own slider, or the volume mixer, moves while boosted. The copy must follow without a burst of noise.
    public static void Slider(string? device)
    {
        using var player = new Player("tone", Quietly, device);
        uint rate = BoostAudio.RateOf(player.DeviceId);
        using (var engine = new BoostEngine(player.ProcessId, player.DeviceId, 2, Saved, 0.05f))
        {
            Thread.Sleep(1500);
            foreach (float level in new[] { 0.5f, 1f, 0.2f, 0f, 1f })
            {
                var recording = Task.Run(() => Recorder.Record(Me, rate, 2));
                Thread.Sleep(700);
                player.Level = level;
                float[] sound = recording.Result;
                double loudest = sound.Max(Math.Abs), settled = Fit(sound.AsSpan(sound.Length - (int)rate / 2), rate).Tone;
                Console.WriteLine($"Slider to {level,4:P0}: settles at {Db(settled / Quietly),5:F1} dB (wanted {Db(level * 2),5:F1}), loudest moment {Db(loudest / Quietly),5:F1} dB, original at {player.Level:P2}");
            }
        }
        Console.WriteLine($"Volume afterwards: {player.Level:P0}");
    }

    // The app starts a second sound at full volume while boosted, like another browser tab.
    public static void NewSound(string? device)
    {
        using var player = new Player("late", Quietly, device);
        uint rate = BoostAudio.RateOf(player.DeviceId);
        using (var engine = new BoostEngine(player.ProcessId, player.DeviceId, 2, Saved, 0.05f))
        {
            Thread.Sleep(1500);
            var recording = Task.Run(() => Recorder.Record(Me, rate, 3));
            Thread.Sleep(1000);
            player.PlaySecondSound();
            float[] sound = recording.Result;
            int window = (int)rate / 200, silent = 0, longest = 0;
            for (int i = (int)rate / 5; i + window < sound.Length; i += window) { silent = Fit(sound.AsSpan(i, window), rate).Tone < Quietly * 0.1 ? silent + 5 : 0; longest = Math.Max(longest, silent); }
            int over = sound.Count(x => Math.Abs(x) > Quietly * 4.1);
            Console.WriteLine($"{over * 1000.0 / rate:F1} ms of samples were louder than both sounds together");
            Console.WriteLine($"Second sound: loudest moment {Db(sound.Max(Math.Abs) / Quietly):F1} dB (both together, boosted: up to 12.0), gone for {longest} ms, volumes {player.Levels}, blocked {engine.Stats.Blocked}");
        }
        Console.WriteLine($"Volumes afterwards: {player.Levels}, {(Saved.Any ? "STILL SAVED" : "nothing left on disk")}");
    }

    // How clean our own speed change is, worked out without playing anything.
    public static void Stretch()
    {
        const uint rate = 48000;
        foreach (double tone in new[] { 100.0, 997, 5000, 10000, 15000, 18000 })
        {
            var stretcher = new Stretcher { Speed = 1.0005 };
            var made = new List<float>(); var one = new float[8];
            for (int i = 0; i < rate * 4; i++) { float s = (float)Math.Sin(2 * Math.PI * (tone * i / rate % 1)); int n = stretcher.Next(s, s, one); for (int k = 0; k < n; k++) made.Add(one[k * 2]); }
            var sound = made.ToArray().AsSpan((int)rate, (int)rate * 2);
            double w = 2 * Math.PI * tone * 1.0005 / rate, ss = 0, cc = 0, sc = 0, xs = 0, xc = 0, rest = 0;
            for (int i = 0; i < sound.Length; i++) { var (s, c) = Math.SinCos(w * i); ss += s * s; cc += c * c; sc += s * c; xs += sound[i] * s; xc += sound[i] * c; }
            double det = ss * cc - sc * sc, a = (xs * cc - xc * sc) / det, b = (xc * ss - xs * sc) / det;
            for (int i = 0; i < sound.Length; i++) { var (s, c) = Math.SinCos(w * i); double e = sound[i] - a * s - b * c; rest += e * e; }
            Console.WriteLine($"{tone,6} Hz: level {Db(Math.Sqrt(a * a + b * b)),6:F2} dB, everything else {Db(Math.Sqrt(2 * rest / sound.Length)),6:F0} dB");
        }
    }

    // The delay correction, against an output that pretends to run 0.05 % too fast or too slow. All cases run at once.
    public static void Drift(string? device)
    {
        var cases = new (string Name, double Drift, bool Correct, bool Stuck)[]
        {
            ("too slow, not corrected", -0.0005, false, false), ("too slow, corrected", -0.0005, true, false),
            ("too fast, corrected", 0.0005, true, false), ("stuck for 120 ms", 0, true, true),
        };
        Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = cases.Length }, c =>
        {
            using var player = new Player("tone", 0.0001, device);
            using var engine = new BoostEngine(player.ProcessId, player.DeviceId, 1, Saved, SafeCeiling, keepOriginal: true) { PretendDrift = c.Drift, Correct = c.Correct };
            var line = $"{c.Name,-24}";
            for (int k = 1; k <= 5; k++)
            {
                if (k == 2 && c.Stuck) engine.GetStuckMs = 120;
                engine.Stats.LowestWaitingMs = double.MaxValue; engine.Stats.HighestWaitingMs = 0;
                Thread.Sleep(10000);
                line += $" | {k * 10} s: {engine.Stats.LowestWaitingMs,4:F0} to {engine.Stats.HighestWaitingMs,4:F0} ms";
            }
            Console.WriteLine($"{line} | speed {engine.Stats.Correction * 100:F3} %, ran dry {engine.Stats.RanDry}, skips {engine.Stats.Skips} {engine.Problem}");
        });
    }

    // Whether changing the playback speed clicks. A pure tone is predictable, so a click stands out from what the last two samples predict.
    public static void Clicks(string? device)
    {
        using var player = new Player("tone", Quietly, device);
        uint rate = BoostAudio.RateOf(player.DeviceId);
        double next = 2 * Math.Cos(2 * Math.PI * Player.Tone / rate);
        foreach (var (name, boost, changing) in new[] { ("no boost at all", false, false), ("boost, steady speed", true, false), ("boost, changing speed", true, true), ("boost, changing speed", true, true) })
        {
            using var engine = boost ? new BoostEngine(player.ProcessId, player.DeviceId, 1, Saved, SafeCeiling, keepOriginal: true) { ForceSpeedSteps = changing, Correct = false } : null;
            Thread.Sleep(1500);
            float[] sound = Recorder.Record(Me, rate, 6);
            double worst = 0; int jumps = 0, last = 0;
            for (int i = (int)rate / 2; i < sound.Length; i++)
            {
                double surprise = Math.Abs(sound[i] - next * sound[i - 1] + sound[i - 2]);
                worst = Math.Max(worst, surprise);
                if (surprise > Quietly * 0.01) { if (i - last > rate / 50) jumps++; last = i; }
            }
            Console.WriteLine($"{name,-24} largest surprise {Db(worst / Quietly),6:F1} dB against the tone, {jumps} jumps, {engine?.Stats.SpeedChanges} changes, ran dry {engine?.Stats.RanDry}, gaps {engine?.Stats.Gaps}");
        }
    }
}

// With pod's own helper, started the way pod starts it.
internal static class Checks
{
    public static string Folder { get; } = Path.Combine(AppContext.BaseDirectory, "saved");
    private static string Pod => Environment.GetEnvironmentVariable("POD_EXE") ?? throw new InvalidOperationException("Set POD_EXE to pod's AgyPet.exe");
    private const float SafeCeiling = 0.005f;

    private static BoostRun Start(uint processId, string device) => new(Pod, new(processId, device), 2, Folder, SafeCeiling);

    // Plays the part of pod in "crash": starts the helper and waits to be killed.
    public static void StandIn(uint processId, string device, string marker)
    {
        var run = Start(processId, device);
        File.WriteAllText(marker, run.ProcessId.ToString());
        Thread.Sleep(Timeout.Infinite);
    }

    // Every way it can end while the app is turned down. The app should always be back at 60 %, except where the user picked something else.
    public static void Crash(string? device)
    {
        var saved = new SavedVolumes(Folder);
        int bad = 0;
        void Case(string name, float wanted, Func<Player, BoostRun, Player?> ending)
        {
            Player player = new("tone", 0.0005, device);
            try
            {
                player.Level = 0.6f;
                var run = Start(player.ProcessId, player.DeviceId);
                if (!run.WaitUntilOn(8000)) throw new InvalidOperationException("The boost didn't start: " + run.Message);
                Thread.Sleep(1500);
                float during = player.Level;
                player = ending(player, run) ?? player;
                Thread.Sleep(300);
                float after = player.Level;
                bool good = Math.Abs(during - 0.006f) < 1e-4 && Math.Abs(after - wanted) < 1e-3 && !saved.Any;
                if (!good) bad++;
                Console.WriteLine($"{(good ? "ok " : "BAD")} {name,-52} during {during:P1}, after {after:P1}{(saved.Any ? ", still saved on disk" : "")}{(run.Ended ? $", helper said \"{run.Message}\"" : ", HELPER STILL RUNNING")}");
                if (!run.Ended) run.Kill();
            }
            finally { player.Level = 1; player.Dispose(); saved.PutBack(); }
        }
        Player Reopen(Player closed) { closed.Dispose(); var again = new Player("tone", 0.0005, device); Console.WriteLine($"    opened again at {again.Level:P1}"); return again; }

        Case("Turned off normally", 0.6f, (_, run) => { run.Stop(); return null; });
        Case("Helper killed, pod puts it back", 0.6f, (_, run) => { run.Kill(); Thread.Sleep(200); saved.PutBack(); return null; });
        Case("Update: told to stop from outside", 0.6f, (_, _) => { if (saved.PutBackEverything().Count > 0) Console.WriteLine("    something was left"); return null; });
        Case("Music app closed, pod puts it back when it's open", 0.6f, (player, run) => { player.Kill(); run.WaitForEnd(); var again = Reopen(player); saved.PutBack(); return again; });
        Case("Music app and helper killed", 0.6f, (player, run) => { run.Kill(); player.Kill(); var again = Reopen(player); saved.PutBack(); return again; });
        Case("Closed app is named when everything is put back", 0.6f, (player, run) => { player.Kill(); run.WaitForEnd(); Console.WriteLine("    left: " + string.Join(", ", saved.PutBackEverything())); var again = Reopen(player); saved.PutBack(); return again; });
        Case("Helper killed, then boost turned on again", 0.6f, (player, run) => { run.Kill(); Thread.Sleep(200); using var next = new Ending(Start(player.ProcessId, player.DeviceId)); return null; });
        Case("User picks 30 % while boosted", 0.3f, (player, run) => { player.Level = 0.3f; Thread.Sleep(800); run.Stop(); return null; });
        Case("Helper killed, user picks 45 % before pod is back", 0.45f, (player, run) => { run.Kill(); Thread.Sleep(200); player.Level = 0.45f; saved.PutBack(); return null; });
        Case("Slider moved just before it's turned off", 0.3f, (player, run) => { player.Level = 0.3f; run.Stop(); return null; });

        // pod itself is killed: a separate program stands in for it.
        foreach (bool both in new[] { false, true })
        {
            using var player = new Player("tone", 0.0005, device);
            player.Level = 0.6f;
            string marker = Path.Combine(AppContext.BaseDirectory, "standin.txt"); File.Delete(marker);
            using var pod = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["standin", player.ProcessId.ToString(), player.DeviceId, marker]) { UseShellExecute = false })!;
            var clock = Stopwatch.StartNew(); while (!File.Exists(marker) && clock.ElapsedMilliseconds < 8000) Thread.Sleep(50);
            Thread.Sleep(3000);
            using var helper = Process.GetProcessById(int.Parse(File.ReadAllText(marker)));
            float during = player.Level;
            pod.Kill(); if (both) helper.Kill();
            bool gone = helper.WaitForExit(3000);
            float between = player.Level;
            if (both) saved.PutBack();
            float after = player.Level;
            bool good = gone && Math.Abs(during - 0.006f) < 1e-4 && Math.Abs(after - 0.6f) < 1e-3 && !saved.Any;
            if (!good) bad++;
            Console.WriteLine($"{(good ? "ok " : "BAD")} {(both ? "pod and helper killed, put back at next start" : "pod killed, helper puts it back"),-52} during {during:P1}, {(both ? $"then {between:P1}, " : "")}after {after:P1}{(gone ? "" : ", HELPER STILL RUNNING")}");
            player.Level = 1;
        }
        Console.WriteLine(bad == 0 ? "All cases passed" : $"{bad} CASES FAILED");
    }

    private sealed class Ending : IDisposable { private readonly BoostRun _run; public Ending(BoostRun run) { _run = run; run.WaitUntilOn(8000); Thread.Sleep(1500); } public void Dispose() => _run.Stop(); }
    private static void WaitForEnd(this BoostRun run) { for (var clock = Stopwatch.StartNew(); !run.Ended && clock.ElapsedMilliseconds < 5000;) Thread.Sleep(50); }

    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint state);
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out PowerStatus status);
    [StructLayout(LayoutKind.Sequential)] private struct PowerStatus { public byte Plugged, Battery, Percent, Saver; public uint Left, Full; }
    private static bool PluggedIn => GetSystemPowerStatus(out var status) && status.Plugged == 1;

    // Whether capture and playback stay together for hours, and what the helper costs. It waits for the charger unless told "now", and keeps
    // the PC awake only while charging. If the output goes away, it starts again and says so.
    public static void Soak(double minutes, string? device, bool now)
    {
        void Say(string text) => Console.WriteLine($"{DateTime.Now:HH:mm} {text}");
        if (device == "now") device = null;
        if (!now && !PluggedIn) { Say("Waiting for the charger"); while (!PluggedIn) Thread.Sleep(2000); }
        Say("Started");
        double done = 0; int restarts = 0;
        while (done < minutes)
        {
            using var player = new Player("tone", 0.0001, device);
            var run = Start(player.ProcessId, player.DeviceId);
            if (!run.WaitUntilOn(8000)) { Say("Didn't start: " + run.Message); restarts++; Thread.Sleep(5000); continue; }
            using var helper = Process.GetProcessById(run.ProcessId);
            var clock = Stopwatch.StartNew(); double last = 0, every = Math.Min(5, minutes / 4); var cpu = TimeSpan.Zero;
            while (done + clock.Elapsed.TotalMinutes < minutes && !run.Ended)
            {
                SetThreadExecutionState(PluggedIn ? 0x80000001 : 0x80000000);
                Thread.Sleep(1000);
                double at = clock.Elapsed.TotalMinutes;
                if (at - last < every || run.Ended) continue;
                helper.Refresh();
                Say($"{done + at,5:F1} min: {run.Stats()} | {helper.PrivateMemorySize64 / 1048576.0:F1} MB own, {helper.WorkingSet64 / 1048576.0:F0} MB in use, {helper.HandleCount} handles, {(helper.TotalProcessorTime - cpu) / TimeSpan.FromMinutes(at - last) / Environment.ProcessorCount:P2} CPU");
                cpu = helper.TotalProcessorTime; last = at;
            }
            done += clock.Elapsed.TotalMinutes;
            if (run.Ended) { restarts++; Say("Ended by itself: " + run.Message); new SavedVolumes(Folder).PutBack(); Thread.Sleep(2000); } else run.Stop();
        }
        SetThreadExecutionState(0x80000000);
        Say($"DONE: {done:F0} minutes, {restarts} restarts");
    }
}
