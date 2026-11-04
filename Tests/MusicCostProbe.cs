using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using AgyPet.Modules.Music;

static partial class Program
{
    // Diagnostic for the resource check: what each Music building block costs on its own, against live media.
    // dotnet run --project Tests -- --music-cost
    static void RunMusicCostProbe()
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var frame = new DispatcherFrame();
        var process = Process.GetCurrentProcess();
        double Private() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); process.Refresh(); return process.PrivateMemorySize64 / 1048576.0; }
        dispatcher.BeginInvoke(async () =>
        {
            double start = Private();
            var source = await GsmtcMediaSource.CreateAsync(dispatcher);
            await Task.Delay(1000);
            Console.WriteLine($"GSMTC source: +{Private() - start:0.0} MB private ({source?.Sessions.Count} sessions)");
            var session = source!.Sessions.First();
            double before = Private();
            var art = await new AlbumArtLoader().LoadAsync(session);
            Console.WriteLine($"One album art decode: +{Private() - before:0.0} MB private (image {(art.Image == null ? "none" : art.Image.PixelWidth + " px")})");

            var windowsClock = Stopwatch.StartNew(); var windows = AgyPet.Native.AppWindows.List(); windowsClock.Stop();
            var filter = MediaAppMatch.ProcessFilter(session.AppId, session.Track.Title, windows);
            Console.WriteLine($"Window list: {windowsClock.Elapsed.TotalMilliseconds:0.0} ms ({windows.Count} windows); filter {(filter == null ? "none" : "found")}");
            if (filter != null)
            {
                before = Private();
                var first = Stopwatch.StartNew(); var v = AgyPet.Native.AppAudioVolume.Read(filter); first.Stop();
                var repeat = Stopwatch.StartNew(); for (int i = 0; i < 20; i++) AgyPet.Native.AppAudioVolume.Read(filter); repeat.Stop();
                Console.WriteLine($"Volume read: first {first.Elapsed.TotalMilliseconds:0.0} ms, then {repeat.Elapsed.TotalMilliseconds / 20:0.0} ms each (volume {v.Volume?.Percent}, device {v.Device}); +{Private() - before:0.0} MB private");
            }
            source.Dispose();
            frame.Continue = false;
        });
        Dispatcher.PushFrame(frame);
    }
}
