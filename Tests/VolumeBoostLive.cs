using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using AgyPet.Boost;
using AgyPet.Modules.Music;

static partial class Program
{
    // pod's real search for the playing app, its microphone check and its helper, with the pretend player from VolumeBoostTest (too quiet to hear).
    // dotnet run --project Tests -- --boost-live <BoostTestPlayer.exe> <AgyPet.exe>
    static void RunVolumeBoostLive(string[] args)
    {
        string[] paths = args.SkipWhile(a => a != "--boost-live").Skip(1).ToArray();
        string folder = Path.Combine(Path.GetTempPath(), $"agpod-boost-{Guid.NewGuid():N}");
        using var player = Process.Start(new ProcessStartInfo(paths[0], new[] { "player", "tone", "0.0003" }) { RedirectStandardInput = true, UseShellExecute = false })!;
        float Level()
        {
            var all = BoostAudio.AllSessions();
            try { return all.FirstOrDefault(s => s.ProcessId == player.Id) is { } s && s.TryGet(out float level) ? level : -1; }
            finally { foreach (var s in all) s.Release(); }
        }
        string? DeviceOf()
        {
            var all = BoostAudio.AllSessions();
            try { return all.FirstOrDefault(s => s.ProcessId == player.Id && s.Playing)?.DeviceId; }
            finally { foreach (var s in all) s.Release(); }
        }
        bool Until(Func<bool> done, int ms) { var clock = Stopwatch.StartNew(); while (!done()) { if (clock.ElapsedMilliseconds > ms) return false; Thread.Sleep(20); } return true; }
        try
        {
            Check(Until(() => DeviceOf() != null, 8000), "the pretend player plays");
            string device = DeviceOf()!; float before = Level();
            BoostRun? run = null;
            using var boost = new VolumeBoost(new BoostServices { Start = (target, gain) => run = new BoostRun(paths[1], target, gain, folder, 0.005f),
                PutBack = () => new SavedVolumes(folder).PutBack().Count > 0, AnySaved = () => new SavedVolumes(folder).Any,
                Volume = _ => 100 }); // The PC's own volume stays as it is.
            var app = MediaAppMatch.ProcessFilter("BoostTestPlayer.exe", "", Array.Empty<AppWindowInfo>());
            var wish = new BoostWish("BoostTestPlayer.exe", app, true, new Dictionary<string, float> { [device] = 2 });
            boost.Start();
            var clock = Stopwatch.StartNew(); boost.Want(wish);
            Check(Until(() => Math.Abs(Level() - before * 0.01f) < 1e-4, 6000), $"boost turns on ({boost.Status}, {Level()})");
            Console.WriteLine($"On after {clock.ElapsedMilliseconds} ms, {boost.Status}");
            using var self = Process.GetCurrentProcess(); var cpu = self.TotalProcessorTime; clock.Restart();
            Thread.Sleep(10000); self.Refresh();
            Console.WriteLine($"Watching costs {(self.TotalProcessorTime - cpu) / clock.Elapsed / Environment.ProcessorCount:P2} of the PC");
            run!.Kill();
            Check(Until(() => Math.Abs(Level() - before) < 1e-4, 3000), $"a killed helper: the volume comes back ({Level()})");
            Console.WriteLine($"Helper killed: volume back at {Level():P0}");
            Check(Until(() => Math.Abs(Level() - before * 0.01f) < 1e-4, 6000), "and boost comes back by itself");
            boost.Want(wish with { Outputs = new Dictionary<string, float>() });
            Check(Until(() => Math.Abs(Level() - before) < 1e-4, 3000) && Until(() => boost.Status.State == BoostState.Off, 1000), "turned off");
            boost.Want(wish); Check(Until(() => Math.Abs(Level() - before * 0.01f) < 1e-4, 6000), "on once more");
            boost.Dispose(); Check(Math.Abs(Level() - before) < 1e-4 && !new SavedVolumes(folder).Any, "closing pod puts it back");
            Console.WriteLine("Volume boost live test passed.");
        }
        finally { player.StandardInput.Close(); if (!player.WaitForExit(2000)) player.Kill(); if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
