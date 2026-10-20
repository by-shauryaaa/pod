using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Modules.Music;
using AgyPet.State;
using MediaTimeline = AgyPet.Modules.Music.MediaTimeline;

static partial class Program
{
    // Plan §6: CPU and memory of the real pod window with the Music module off, on (collapsed and expanded) against
    // live media, and on with a synthetic song whose arc moves every second.
    // dotnet run --project Tests -- --music-resource [seconds per phase]
    static void RunMusicResourceCheck(string[] args)
    {
        int seconds = args.SkipWhile(a => a != "--music-resource").Skip(1).Select(a => int.TryParse(a, out int s) ? s : 0).FirstOrDefault();
        if (seconds <= 0) seconds = 20;
        var app = CreateTestApp();
        ((AgyPet.Modules.Calendar.CalendarModule)ModuleRegistry.Get("calendar")!).UseServices(
            new AgyPet.Modules.Calendar.CalendarServices { Secrets = new AgyPet.Security.MemorySecretStore(), UseSystemEvents = false });
        var module = (MusicModule)ModuleRegistry.Get(MusicModule.ModuleId)!;
        module.UseServices(new MusicServices { UseSystemEvents = false, Activate = (_, _) => { } });
        SettingsService.Instance.UpdateMusic(m => { m.Enabled = false; m.UseArtColours = true; m.ShowTransition = true; m.IgnoredApps = new(); m.PausedHideSeconds = 30; });
        SettingsService.Instance.EnableAntigravity = true;
        PetStateManager.Instance.ResetToReady();
        var window = CreateQuietPod();
        var process = Process.GetCurrentProcess();
        Console.WriteLine($"Measuring {seconds} s per phase on {Environment.ProcessorCount} logical processors. CPU % is of the whole machine, like Task Manager.");
        Console.WriteLine("phase                          | CPU %  | CPU ms/s | private MB | managed MB | card");

        async Task Measure(string phase)
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            process.Refresh();
            var cpu = process.TotalProcessorTime; var clock = Stopwatch.StartNew();
            await Task.Delay(TimeSpan.FromSeconds(seconds));
            process.Refresh();
            double used = (process.TotalProcessorTime - cpu).TotalMilliseconds, elapsed = clock.Elapsed.TotalMilliseconds;
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            process.Refresh();
            var p = module.Presentation; var s = module.State;
            string card = p.Visibility == CardVisibility.Hidden ? "hidden" : $"{p.Visibility}, {s.Form}, arc {(s.Progress == null ? "none" : "moving")}, timer {(module.IsTimerRunning ? "on" : "off")}";
            Console.WriteLine($"{phase,-30} | {used / elapsed / Environment.ProcessorCount * 100,6:0.00} | {used / elapsed * 1000,8:0.0} | {process.PrivateMemorySize64 / 1048576.0,10:0.0} | {GC.GetTotalMemory(true) / 1048576.0,10:0.0} | {card}");
        }

        window.Loaded += async (_, _) =>
        {
            try
            {
                await Task.Delay(3000);
                await Measure("Music off");
                // Reference first: another module's expanded card, to separate the pod's own first-card costs.
                var downloads = (AgyPet.Modules.Downloads.DownloadsModule)ModuleRegistry.Get("downloads")!;
                downloads.ShowDemo(AgyPet.Modules.Downloads.DownloadsDemoKind.Expanded);
                await Task.Delay(1000);
                await Measure("reference: Downloads expanded");
                downloads.StopDemo();
                await Task.Delay(1000);
                await Measure("Music off again");
                module.Start();
                SettingsService.Instance.MusicEnabled = true;
                await Task.Delay(3000);
                await Measure("on, live media, collapsed");
                module.SetHovered(true);
                await Task.Delay(1000);
                await Measure("on, live media, expanded");
                module.SetHovered(false);

                var fake = new FakeMediaSource { CurrentSessionId = "s1" };
                module.Stop();
                module.UseServices(new MusicServices { UseSystemEvents = false, Activate = (_, _) => { },
                    CreateSource = _ => Task.FromResult<IMediaSource?>(fake), ResolveAudioApp = (_, _) => null });
                fake.Sessions = new[] { new MediaSessionSnapshot("s1", "Spotify.exe", MediaTrack.Create("Motorcycle Boy", "Fontaines D.C.", "Romance"),
                    MediaPlaybackState.Playing, MediaKind.Music, 1.0, new MediaTimeline(TimeSpan.Zero, TimeSpan.FromSeconds(220), TimeSpan.Zero, DateTimeOffset.Now),
                    new MediaControls(true, true, true, true), MusicTests.Thumbnail(MusicTests.Png(300, 300, Color(120, 200, 230), Color(240, 90, 150)))) };
                module.Start();
                await Task.Delay(3000);
                await Measure("3:40 song, arc moving");
                module.SetHovered(true);
                await Task.Delay(1000);
                await Measure("3:40 song, expanded, no volume");
                module.SetHovered(false);
                await Task.Delay(1000);
                await Measure("3:40 song, collapsed again");
            }
            catch (Exception ex) { Console.WriteLine(ex); }
            finally { module.Stop(); window.Close(); }
        };
        app.Run(window);

        static System.Windows.Media.Color Color(byte r, byte g, byte b) => System.Windows.Media.Color.FromRgb(r, g, b);
    }
}
