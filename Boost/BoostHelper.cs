using System.Globalization;
using System.IO;
using System.Text;

namespace AgyPet.Boost;

// The hidden second copy of pod that does the boosting: "AgyPet.exe boost <process> <output> <gain> <folder>". pod talks to it over its input:
// "gain 2" changes the level. When the input closes, pod has gone (or wants it to stop), so it puts the app's volume back and exits.
// Its last line of output says why it ended.
internal static class BoostHelper
{
    // Lets the installer and the uninstaller turn boost off without knowing anything else about pod.
    private const string StopName = @"Local\agPod_BoostStop";

    public static int Run(string[] args)
    {
        var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        void Say(string line) { try { lock (output) output.WriteLine(line); } catch (IOException) { } } // pod may be gone.
        if (args.Length < 5 || !uint.TryParse(args[1], out uint process) || !TryGain(args[3], out float gain)) return 2;
        using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopName);
        using var closed = new ManualResetEvent(false);
        try
        {
            using var engine = new BoostEngine(process, args[2], gain, new SavedVolumes(args[4]), Ceiling(args));
            Say("on");
            new Thread(() =>
            {
                using var input = new StreamReader(Console.OpenStandardInput());
                try
                {
                    while (input.ReadLine() is { } line)
                        if (line.StartsWith("gain ") && TryGain(line[5..], out float level)) engine.Gain = level;
                        else if (line == "stats") Say(Stats(engine.Stats));
                }
                catch (IOException) { }
                try { closed.Set(); } catch (ObjectDisposedException) { }
            }) { IsBackground = true, Name = "Boost input" }.Start();
            WaitHandle.WaitAny([closed, stop, engine.Finished]);
            engine.Dispose();
            Say($"end {engine.End ?? BoostEnd.Failed} {engine.Problem}".TrimEnd());
            return 0;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            bool lost = ex.InnerException is BoostAudioException { OutputLost: true } || ex is BoostAudioException { OutputLost: true };
            Say($"end {(lost ? BoostEnd.OutputLost : BoostEnd.Failed)} {ex.Message}");
            return 1;
        }
    }

    // Asks every helper to turn boost off, whoever started it.
    public static void StopAll()
    {
        if (!EventWaitHandle.TryOpenExisting(StopName, out var stop)) return;
        using (stop) stop.Set();
    }

    // "restore-volumes [file]": for the installer and the uninstaller. The names of apps that are closed, and so couldn't be put back, go in the file.
    public static int RestoreVolumes(string directory, string? namesFile)
    {
        List<string> left;
        try { left = new SavedVolumes(directory).PutBackEverything(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return 1; }
        if (namesFile != null && left.Count > 0) File.WriteAllLines(namesFile, left);
        return 0;
    }

    private static string Stats(BoostStats s) => string.Create(CultureInfo.InvariantCulture,
        $"stats waiting={s.WaitingMs:F1} lowest={s.LowestWaitingMs:F0} highest={s.HighestWaitingMs:F0} dry={s.RanDry} gaps={s.Gaps} skips={s.Skips} blocked={s.Blocked} changes={s.VolumeChanges} limited={s.LimitedShare:F2} startgap={s.StartGapMs:F0}");

    private static bool TryGain(string text, out float gain) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out gain) && gain is >= 1 and <= 4;

    // Automatic tests pass a very low ceiling, so nothing they do can ever be loud.
    private static float Ceiling(string[] args) =>
        args.Length > 5 && float.TryParse(args[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float ceiling) && ceiling is > 0 and < 0.89f ? ceiling : 0.89f;
}
