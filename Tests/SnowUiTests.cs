using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AgyPet.Controls.Snow;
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
        AgyPet.Native.BatteryStatus.Reader = () => new(true, 80, true, true, null, null); // Snow stops on battery; do not read this PC's.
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
                        // Preview freezes the pod in under a minute.
                        window.PreviewSnow(TimeSpan.FromSeconds(90));
                        phase = 1; clock.Restart(); break;
                    case 1 when t > 45 + hold:
                        Check(window.IsPodActiveForSnow, "a normal card makes the pod active");
                        Check(window.IsSnowRendering, "snow renders while the pod is active");
                        Check(window.Snow.Flakes.Count > 50, $"flakes are falling ({window.Snow.Flakes.Count})");
                        Check(window.Snow.PileVolume > 100, $"snow piled up on the pod (volume {window.Snow.PileVolume:0})");
                        var overlay = window.SnowOverlay!;
                        Check(overlay != null && overlay.IsVisible, "the overlay is showing");
                        // Click-through: the point under the overlay belongs to whatever is beneath, never the overlay.
                        Check(overlay!.IsClickThrough, "the overlay keeps WS_EX_LAYERED | WS_EX_TRANSPARENT");
                        var hit = WindowFromPoint(new POINT { X = 200, Y = 500 });
                        Check(GetAncestor(hit, 2) != overlay.Handle && hit != overlay.Handle, "the overlay doesn't take the pointer");
                        Check(window.Frost.Level > .95 && window.FrostLayer.IsVisible, $"the pod frosted over ({window.Frost.Level:0.00})");
                        Check(window.Snow.Icicles.Count(i => i.Len > 2) >= 3, "icicles grew under it");
                        if (args.Contains("--shots")) SaveVisual(window, "pod-live.png");
                        Console.WriteLine($"Snow live: frost {window.Frost.Level:0.00}, {window.Snow.Icicles.Count(i => i.Len > 2)} icicles, drift {window.Snow.MaxGround:0.0}, {window.Snow.Flakes.Count} flakes, pile {window.Snow.PileVolume:0}, max {window.Snow.MaxPileHeight:0.0} of {window.Snow.Cap:0}.");
                        probe.Set(AgyPet.Modules.CardVisibility.Expanded);
                        phase = 10; clock.Restart(); break;
                    case 10 when t > .6:
                        Check(window.Snow.Icicles.All(i => i.Len < 2), "opening a card snaps the icicles off");
                        if (args.Contains("--shots")) SaveVisual(window, "pod-open.png");
                        probe.Set(AgyPet.Modules.CardVisibility.Hidden);
                        window.PreviewSnow(TimeSpan.Zero);
                        phase = 2; clock.Restart(); break;
                    case 2 when t > 1.5:
                        Check(!window.IsPodActiveForSnow, "back to the idle dot");
                        Check(window.Snow.PileVolume == 0, "the pile came off when the surface went away");
                        Check(window.Snow.Grains.Count > 0 || window.Snow.Ground.Any(g => g > 0), "the snow is falling or has landed");
                        Check(!window.FrostLayer.IsVisible, "the idle dot shows no frost");
                        // Nothing left but the drift: it melts without drawing every frame.
                        window.Snow.Clear();
                        Array.Fill(window.Snow.Ground, 6);
                        phase = 11; clock.Restart(); break;
                    case 11 when t > 3:
                        Check(!window.IsSnowRendering && !window.Snow.IsIdle, "a lone drift doesn't draw every frame");
                        Check(window.Snow.MaxGround < 6 && window.Snow.MaxGround > 5, $"it keeps melting ({window.Snow.MaxGround:0.00})");
                        settings.UpdateSnow(s => s.Schedule = SnowSchedule.Off);
                        phase = 3; clock.Restart(); break;
                    case 3 when t > .6:
                        Check(!window.IsSnowRendering && window.Snow.IsIdle, "turning snow off clears it straight away");
                        // No usable GPU: snow turns itself off instead of crashing agPod.
                        window.SnowOverlay?.Close();
                        window.SnowErrorLogPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"agpod-snow-error-{Guid.NewGuid():N}.log");
                        window.CreateSnowOverlay = () => throw new System.Runtime.InteropServices.COMException("simulated DirectComposition failure", unchecked((int)0x887A0004));
                        probe.Set(AgyPet.Modules.CardVisibility.Normal);
                        window.PreviewSnow(TimeSpan.FromSeconds(30));
                        phase = 12; clock.Restart(); break;
                    case 12 when t > .8:
                        Check(window.SnowUnavailable, "a failed overlay turns snow off");
                        Check(!window.IsSnowRendering && window.SnowOverlay == null, "nothing keeps trying to draw");
                        Check(System.IO.File.Exists(window.SnowErrorLogPath) && System.IO.File.ReadAllText(window.SnowErrorLogPath).Contains("simulated"), "the reason is logged");
                        System.IO.File.Delete(window.SnowErrorLogPath);
                        window.PreviewSnow(TimeSpan.Zero);
                        probe.Set(AgyPet.Modules.CardVisibility.Hidden);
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

    // Draws the pod frosting over, its icicles and the taskbar drift to PNGs without showing a window.
    static void RenderSnowStills(string dir)
    {
        CreateTestApp();
        System.IO.Directory.CreateDirectory(dir);
        Brush desk = new LinearGradientBrush(Color.FromRgb(0x2B, 0x3A, 0x55), Color.FromRgb(0x6F, 0x86, 0xA8), 0);
        Color[] cards = { Color.FromRgb(0x2F, 0x6B, 0xFF), Colors.White, Color.FromRgb(0x3A, 0x3A, 0x3E) };
        var sheet = new StackPanel { Background = desk, Width = 760 };
        foreach (double level in new[] { .12, .35, .6, 1.0 })
        {
            var row = new Canvas { Height = 92, Width = 760 };
            double x = 24;
            foreach (double w in new[] { 206.0, 409.0 })
            {
                var sim = new SnowSimulation(11);
                sim.Resize(760, 92);
                var surface = new SnowSurface(x, 10, w, 46);
                for (int i = 0; i < 60 * 240; i++)
                    sim.Step(1 / 60.0, surface, new SnowOptions(.0063, 1, false, true, true, false, Math.Max(0, (level - .5) * 2)));
                sim.Flakes.Clear(); sim.Grains.Clear();
                var snow = new SnowLayer { Simulation = sim, Width = 760, Height = 92 };
                row.Children.Add(snow);
                var shell = new Border { Width = w, Height = 46, CornerRadius = new CornerRadius(23), Background = Brushes.Black };
                Canvas.SetLeft(shell, x); Canvas.SetTop(shell, 10);
                row.Children.Add(shell);
                int n = 0;
                for (double cx = x + 3; cx + 199 < x + w; cx += 203, n++)
                {
                    var bg = cards[(w > 300 ? 1 + n : 0)];
                    var text = new TextBlock { Text = "Writing the tests\nRunning dotnet build", FontSize = 11, Margin = new Thickness(42, 6, 8, 0), Foreground = bg == Colors.White ? Brushes.Black : Brushes.White };
                    var card = new Border { Width = 200, Height = 40, CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(bg), Child = text };
                    Canvas.SetLeft(card, cx); Canvas.SetTop(card, 13);
                    row.Children.Add(card);
                }
                var frost = new FrostLayer();
                Canvas.SetLeft(frost, x); Canvas.SetTop(frost, 10);
                row.Children.Add(frost);
                row.Measure(new Size(760, 92)); row.Arrange(new Rect(0, 0, 760, 92));
                frost.Update(.01, level, w);
                if (level == 1 && w > 300) { frost.Wipe(new Point(250, 12), new Point(330, 34)); frost.Update(.01, level, w); }
                x += w + 40;
            }
            sheet.Children.Add(row);
        }
        SavePng(sheet, 760, 368, 2, System.IO.Path.Combine(dir, "frost.png"));

        // The drift: five intensities after ten minutes, then Steady melting.
        var drifts = new StackPanel { Background = desk, Width = 760 };
        void Drift(SnowSimulation sim)
        {
            var row = new Grid { Height = 52, Width = 760 };
            row.Children.Add(new SnowLayer { Simulation = sim, Width = 760, Height = 40, VerticalAlignment = VerticalAlignment.Top });
            row.Children.Add(new Border { Height = 12, Background = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x24)), VerticalAlignment = VerticalAlignment.Bottom });
            drifts.Children.Add(row);
        }
        SnowSimulation Fall(double density, double seconds)
        {
            var sim = new SnowSimulation(3);
            sim.Resize(760, 40);
            for (double t = 0; t < seconds; t += 1 / 30.0) sim.Step(1 / 30.0, null, new SnowOptions(density, 1, true, true, true));
            return sim;
        }
        for (int i = 0; i < 5; i++) Drift(Fall(new SnowSettings { Intensity = i }.Density, 600));
        foreach (double melt in new[] { 90.0, 180, 240, 300 })
        {
            var sim = Fall(new SnowSettings { Intensity = 2 }.Density, 600);
            sim.Flakes.Clear();
            sim.Melt(melt, true);
            Drift(sim);
        }
        SavePng(drifts, 760, 52 * 9, 2, System.IO.Path.Combine(dir, "drift.png"));
        Console.WriteLine("Snow stills saved to " + dir);
    }

    static void SaveVisual(Window w, string name)
    {
        var bmp = new RenderTargetBitmap((int)(w.ActualWidth * 2), (int)(w.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        bmp.Render(w);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        System.IO.Directory.CreateDirectory("obj/snow");
        using var f = System.IO.File.Create("obj/snow/" + name);
        png.Save(f);
    }

    static void SavePng(FrameworkElement e, double w, double h, double scale, string path)
    {
        e.Measure(new Size(w, h)); e.Arrange(new Rect(0, 0, w, h)); e.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)(w * scale), (int)(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(e);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var f = System.IO.File.Create(path);
        png.Save(f);
    }
}
