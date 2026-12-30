using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.State;

static partial class Program
{
    // What the System mod costs in the real pod window: docs/system-module-plan.md §1 "Budget".
    // dotnet run --project Tests -- --system-cost [many] [signin] [processor] [music] [software] [reduced] [off]
    // Private memory is mostly the graphics driver's: it takes some for the first card, and more for the first one 200 wide,
    // and keeps it. "music" opens Music's card first, to see what's left for System. "software" leaves the driver out.
    static void RunSystemCostProbe(string[] args)
    {
        if (args.Contains("software")) System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var app = CreateTestApp();
        ((AgyPet.Modules.Calendar.CalendarModule)ModuleRegistry.Get("calendar")!).UseServices(
            new AgyPet.Modules.Calendar.CalendarServices { Secrets = new AgyPet.Security.MemorySecretStore(), UseSystemEvents = false });
        SettingsService.Instance.EnableAntigravity = true;
        if (args.Contains("reduced")) SettingsService.Instance.CurrentConfig.AnimationMode = AnimationMode.Reduced;
        if (args.Contains("off")) SettingsService.Instance.CurrentConfig.AnimationMode = AnimationMode.Off;
        // In December snow falls while the PC is plugged in, and brings about 60 MB of its own.
        SettingsService.Instance.UpdateSnow(s => s.Schedule = SnowSchedule.Off);
        PetStateManager.Instance.ResetToReady();
        var window = CreateQuietPod();
        var process = Process.GetCurrentProcess();

        void Measure(string phase)
        {
            for (int i = 0; i < 2; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            process.Refresh();
            Console.WriteLine($"{phase,-34} private {process.PrivateMemorySize64 / 1048576.0,6:0.0} MB  managed {GC.GetTotalMemory(true) / 1048576.0,5:0.00} MB  handles {process.HandleCount,4}  threads {process.Threads.Count,3}  window {window.Width:0} x {window.Height:0}");
        }

        window.Loaded += async (_, _) =>
        {
            try
            {
                var system = (AgyPet.Modules.SystemMod.SystemModule)ModuleRegistry.Get("system")!;
                var kinds = Enum.GetValues<AgyPet.Modules.SystemMod.PopKind>();
                SettingsService.Instance.SystemModEnabled = true; // saving loads code of its own, so it's done before measuring
                await Task.Delay(6000);
                async Task Processor(string phase)
                {
                    process.Refresh();
                    var before = process.TotalProcessorTime;
                    await Task.Delay(8000);
                    process.Refresh();
                    Console.WriteLine($"{phase,-34} processor {(process.TotalProcessorTime - before).TotalMilliseconds / 80:0.00}% of one core");
                }
                if (args.Contains("processor")) await Processor("System off, at rest");
                Measure("System off, at rest");
                if (args.Contains("music"))
                {
                    var other = (AgyPet.Modules.Music.MusicModule)ModuleRegistry.Get("music")!;
                    other.ShowDemo(AgyPet.Modules.Music.MusicDemoKind.Playing); await Task.Delay(2200); Measure("music, short");
                    other.ShowDemo(AgyPet.Modules.Music.MusicDemoKind.Expanded); await Task.Delay(700); Measure($"music, open {window.GetCard("music")!.Width}x{window.GetCard("music")!.Height}");
                    await Task.Delay(1500); Measure("still open");
                    other.StopDemo(); await Task.Delay(3000); Measure("gone");
                }
                system.Start();
                await Task.Delay(3000);
                Measure("listening, nothing up");
                if (args.Contains("signin"))
                {
                    system.ShowDemo(AgyPet.Modules.SystemMod.PopKind.SignIn); await Task.Delay(2200); Measure("sign-in, short");
                    system.ShowDemo(AgyPet.Modules.SystemMod.PopKind.SignIn, open: true); await Task.Delay(700); Measure("sign-in, open");
                    await Task.Delay(1500); Measure("still open");
                    system.StopDemo(); await Task.Delay(4000); Measure("gone");
                    window.Close(); return;
                }
                if (args.Contains("many"))
                {
                    // Each is cut short by the next, some while they're still moving, some while the card is closing.
                    for (int i = 1; i <= 500; i++)
                    {
                        system.ShowDemo(kinds[i % kinds.Length], open: i % 7 == 0);
                        await Task.Delay(i % 5 == 0 ? 160 : 50);
                        if (i % 11 == 0) { system.StopDemo(); await Task.Delay(i % 2 == 0 ? 60 : 340); }
                        if (i % 125 == 0) Measure($"after {i} pop-ups, one still up");
                    }
                    system.StopDemo();
                    await Task.Delay(2000);
                    Measure("all gone");
                }
                else
                {
                    if (args.Contains("processor")) await Processor(system.IsTimerRunning ? "listening, TIMER RUNNING" : "listening, no timer");
                    foreach (var kind in new[] { AgyPet.Modules.SystemMod.PopKind.CapsOn, AgyPet.Modules.SystemMod.PopKind.PluggedIn, AgyPet.Modules.SystemMod.PopKind.Mic, AgyPet.Modules.SystemMod.PopKind.SignIn })
                    {
                        system.ShowDemo(kind, open: kind == AgyPet.Modules.SystemMod.PopKind.SignIn);
                        await Task.Delay(700);
                        Measure($"{kind} up");
                    }
                    system.StopDemo();
                    await Task.Delay(12000);
                    Measure("12 s after they left");
                }
                system.Stop();
            }
            catch (Exception ex) { Console.WriteLine(ex); }
            finally { window.Close(); }
        };
        app.Run(window);
    }
}
