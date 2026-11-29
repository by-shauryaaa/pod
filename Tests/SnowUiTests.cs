using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using AgyPet.Config;
using AgyPet.State;

// --ui-snow: the real pod and snow overlay (docs/snow-plan.md). Snow piles on an active pod, the overlay never
// takes clicks, and the pile comes loose when the card goes away. Uses the throwaway test config.
static partial class Program
{
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    static void RunUiSnowTest(string[] args)
    {
        var app = CreateTestApp();
        var probe = new ProbeCardModule();
        AgyPet.Modules.ModuleRegistry.Modules.Add(probe);
        var settings = SettingsService.Instance;
        if (!settings.EnableAntigravity) settings.EnableAntigravity = true;
        settings.UpdateSnow(s => { s.Schedule = SnowSchedule.Always; s.Intensity = 4; s.Coverage = SnowCoverage.WholeScreen; s.SettleOnPod = true; });
        PetStateManager.Instance.ResetToReady();

        var window = CreateQuietPod();
        double hold = args.Contains("--hold") ? 20 : 0;
        int phase = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) =>
        {
            try
            {
                double t = clock.Elapsed.TotalSeconds;
                switch (phase)
                {
                    case 0 when t > 1:
                        Check(!window.IsSnowRendering, "no snow while the pod is the idle dot");
                        probe.Set(AgyPet.Modules.CardVisibility.Normal);
                        phase = 1; clock.Restart(); break;
                    case 1 when t > 25 + hold:
                        Check(window.IsPodActiveForSnow, "a normal card makes the pod active");
                        Check(window.IsSnowRendering, "snow renders while the pod is active");
                        Check(window.Snow.Flakes.Count > 50, $"flakes are falling ({window.Snow.Flakes.Count})");
                        Check(window.Snow.PileVolume > 100, $"snow piled up on the pod (volume {window.Snow.PileVolume:0})");
                        var overlay = Application.Current.Windows.OfType<AgyPet.Views.SnowOverlayWindow>().Single();
                        Check(overlay.IsVisible, "the overlay is showing");
                        // Click-through: the point under the overlay belongs to whatever is beneath, never the overlay.
                        Check(overlay.IsClickThrough, "the overlay keeps WS_EX_LAYERED | WS_EX_TRANSPARENT");
                        var hit = WindowFromPoint(new POINT { X = 200, Y = 500 });
                        Check(GetAncestor(hit, 2) != overlay.Handle && hit != overlay.Handle, "the overlay doesn't take the pointer");
                        Console.WriteLine($"Snow live: {window.Snow.Flakes.Count} flakes, pile {window.Snow.PileVolume:0}, max {window.Snow.MaxPileHeight:0.0} of {window.Snow.Cap:0}.");
                        probe.Set(AgyPet.Modules.CardVisibility.Hidden);
                        phase = 2; clock.Restart(); break;
                    case 2 when t > 1.5:
                        Check(!window.IsPodActiveForSnow, "back to the idle dot");
                        Check(window.Snow.PileVolume == 0, "the pile came off when the surface went away");
                        Check(window.Snow.Grains.Count > 0 || window.Snow.Ground.Any(g => g > 0), "the snow is falling or has landed");
                        settings.UpdateSnow(s => s.Schedule = SnowSchedule.Off);
                        phase = 3; clock.Restart(); break;
                    case 3 when t > .6:
                        Check(!window.IsSnowRendering && window.Snow.IsIdle, "turning snow off clears it straight away");
                        Console.WriteLine("--ui-snow passed.");
                        timer.Stop(); window.Close(); app.Shutdown(); break;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAILED: " + ex.Message);
                timer.Stop(); window.Close(); app.Shutdown(1);
            }
        };
        timer.Start();
        window.Show();
        app.Run();
    }
}
