using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Modules.Pomodoro;
using AgyPet.Native;
using AgyPet.Notifications;
using AgyPet.State;

// --ui-pause: everything pod can put on the screen at once, then a pause. Paused, pod has no window up, no timer
// going and no mod running; resumed, all of it is back and a running focus session never lost its place.
static partial class Program
{
    sealed class LifecycleProbe : IModule, IModuleLifecycle
    {
        public string Id => "lifecycle-probe";
        public string Name => "Lifecycle probe";
        public string Description => "";
        public bool IsEnabled { get; set; } = true;
        public bool HasSettings => false;
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
        public bool Running { get; private set; }
        public int Starts { get; private set; }
        public void Start() { Running = true; Starts++; }
        public void Stop() => Running = false;
    }

    static void RunUiPauseTest()
    {
        var app = CreateTestApp();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        // Only mods with nothing real behind them: this starts and stops every one there is.
        foreach (var module in ModuleRegistry.Modules.Where(m => m.Id is not ("antigravity" or "pomodoro")).ToArray()) ModuleRegistry.Modules.Remove(module);
        var lifecycle = new LifecycleProbe();
        var card = new ProbeCardModule();
        ModuleRegistry.Modules.Add(lifecycle);
        ModuleRegistry.Modules.Add(card);
        var pomodoro = (PomodoroModule)ModuleRegistry.Get("pomodoro")!;
        string statePath = Path.Combine(Path.GetTempPath(), $"pod-pause-{Guid.NewGuid():N}.json");
        pomodoro.UseServices(new PomodoroServices { StatePath = statePath, ShowToast = (_, _, _, _, _) => { }, RemoveToast = _ => { }, UseToastRouting = false });

        var settings = SettingsService.Instance;
        settings.EnableAntigravity = true;
        settings.UpdatePomodoro(p => { p.Enabled = true; p.FocusMinutes = 25; });
        AgyPet.Native.BatteryStatus.Reader = () => new(true, 80, true, true, null, null); // Snow stops on battery; do not read this PC's.
        settings.UpdateSnow(s => { s.Schedule = SnowSchedule.Always; s.Coverage = SnowCoverage.WholeScreen; });
        settings.UpdateFestive(f => { f.Schedule = FestiveSchedule.ChristmasWeek; f.Lights = f.Snowman = f.Santa = true; });
        PetStateManager.Instance.ResetToReady();

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var window = CreateQuietPod();
        window.EdgeLightCameraOverride = false;
        var offset = new DateTime(2026, 12, 24, 14, 59, 58) - DateTime.Now;
        window.FestiveNow = () => DateTime.Now + offset;
        var changed = (EventHandler)typeof(AgyPet.MainWindow).GetMethod("OnPodPauseChanged", flags)!.CreateDelegate(typeof(EventHandler), window);
        PodPause.Changed += changed; // The test window skips the app's own start-up.

        string[] Up() => Application.Current.Windows.OfType<Window>().Where(w => w.IsVisible).Select(w => w.Title.Length > 0 ? w.Title : w.GetType().Name).ToArray();
        string[] Timers() => typeof(AgyPet.MainWindow).GetFields(flags).Where(f => f.FieldType == typeof(DispatcherTimer) && f.Name != "_pauseTimer")
            .Where(f => f.GetValue(window) is DispatcherTimer { IsEnabled: true }).Select(f => f.Name).ToArray();
        bool Has(string title) => Up().Contains(title);
        int phase = 0;
        string[] before = Array.Empty<string>();
        DateTimeOffset? ends = null;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        void Next() { phase++; clock.Restart(); }
        void Finish(int code) { PodPause.Resume(); PodPause.Changed -= changed; window.Close(); try { File.Delete(statePath); } catch { } app.Shutdown(code); }
        void IsQuiet(string when, bool settled)
        {
            Check(Up().Length == 0, $"{when}: nothing of pod's is on the screen (still up: {string.Join(", ", Up())})");
            Check(Timers().Length == 0, $"{when}: nothing is being watched or drawn (still going: {string.Join(", ", Timers())})");
            Check(!window.IsSnowRendering, $"{when}: no snow");
            Check(!lifecycle.Running, $"{when}: no mods");
            if (settled) Check(!window.IsAnimating, $"{when}: no frames are drawn");
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            double t = clock.Elapsed.TotalSeconds;
            try
            {
                switch (phase)
                {
                    case 0 when t > .5:
                        typeof(AgyPet.MainWindow).GetMethod("StartModules", flags)!.Invoke(window, null);
                        pomodoro.TogglePlay();
                        ends = pomodoro.State.EndsUtc;
                        card.Set(CardVisibility.Normal);
                        window.ToggleEdgeLight();
                        Next(); break;
                    case 1 when t > 6:
                        before = Up();
                        Check(Has("pod lights") && Has("pod snowman") && Has("pod sky"), $"the festive layers are up ({string.Join(", ", before)})");
                        Check(window.IsSnowRendering && window.IsEdgeLightShowing && lifecycle.Running, "with snow, the edge light and the mods");
                        window.OpenModuleDrawer();
                        Check(window.IsVisible && window.IsModuleDrawerOpen, "and the drawer");
                        PodPause.PauseFor(TimeSpan.FromMinutes(30));
                        IsQuiet("The moment it pauses", settled: false);
                        Check(!window.IsModuleDrawerOpen, "the drawer closes with it");
                        Next(); break;
                    case 2 when t > .5:
                        // Whatever knocks meanwhile gets no answer.
                        window.OpenModuleDrawer();
                        window.ToggleEdgeLight();
                        window.PreviewSnow(TimeSpan.FromSeconds(30));
                        card.Set(CardVisibility.Expanded);
                        settings.UpdateFestive(f => f.Lights = false);
                        settings.UpdateFestive(f => f.Lights = true);
                        settings.UpdateAod(a => a.Enabled = true);
                        PetStateManager.Instance.ShowWorkingCollapsedDemo();
                        PetStateManager.Instance.ShowApprovalDemo();
                        ToastNotificationService.ShowToast("Pause test", "This must never appear", "pause-test");
                        var seen = (HashSet<string>)typeof(ToastNotificationService).GetField("_seenNotificationKeys", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
                        Check(!seen.Contains("pause-test"), "no notification goes out");
                        Next(); break;
                    case 3 when t > 3:
                        IsQuiet("Three seconds into a pause with everything asking", settled: true);
                        PetStateManager.Instance.ResetToReady();
                        card.Set(CardVisibility.Normal);
                        PodPause.Resume();
                        Check(lifecycle.Running && lifecycle.Starts == 2, "resuming starts the mods again");
                        Check(pomodoro.IsSessionActive && pomodoro.State.EndsUtc == ends, "the focus session kept its place");
                        Next(); break;
                    case 4 when t > 4:
                        Check(window.IsVisible && Has("pod lights") && Has("pod snowman") && window.IsSnowRendering, $"and everything is back ({string.Join(", ", Up())})");
                        Check(!window.IsEdgeLightShowing, "except the light that was turned on by hand");
                        Console.WriteLine("--ui-pause passed.");
                        timer.Stop(); Finish(0); break;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAILED: " + ex.Message);
                timer.Stop(); Finish(1);
            }
        };
        timer.Start();
        window.Show();
        app.Run();
    }

    // The loop that asks Antigravity for approvals goes quiet too, and takes back what it had reported.
    static async System.Threading.Tasks.Task PausedMonitorAsksNothing()
    {
        int asked = 0;
        using var monitor = new NativeApprovalMonitor(() => true, _ => { asked++; return System.Threading.Tasks.Task.FromResult(Array.Empty<NativeEndpoint>()); }, _ => throw new InvalidOperationException(), null) { Paused = true };
        monitor.Start();
        await System.Threading.Tasks.Task.Delay(1200);
        Check(asked == 0, "a paused pod never looks for Antigravity");
    }
}
