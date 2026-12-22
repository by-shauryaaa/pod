using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AgyPet;
using AgyPet.Controls;
using AgyPet.Models;
using AgyPet.Modules;
using AgyPet.State;

static partial class Program
{
    public static void MeshGradientTests()
    {
        // 1. AntigravityMeshPalettes.For(state) for every PetState
        foreach (var state in Enum.GetValues<PetState>())
        {
            var palette = AntigravityMeshPalettes.For(state);
            Check(palette != null, $"Palette exists for {state}");
            Check(palette!.Moves == (state == PetState.Working), $"Moves is true only for Working: {state}");
            for (int s = 0; s < 5; s++)
            {
                double op = palette.Opacity(s);
                Check(op >= 0.0 && op <= 1.0, $"Opacity 0-1 for slot {s} in {state}");
            }
            Check(PodPalette.All.Any(t => t.Color == PodVisualSpec.GetCardColor(state)), $"the flat colour for {state} is from PodPalette (the gradient keeps the brand colours)");
        }

        // Token hex values verification (§3.1)
        Check(AntigravityMeshPalettes.Blue == Color.FromRgb(50, 133, 254), "Blue token #3285FE");
        Check(AntigravityMeshPalettes.Pink == Color.FromRgb(237, 96, 169), "Pink token #ED60A9");
        Check(AntigravityMeshPalettes.Red == Color.FromRgb(246, 80, 100), "Red token #F65064");
        Check(AntigravityMeshPalettes.Green == Color.FromRgb(78, 196, 103), "Green token #4EC467");
        Check(AntigravityMeshPalettes.Orange == Color.FromRgb(250, 120, 24), "Orange token #FA7818");
        Check(AntigravityMeshPalettes.Yellow == Color.FromRgb(244, 185, 21), "Yellow token #F4B915");
        Check(AntigravityMeshPalettes.ReadyGrey == Color.FromRgb(237, 237, 237), "ReadyGrey token #EDEDED");

        // Specific state palettes (§3.3)
        var approval = AntigravityMeshPalettes.Approval;
        Check(approval.Base == AntigravityMeshPalettes.Orange, "Approval base orange");
        Check(approval.S1 == 1.0, "Approval S1 is 1.0");
        Check(approval.S2 == AntigravityMeshPalettes.FaintOpacity &&
              approval.S3 == AntigravityMeshPalettes.FaintOpacity &&
              approval.S4 == AntigravityMeshPalettes.FaintOpacity &&
              approval.S5 == AntigravityMeshPalettes.FaintBlueOpacity, "Approval other slots faint");

        var done = AntigravityMeshPalettes.Done;
        Check(done.Base == AntigravityMeshPalettes.Green, "Done base green");
        Check(done.S3 == 1.0, "Done S3 is 1.0");
        Check(done.S1 == AntigravityMeshPalettes.FaintOpacity &&
              done.S2 == AntigravityMeshPalettes.FaintOpacity &&
              done.S4 == AntigravityMeshPalettes.FaintOpacity &&
              done.S5 == AntigravityMeshPalettes.FaintBlueOpacity, "Done other slots faint");

        var error = AntigravityMeshPalettes.Error;
        Check(error.Base == AntigravityMeshPalettes.Red, "Error base red");
        Check(error.S1 == AntigravityMeshPalettes.FaintOpacity &&
              error.S2 == AntigravityMeshPalettes.FaintOpacity &&
              error.S3 == AntigravityMeshPalettes.FaintOpacity &&
              error.S4 == AntigravityMeshPalettes.FaintOpacity &&
              error.S5 == AntigravityMeshPalettes.FaintBlueOpacity, "Error other slots faint");

        var quota = AntigravityMeshPalettes.Quota;
        Check(quota.Base == AntigravityMeshPalettes.Pink, "Quota base pink");
        Check(quota.S4 == 1.0, "Quota S4 is 1.0");
        Check(quota.S1 == AntigravityMeshPalettes.FaintOpacity &&
              quota.S2 == AntigravityMeshPalettes.FaintOpacity &&
              quota.S3 == AntigravityMeshPalettes.FaintOpacity &&
              quota.S5 == AntigravityMeshPalettes.FaintBlueOpacity, "Quota other slots faint");

        var ready = AntigravityMeshPalettes.Ready;
        Check(ready.Base == AntigravityMeshPalettes.ReadyGrey, "Ready base grey");
        Check(ready.S1 == 0.0 && ready.S2 == 0.0 && ready.S3 == 0.0 && ready.S4 == 0.0 && ready.S5 == 0.0, "Ready all slots 0");

        // 2. Blend and speed maths through pure functions with a fake clock
        var working = AntigravityMeshPalettes.Working;
        double[] workingOp = [working.S1, working.S2, working.S3, working.S4, working.S5];
        double[] approvalOp = [approval.S1, approval.S2, approval.S3, approval.S4, approval.S5];
        double[] doneOp = [done.S1, done.S2, done.S3, done.S4, done.S5];

        // Working -> Approval at t = 0, 350, 700 ms
        var (b0, o0) = MeshGradientSurface.InterpolatePalette(working.Base, approval.Base, workingOp, approvalOp, 0.0);
        Check(b0 == working.Base, "At t=0 base is start value");
        for (int i = 0; i < 5; i++) Check(Math.Abs(o0[i] - workingOp[i]) < 0.001, $"At t=0 slot {i} is start value");

        var (b700, o700) = MeshGradientSurface.InterpolatePalette(working.Base, approval.Base, workingOp, approvalOp, 700.0);
        Check(b700 == approval.Base, "At t=700 base is end value");
        for (int i = 0; i < 5; i++) Check(Math.Abs(o700[i] - approvalOp[i]) < 0.001, $"At t=700 slot {i} is end value");

        var (b350, o350) = MeshGradientSurface.InterpolatePalette(working.Base, approval.Base, workingOp, approvalOp, 350.0);
        Check(b350.R > working.Base.R && b350.R < approval.Base.R, "Base R strictly between at 350 ms");
        Check(b350.B < working.Base.B && b350.B > approval.Base.B, "Base B strictly between at 350 ms");
        for (int i = 0; i < 5; i++)
        {
            double min = Math.Min(workingOp[i], approvalOp[i]);
            double max = Math.Max(workingOp[i], approvalOp[i]);
            // A slot at the same opacity in both palettes (orange S1 is 1.0 in each) stays put.
            if (min == max) Check(Math.Abs(o350[i] - min) < 0.001, $"Slot {i} unchanged at 350 ms");
            else Check(o350[i] > min && o350[i] < max, $"Slot {i} strictly between at 350 ms");
        }

        // Interrupting at 350 ms with Done starts from the 350 ms values (no jump)
        var (bInt, oInt) = MeshGradientSurface.InterpolatePalette(b350, done.Base, o350, doneOp, 0.0);
        Check(bInt == b350, "Interrupted blend starts immediately from 350 ms base");
        for (int i = 0; i < 5; i++) Check(Math.Abs(oInt[i] - o350[i]) < 0.001, $"Interrupted blend starts from 350 ms slot {i}");

        // Speed from 1 with target 0 is < 0.05 after 0.75 s and exactly 0 after snapping
        double speed = 1.0;
        double tSim = 0.0;
        while (tSim < 0.75)
        {
            double step = 0.025;
            speed = MeshGradientSurface.UpdateSpeed(speed, 0.0, step);
            tSim += step;
        }
        Check(speed < 0.05, $"Speed < 0.05 after 0.75 s ({speed})");

        while (tSim < 2.0)
        {
            double step = 0.025;
            speed = MeshGradientSurface.UpdateSpeed(speed, 0.0, step);
            tSim += step;
        }
        Check(speed == 0.0, $"Speed exactly 0 after snapping ({speed})");

        // Motion time does not change while speed is 0 and continues from same value when resumed
        double motionTime = 5.42;
        double pausedTime = MeshGradientSurface.UpdateMotionTime(motionTime, 0.0, 0.05);
        Check(pausedTime == motionTime, "Motion time does not change while speed is 0");
        double resumedTime = MeshGradientSurface.UpdateMotionTime(pausedTime, 0.8, 0.05);
        Check(resumedTime > pausedTime, "Motion time continues from paused time when resumed");

        // dt of 5 s is clamped to 0.1 s
        Check(MeshGradientSurface.ClampDt(5.0) == 0.1, "dt of 5 s is clamped to 0.1 s");

        // 3. IPodModuleAccess.LauncherMesh
        foreach (var mod in ModuleRegistry.Modules)
        {
            if (mod is IPodModuleAccess access)
            {
                if (mod.Id == AntigravityModule.ModuleId)
                {
                    var state = PetStateManager.Instance;
                    state.ResetToReady();
                    Check(access.LauncherMesh == null && access.LauncherColor == PodPalette.Blue, "Antigravity at rest is its own flat blue");
                    state.DemoPresets.ShowWorkingCollapsedDemo();
                    Check(access.LauncherMesh == AntigravityMeshPalettes.Working, "Antigravity at work has its gradient");
                    state.ResetToReady();
                }
                else
                {
                    Check(access.LauncherMesh == null, $"Other module {mod.Id} LauncherMesh is null");
                }
            }
        }

        Console.WriteLine("Antigravity mesh palettes, blob geometry, blend/speed maths, and launcher mesh checks passed.");
    }

    // --- UI Preview Helpers for §8.2 ---

    public static RenderTargetBitmap CaptureWindowBitmap(MainWindow window)
    {
        window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)window.Width, (int)window.Height, 96, 96, PixelFormats.Pbgra32);
        var backdrop = new DrawingVisual();
        using (var drawing = backdrop.RenderOpen())
            drawing.DrawRectangle(Brushes.White, null, new Rect(0, 0, window.Width, window.Height));
        bitmap.Render(backdrop);
        bitmap.Render(window);
        return bitmap;
    }

    public static byte[] SaveMeshBitmap(RenderTargetBitmap bitmap, string name)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var file = File.Create("obj/" + name + ".png"))
        {
            encoder.Save(file);
        }
        int stride = bitmap.PixelWidth * 4;
        var pixels = new byte[bitmap.PixelHeight * stride];
        bitmap.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    public static (byte R, byte G, byte B) SamplePixel(byte[] pixels, int stride, int x, int y, int w, int h)
    {
        if (x < 0 || x >= w || y < 0 || y >= h) return (0, 0, 0);
        int offset = y * stride + x * 4;
        return (pixels[offset + 2], pixels[offset + 1], pixels[offset]);
    }

    public static double ColorHue(byte rByte, byte gByte, byte bByte)
    {
        double r = rByte / 255.0;
        double g = gByte / 255.0;
        double b = bByte / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;
        if (delta < 0.0001) return 0.0;
        double hue = 0.0;
        if (Math.Abs(max - r) < 0.0001)
            hue = ((g - b) / delta) % 6.0;
        else if (Math.Abs(max - g) < 0.0001)
            hue = ((b - r) / delta) + 2.0;
        else
            hue = ((r - g) / delta) + 4.0;
        hue *= 60.0;
        if (hue < 0.0) hue += 360.0;
        return hue;
    }

    public static double AngularHueDiff(double h1, double h2)
    {
        double diff = Math.Abs(h1 - h2) % 360.0;
        return diff > 180.0 ? 360.0 - diff : diff;
    }

    public static void AssertCardCornersClipped(MainWindow window, PodCardHost card, byte[] pixels)
    {
        int stride = (int)window.Width * 4;
        int bmpW = (int)window.Width;
        int bmpH = (int)window.Height;

        var transform = card.TransformToAncestor(window);
        var bounds = transform.TransformBounds(new Rect(new Size(card.ActualWidth, card.ActualHeight)));
        Console.WriteLine($"cardBorder bounds: Left={bounds.Left}, Top={bounds.Top}, Width={bounds.Width}, Height={bounds.Height}, ActualW={card.ActualWidth}, ActualH={card.ActualHeight}, CanvasLeft={Canvas.GetLeft(card)}, CanvasTop={Canvas.GetTop(card)}");
        int left = (int)Math.Round(bounds.Left);
        int top = (int)Math.Round(bounds.Top);
        int w = (int)Math.Round(bounds.Width);
        int h = (int)Math.Round(bounds.Height);

        // Distance from corner arc center (radius 20) is sqrt(15^2 + 15^2) = 21.21 > 20, but < 23 (inside shell)


        var shell = (Border)window.FindName("ShellBorder");
        var shellBounds = shell.TransformToAncestor(window).TransformBounds(new Rect(new Size(shell.ActualWidth, shell.ActualHeight)));
        double shellBottom = shellBounds.Bottom;

        var corners = new[]
        {
            (left + 4, top + 4),
            (left + w - 6, top + 4),
            (left + 4, top + h - 5),
            (left + w - 6, top + h - 5)
        };

        foreach (var (cx, cy) in corners)
        {
            var p = SamplePixel(pixels, stride, cx, cy, bmpW, bmpH);
            if (cy < shellBottom)
            {
                Check(p.R < 80 && p.G < 80 && p.B < 80, $"Card corner at ({cx},{cy}) inside shell is shell black (R={p.R}, G={p.G}, B={p.B})");
            }
            else
            {
                Check(p.R > 240 && p.G > 240 && p.B > 240, $"Card corner at ({cx},{cy}) outside shell is backdrop white (R={p.R}, G={p.G}, B={p.B})");
            }
        }
    }

    public static void AssertWorkingNormalPixels(MainWindow window, PodCardHost card, byte[] pixels)
    {
        int stride = (int)window.Width * 4;
        int bmpW = (int)window.Width;
        int bmpH = (int)window.Height;

        var transform = card.TransformToAncestor(window);
        var bounds = transform.TransformBounds(new Rect(new Size(card.ActualWidth, card.ActualHeight)));
        int left = (int)Math.Round(bounds.Left);
        int top = (int)Math.Round(bounds.Top);
        int w = (int)Math.Round(bounds.Width);
        int h = (int)Math.Round(bounds.Height);

        // Top-left 10% (first 20 DIPs)
        long sumR1 = 0, sumB1 = 0, count1 = 0;
        for (int x = left + 4; x <= left + 20; x++)
        {
            for (int y = top + 4; y <= top + 18; y++)
            {
                var p = SamplePixel(pixels, stride, x, y, bmpW, bmpH);
                if (p.R < 40 && p.G < 40 && p.B < 40) continue; // skip text/icon
                sumR1 += p.R; sumB1 += p.B; count1++;
            }
        }
        Check(count1 > 0 && sumR1 > sumB1, "Top-left 10% is warmer (R > B) than blue");

        // Right 30% (from 140 to 200 DIPs)
        long sumR2 = 0, sumB2 = 0, count2 = 0;
        for (int x = left + 140; x <= left + w - 4; x++)
        {
            for (int y = top + 4; y <= top + h - 4; y++)
            {
                var p = SamplePixel(pixels, stride, x, y, bmpW, bmpH);
                if (p.R < 40 && p.G < 40 && p.B < 40) continue; // skip text
                sumR2 += p.R; sumB2 += p.B; count2++;
            }
        }

        Check(count2 > 0 && sumB2 > sumR2, "Right 30% is blue (B > R)");
    }

    public static void AssertStateMeanHueAndFaintBlobs(
        MainWindow window,
        PodCardHost card,
        byte[] pixels,
        Color baseColour,
        double targetHue,
        int ownSlot)
    {
        int stride = (int)window.Width * 4;
        int bmpW = (int)window.Width;
        int bmpH = (int)window.Height;

        var transform = card.TransformToAncestor(window);
        var bounds = transform.TransformBounds(new Rect(new Size(card.ActualWidth, card.ActualHeight)));
        int left = (int)Math.Round(bounds.Left);
        int top = (int)Math.Round(bounds.Top);
        int w = (int)Math.Round(bounds.Width);
        int h = (int)Math.Round(bounds.Height);

        // 1. Mean hue within ±20°
        double sumX = 0, sumY = 0;
        int count = 0;
        for (int x = left + 25; x <= left + w - 25; x += 3)
        {
            for (int y = top + 6; y <= top + h - 6; y += 3)
            {
                var p = SamplePixel(pixels, stride, x, y, bmpW, bmpH);
                if (p.R < 40 && p.G < 40 && p.B < 40) continue; // skip black text
                double hue = ColorHue(p.R, p.G, p.B);
                double rad = hue * Math.PI / 180.0;
                sumX += Math.Cos(rad);
                sumY += Math.Sin(rad);
                count++;
            }
        }
        Check(count > 0, "Sampled pixels for mean hue");
        double meanHue = Math.Atan2(sumY, sumX) * 180.0 / Math.PI;
        if (meanHue < 0) meanHue += 360.0;
        double hueDiff = AngularHueDiff(meanHue, targetHue);
        Check(hueDiff <= 20.0, $"Mean hue {meanHue:0.1}° within ±20° of base hue {targetHue:0.1}° (diff={hueDiff:0.1}°)");

        // 2. Faint blobs (S1-S4 skipping ownSlot) differ from plain base colour by ΔRGB >= 8
        var blobs = AntigravityMeshPalettes.Blobs;
        for (int slot = 0; slot < 4; slot++)
        {
            if (slot == ownSlot) continue;
            var blob = blobs[slot];
            int cx = left + (int)Math.Round(Math.Clamp(blob.CentreX * w, 10, w - 10));
            int cy = top + (int)Math.Round(Math.Clamp(blob.CentreY * h, 6, h - 6));

            long rAcc = 0, gAcc = 0, bAcc = 0, nAcc = 0;
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dy = -2; dy <= 2; dy++)
                {
                    var p = SamplePixel(pixels, stride, cx + dx, cy + dy, bmpW, bmpH);
                    if (p.R < 40 && p.G < 40 && p.B < 40) continue;
                    rAcc += p.R; gAcc += p.G; bAcc += p.B; nAcc++;
                }
            }
            Check(nAcc > 0, $"Sampled region over slot {slot} center");
            double avgR = (double)rAcc / nAcc;
            double avgG = (double)gAcc / nAcc;
            double avgB = (double)bAcc / nAcc;
            double deltaRgb = Math.Max(Math.Abs(avgR - baseColour.R),
                             Math.Max(Math.Abs(avgG - baseColour.G),
                                      Math.Abs(avgB - baseColour.B)));
            Check(deltaRgb >= 8.0, $"Slot {slot} at ({cx},{cy}) differs from base ({baseColour.R},{baseColour.G},{baseColour.B}) by ΔRGB={deltaRgb:0.1} >= 8");
        }
    }

    public static void AssertReadyMiniPixels(MainWindow window, PodCardHost card, byte[] pixels)
    {
        int stride = (int)window.Width * 4;
        int bmpW = (int)window.Width;
        int bmpH = (int)window.Height;

        var transform = card.TransformToAncestor(window);
        var bounds = transform.TransformBounds(new Rect(new Size(card.ActualWidth, card.ActualHeight)));
        int left = (int)Math.Round(bounds.Left);
        int top = (int)Math.Round(bounds.Top);
        int w = (int)Math.Round(bounds.Width);
        int h = (int)Math.Round(bounds.Height);

        // Sample at top of card (y = top + 4) in the clear zone
        var samplePoints = new[]
        {
            (left + 15, top + 4),
            (left + 18, top + 4),
            (left + 20, top + 4)
        };
        foreach (var (sx, sy) in samplePoints)
        {
            var p = SamplePixel(pixels, stride, sx, sy, bmpW, bmpH);
            Check(Math.Abs(p.R - 237) <= 2 && Math.Abs(p.G - 237) <= 2 && Math.Abs(p.B - 237) <= 2,
                $"Ready Mini pixel at ({sx},{sy}) is #EDEDED ±2 (R={p.R}, G={p.G}, B={p.B})");
        }
    }

    public static void AssertLauncherMeshFrames(MainWindow window)
    {
        var drawer = (PodLauncherView)typeof(MainWindow).GetField("_launcherView", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;

        // 1. Working
        PetStateManager.Instance.DemoPresets.ShowWorkingCollapsedDemo();
        window.OpenModuleDrawer();
        window.UpdateLayout();
        var bmpWorking = CaptureWindowBitmap(window);
        SaveMeshBitmap(bmpWorking, "mesh-launcher-working");

        var agy = drawer.Circles[0];
        Check(agy.Background is DrawingBrush, "Antigravity's circle has its gradient in Working");
        foreach (var other in drawer.Circles.Skip(1))
        {
            Check(other.Background is SolidColorBrush, $"Other circles are one flat colour ({other.Module.Id})");
        }

        // 2. Approval
        PetStateManager.Instance.DemoPresets.ShowApprovalDemo();
        drawer.Refresh();
        window.UpdateLayout();
        var bmpApproval = CaptureWindowBitmap(window);
        SaveMeshBitmap(bmpApproval, "mesh-launcher-approval");

        Check(agy.Background is DrawingBrush, "Antigravity's circle has its gradient in Approval");

        window.CloseModuleDrawer();
    }

    // --- Cost Probe for §8.3 ---

    public static void RunMeshCostProbe()
    {
        var app = CreateTestApp();
        var window = CreateQuietPod();
        app.MainWindow = window;

        var process = Process.GetCurrentProcess();
        double Private()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            process.Refresh();
            return process.PrivateMemorySize64 / 1048576.0;
        }

        int phase = 0;
        var clock = Stopwatch.StartNew();
        var wallClock = new Stopwatch();
        TimeSpan cpuBefore = TimeSpan.Zero;
        double memBefore = 0;
        long ticksBefore = 0;
        PodCardHost? cardBorder = null;
        MeshGradientSurface? meshSurface = null;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            switch (phase)
            {
                case 0:
                    cardBorder = window.GetCard("antigravity")!;
                    PetStateManager.Instance.DemoPresets.ShowWorkingCollapsedDemo();
                    phase = 1; clock.Restart(); break;
                case 1 when clock.Elapsed.TotalSeconds >= 2.0:
                    meshSurface = cardBorder!.MeshSurface!;
                    ticksBefore = meshSurface.TickCount;
                    cpuBefore = process.TotalProcessorTime;
                    memBefore = Private();
                    wallClock.Restart();
                    phase = 2; clock.Restart(); break;
                case 2 when clock.Elapsed.TotalSeconds >= 10.0:
                    wallClock.Stop();
                    var cpuDelta = process.TotalProcessorTime - cpuBefore;
                    double memAfter = Private();
                    long ticksAfter = meshSurface!.TickCount;
                    long workingTicks = ticksAfter - ticksBefore;
                    double cpuPercent = (cpuDelta.TotalSeconds / wallClock.Elapsed.TotalSeconds) * 100.0;
                    double memDelta = memAfter - memBefore;
                    Console.WriteLine($"Working (collapsed): CPU {cpuPercent:0.0}% of one core, Mem delta {memDelta:+0.0;-0.0;0.0} MB, Surface ticks {workingTicks} (~{workingTicks / wallClock.Elapsed.TotalSeconds:0} fps)");

                    PetStateManager.Instance.DemoPresets.ShowApprovalDemo();
                    phase = 3; clock.Restart(); break;
                case 3 when clock.Elapsed.TotalSeconds >= 2.0:
                    ticksBefore = meshSurface!.TickCount;
                    cpuBefore = process.TotalProcessorTime;
                    memBefore = Private();
                    wallClock.Restart();
                    phase = 4; clock.Restart(); break;
                case 4 when clock.Elapsed.TotalSeconds >= 10.0:
                    wallClock.Stop();
                    cpuDelta = process.TotalProcessorTime - cpuBefore;
                    memAfter = Private();
                    ticksAfter = meshSurface!.TickCount;
                    long approvalTicks = ticksAfter - ticksBefore;
                    cpuPercent = (cpuDelta.TotalSeconds / wallClock.Elapsed.TotalSeconds) * 100.0;
                    memDelta = memAfter - memBefore;
                    Console.WriteLine($"Approval (settled): CPU {cpuPercent:0.0}% of one core, Mem delta {memDelta:+0.0;-0.0;0.0} MB, Surface ticks {approvalTicks}");

                    PetStateManager.Instance.DemoPresets.ShowReadyDemo(false);
                    phase = 5; clock.Restart(); break;
                case 5 when clock.Elapsed.TotalSeconds >= 2.0:
                    ticksBefore = meshSurface!.TickCount;
                    cpuBefore = process.TotalProcessorTime;
                    memBefore = Private();
                    wallClock.Restart();
                    phase = 6; clock.Restart(); break;
                case 6 when clock.Elapsed.TotalSeconds >= 10.0:
                    wallClock.Stop();
                    cpuDelta = process.TotalProcessorTime - cpuBefore;
                    memAfter = Private();
                    ticksAfter = meshSurface!.TickCount;
                    long readyTicks = ticksAfter - ticksBefore;
                    cpuPercent = (cpuDelta.TotalSeconds / wallClock.Elapsed.TotalSeconds) * 100.0;
                    memDelta = memAfter - memBefore;
                    Console.WriteLine($"Ready (mini): CPU {cpuPercent:0.0}% of one core, Mem delta {memDelta:+0.0;-0.0;0.0} MB, Surface ticks {readyTicks}");

                    timer.Stop();
                    window.Close();
                    break;
            }
        };

        timer.Start();
        app.Run(window);
    }
}
