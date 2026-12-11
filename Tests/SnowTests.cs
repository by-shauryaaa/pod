using System;
using System.Linq;
using AgyPet.Config;
using AgyPet.Controls.Snow;

// docs/snow-plan.md: settings, the season, and the physics of the pile on the pod.
static class SnowTests
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception("Snow: " + message); }

    const double Dt = 1 / 60.0;
    // A 1920 × 1032 work area with a 206 × 46 Working pill 8 below the top, centred.
    static SnowSurface Pod(double width = 206) => new(960 - width / 2, 8, width, 46);
    static SnowOptions Falling(double density = .0063, bool wholeScreen = true, bool settle = true) => new(density, 1, wholeScreen, settle, true);
    static readonly SnowOptions Stopped = new(.0063, 1, true, true, false);

    public static void Run()
    {
        SettingsTests();
        PileTests();
        ReleaseTests();
        MovementTests();
        BudgetTests();
        DriftTests();
        IcicleTests();
        FrostTests();
        Console.WriteLine("Snow settings (defaults, normalising, the December window) and simulation (building, limit, shrinking, hiding, moving, coverage, budget, going idle), taskbar drift, icicle and frost tests passed.");
    }

    static void Run(SnowSimulation sim, double seconds, SnowSurface? surface, SnowOptions o)
    {
        for (double t = 0; t < seconds; t += Dt) sim.Step(Dt, surface, o);
    }

    static void SettingsTests()
    {
        var s = new SnowSettings();
        Check(s.Schedule == SnowSchedule.December && s.Intensity == 2 && s.Speed == 2 && s.Coverage == SnowCoverage.WholeScreen && s.SettleOnPod
            && s.SettleOnTaskbar && s.FrostPod, "defaults: in December, Steady, Normal, whole screen, settles, frosts");
        Check(SnowSettings.IntensityNames[s.Intensity] == "Steady" && SnowSettings.SpeedNames[s.Speed] == "Normal", "default names");
        var bad = new SnowSettings { Intensity = 9, Speed = -3, Schedule = (SnowSchedule)42, Coverage = (SnowCoverage)7 };
        bad.Normalize();
        Check(bad.Intensity == 4 && bad.Speed == 0 && bad.Schedule == SnowSchedule.December && bad.Coverage == SnowCoverage.WholeScreen, "normalises out-of-range values");
        Check(!SnowSettings.IsSeason(new DateTime(2026, 11, 30)) && SnowSettings.IsSeason(new DateTime(2026, 12, 1))
            && SnowSettings.IsSeason(new DateTime(2027, 1, 6, 23, 0, 0)) && !SnowSettings.IsSeason(new DateTime(2027, 1, 7)), "season is 1 Dec to 6 Jan");
        Check(new SnowSettings { Schedule = SnowSchedule.Always }.IsOnAt(new DateTime(2026, 7, 1)), "Always snows in July");
        Check(!new SnowSettings { Schedule = SnowSchedule.Off }.IsOnAt(new DateTime(2026, 12, 25)), "Off never snows");
        Check(new SnowSettings { Intensity = 4 }.Density > new SnowSettings { Intensity = 0 }.Density, "Blizzard is denser than Flurries");
        Check(new SnowSettings { Speed = 4 }.SpeedFactor > new SnowSettings { Speed = 0 }.SpeedFactor, "Fast is faster than Floaty");
        Check(!s.OnBattery, "Snow on battery defaults to off");

        Check(AgyPet.Native.BatteryStatus.ShouldThrottlePower(new AgyPet.Native.BatteryReading(true, 80, false, false, null, null)), "Unplugged battery throttles");
        Check(!AgyPet.Native.BatteryStatus.ShouldThrottlePower(new AgyPet.Native.BatteryReading(true, 80, true, true, null, null)), "AC without Energy Saver does not throttle");
        Check(AgyPet.Native.BatteryStatus.ShouldThrottlePower(new AgyPet.Native.BatteryReading(true, 80, true, true, null, null, EnergySaver: true)), "Energy Saver throttles even on AC");
        Check(!AgyPet.Native.BatteryStatus.ShouldThrottlePower(new AgyPet.Native.BatteryReading(false, 0, false, false, null, null)), "Desktop without battery does not throttle");
        // The cached check gives the same answers straight from GetSystemPowerStatus's flags.
        Check(AgyPet.Native.BatteryStatus.ThrottleFromStatus(0, 0, 0), "Status: unplugged battery throttles");
        Check(!AgyPet.Native.BatteryStatus.ThrottleFromStatus(1, 8, 0), "Status: charging on AC does not throttle");
        Check(AgyPet.Native.BatteryStatus.ThrottleFromStatus(1, 8, 1), "Status: Energy Saver throttles on AC");
        Check(!AgyPet.Native.BatteryStatus.ThrottleFromStatus(0, 128, 1), "Status: no battery never throttles");
        var savedReader = AgyPet.Native.BatteryStatus.Reader;
        try
        {
            AgyPet.Native.BatteryStatus.Reader = () => new AgyPet.Native.BatteryReading(true, 50, false, false, null, null);
            Check(AgyPet.Native.BatteryStatus.IsPowerThrottled(), "IsPowerThrottled follows a test reader");
            AgyPet.Native.BatteryStatus.Reader = () => new AgyPet.Native.BatteryReading(true, 50, true, true, null, null);
            Check(!AgyPet.Native.BatteryStatus.IsPowerThrottled(), "IsPowerThrottled isn't cached for a test reader");
        }
        finally { AgyPet.Native.BatteryStatus.Reader = savedReader; }

        // Floaty (0.45x speed) scales spawn rate gently so slower snow isn't 2x denser.
        var floatySim = new SnowSimulation(99);
        floatySim.Resize(1280, 752);
        Run(floatySim, 70, null, Falling(new SnowSettings { Intensity = 0 }.Density) with { SpeedFactor = new SnowSettings { Speed = 0 }.SpeedFactor });
        var normalSim = new SnowSimulation(99);
        normalSim.Resize(1280, 752);
        Run(normalSim, 70, null, Falling(new SnowSettings { Intensity = 0 }.Density) with { SpeedFactor = 1.0 });
        Check(floatySim.Flakes.Count < normalSim.Flakes.Count * 1.6, $"Floaty stays reasonably sparse ({floatySim.Flakes.Count} vs {normalSim.Flakes.Count} at Normal)");
        var json = System.Text.Json.JsonSerializer.Serialize(new AppConfigData());
        Check(json.Contains("\"Snow\"") && json.Contains("\"Schedule\":\"December\""), "saved as Snow with readable enums");
        var back = System.Text.Json.JsonSerializer.Deserialize<AppConfigData>("{}")!;
        Check(back.Snow != null && back.Snow.Schedule == SnowSchedule.December, "older configs get default snow settings");
    }

    static void PileTests()
    {
        var sim = new SnowSimulation(1);
        sim.Resize(1920, 1032);
        Run(sim, 60, Pod(), Falling(density: .0183));
        Check(sim.Support is (int a, int b) && a >= 857 && b <= 1063, "the pile sits over the shell");
        Check(sim.PileVolume > 200, $"a minute of Blizzard builds a pile (volume {sim.PileVolume:0})");
        Check(Math.Abs(sim.Cap - 7) < 1e-9, "the limit is one below the 8 DIP gap");
        Check(sim.MaxPileHeight <= sim.Cap + 1.6, $"the pile stays within its limit (max {sim.MaxPileHeight:0.0})");
        // The ends taper: the middle of the shell holds more than the rounded caps.
        double middle = sim.Pile.Skip(940).Take(40).Average(), cap = sim.Pile.Skip(858).Take(8).Average();
        Check(middle > cap, $"the ends taper (middle {middle:0.0}, cap {cap:0.0})");
        Check(sim.Grains.Count > 0 || sim.Ground.Any(g => g > 0), "snow has spilled off the pod");

        var bare = new SnowSimulation(2);
        bare.Resize(1920, 1032);
        Run(bare, 30, Pod(), Falling(settle: false));
        Check(bare.PileVolume == 0 && bare.Support == null, "with settling off nothing piles up");

        var flush = new SnowSimulation(3);
        flush.Resize(1920, 1032);
        Run(flush, 20, new SnowSurface(857, 0, 206, 46), Falling());
        Check(flush.PileVolume == 0, "a pod with no gap above it holds no snow");
    }

    static void ReleaseTests()
    {
        // Shrinking: a mod leaves, the shell pulls in, snow past its new ends falls.
        var sim = new SnowSimulation(4);
        sim.Resize(1920, 1032);
        var wide = Pod(409);
        Run(sim, 40, wide, Falling(density: .0183));
        double before = sim.PileVolume;
        Check(sim.Pile.Skip(760).Take(40).Sum() > 0, "the wide pod has snow near its left end");
        int grainsBefore = sim.Grains.Count;
        sim.Step(Dt, Pod(206), Stopped);
        Check(sim.Pile.Take(857).Sum() == 0 && sim.Pile.Skip(1063).Sum() == 0, "no snow is left past the shrunk shell");
        Check(sim.PileVolume < before && sim.Grains.Count > grainsBefore, "the snow past the ends came loose");

        // Hiding: the surface vanishes and everything falls after a short hang.
        double kept = sim.PileVolume;
        Check(kept > 0, "the smaller pod kept its snow");
        sim.Step(Dt, null, Stopped);
        Check(sim.PileVolume == 0 && sim.Support == null, "with no surface the whole pile comes loose");
        var hanging = sim.Grains.Where(g => g.Hang > 0).ToList();
        Check(hanging.Count > 0, "the slab hangs for a beat before it falls");

        // Everything lands, melts and the simulation goes idle.
        Run(sim, 60, null, Stopped);
        Check(sim.Grains.Count == 0 && sim.Flakes.Count == 0, "all the loose snow has landed");
        Run(sim, 600, null, Stopped);
        Check(sim.IsIdle, "the taskbar drift melts and the simulation goes idle");
    }

    static void MovementTests()
    {
        // Dragging the pod 100 DIPs right carries its pile.
        var sim = new SnowSimulation(5);
        sim.Resize(1920, 1032);
        Run(sim, 40, Pod(), Falling(density: .0183));
        double before = sim.PileVolume;
        Check(before > 50, "pile before moving");
        for (int i = 1; i <= 100; i++) sim.Step(Dt, new SnowSurface(857 + i, 8, 206, 46), Stopped);
        Check(sim.Pile.Take(950).Sum() < 1 && sim.Pile.Skip(960).Take(200).Sum() > 0, "the pile moved with the pod");
        Check(sim.PileVolume > before * .5, $"most of the pile came along ({sim.PileVolume:0} of {before:0})");

        // Growing: a mod joins, the shell widens around the existing snow, new ends start bare.
        var grow = new SnowSimulation(6);
        grow.Resize(1920, 1032);
        Run(grow, 30, Pod(), Falling(density: .0183));
        grow.Step(Dt, Pod(409), Stopped);
        Check(grow.Pile.Skip(760).Take(60).Sum() == 0, "the new part of the shell starts bare");
        Check(grow.Pile.Skip(900).Take(120).Sum() > 0, "the snow already there stays");
    }

    static void DriftTests()
    {
        // Every intensity builds a drift you can see, Flurries included, deeper the harder it snows and never past the cap.
        double last = 0;
        for (int i = 0; i < SnowSettings.IntensityNames.Length; i++)
        {
            var sim = new SnowSimulation(20 + i);
            sim.Resize(800, 60);
            Run(sim, 600, null, Falling(new SnowSettings { Intensity = i }.Density));
            double mean = sim.Ground.Average();
            Check(mean > 2, $"{SnowSettings.IntensityNames[i]} builds a drift ({mean:0.0})");
            Check(mean > last, $"{SnowSettings.IntensityNames[i]} is deeper than the one before ({mean:0.0} after {last:0.0})");
            Check(sim.MaxGround <= SnowSimulation.GroundMax, "the drift stays within its cap");
            last = mean;

            // It's still there a minute after the snow stops, and gone within ten.
            Run(sim, 10, null, Stopped);
            sim.Flakes.Clear();
            Check(sim.IsStill && !sim.IsIdle, "with nothing falling, only the drift is left");
            double before = sim.Ground.Average();
            sim.Melt(30, true);
            Check(sim.Ground.Average() < before && sim.Ground.Average() > before * .5, "it melts slowly");
            sim.Melt(570, true);
            Check(sim.IsIdle, $"a {SnowSettings.IntensityNames[i]} drift melts within ten minutes (max {sim.MaxGround:0.00})");
        }

        var off = new SnowSimulation(30);
        off.Resize(800, 60);
        Run(off, 120, null, Falling() with { SettleGround = false });
        Check(off.MaxGround == 0, "with Settle on the taskbar off there's no drift");
        Run(off, 120, null, Falling());
        Check(off.MaxGround > 0, "turning it on starts one");
        off.Melt(1, false);
        Check(off.MaxGround == 0, "turning it off clears it");
    }

    static void IcicleTests()
    {
        var sim = new SnowSimulation(40);
        sim.Resize(1920, 1032);
        var icy = Falling() with { Ice = 1 };
        Run(sim, 20, Pod(), Falling());
        Check(!sim.Icicles.Any(i => i.Len > 0), "no icicles until the pod is frosty");
        Run(sim, 400, Pod(), icy);
        var grown = sim.Icicles.Where(i => i.Len > 0).ToList();
        Check(grown.Count >= 4, $"a frosty pod grows icicles ({grown.Count})");
        Check(grown.All(i => i.Len <= i.Max + 1e-9 && Math.Abs(i.Dx) <= 103), "they hang under the pod, within their length");
        Check(grown.All(i => sim.IcicleRoot(i) is var (x, y) && x > 857 && x < 1063 && y > 40 && y <= 54), "from its bottom edge");

        // Even in Flurries, a dripping pod leaves enough snow below it for the icicles to stand in.
        var light = new SnowSimulation(41);
        light.Resize(1920, 400);
        Run(light, 900, Pod(), icy with { Density = new SnowSettings { Intensity = 0 }.Density });
        light.SnapIcicles();
        Run(light, 4, Pod(), Stopped);
        int up = light.Shards.Count(s => s.Stuck);
        Check(up >= 3, $"icicles stand up in a Flurries drift ({up})");

        bool dripped = false;
        for (int i = 0; i < 60 * 40 && !dripped; i++) { sim.Step(Dt, Pod(), icy); dripped = sim.Drops.Count > 0; }
        Check(dripped, "they drip");

        // Opening a card snaps them off; deep snow holds them upright, a bare taskbar shatters them.
        int hanging = sim.Icicles.Count(i => i.Len > 2);
        for (int i = 0; i < sim.Ground.Length; i++) sim.Ground[i] = 8;
        sim.SnapIcicles();
        Check(sim.Icicles.All(i => i.Len == 0) && sim.Shards.Count == hanging, "snapping drops every icicle");
        Run(sim, 4, null, Stopped);
        Check(sim.Shards.Count == hanging && sim.Shards.All(s => s.Stuck && s.Tip < 8 && s.Y < 1032), "they land upright in the drift");
        sim.Flakes.Clear(); sim.Grains.Clear(); sim.Drops.Clear();
        sim.Melt(900, true);
        Check(sim.Shards.Count == 0 && sim.IsIdle, "and melt with it");

        Run(sim, 200, Pod(), icy with { SettleGround = false });
        Check(sim.Icicles.Any(i => i.Len > 2), "they grow back");
        Run(sim, 5, null, Stopped with { SettleGround = false });
        Check(sim.Shards.Count == 0, "the pod closing drops them, and a bare taskbar shatters them");

        // A narrower pod sheds the ones past its new ends.
        Run(sim, 200, Pod(409), icy);
        Check(sim.Icicles.Any(i => i.Len > 0 && Math.Abs(i.Dx) > 103), "a wide pod has icicles further out");
        sim.Step(Dt, Pod(206), icy);
        Check(!sim.Icicles.Any(i => i.Len > 0 && Math.Abs(i.Dx) > 103), "shrinking drops them");
    }

    static void FrostTests()
    {
        var f = new FrostModel();
        f.Step(60, false, false, null, false);
        Check(f.Level == 0, "an idle pod stays bare");
        for (int i = 0; i < 12; i++) f.Step(60, true, false, null, false);
        Check(f.Level is > .4 and < .5 && f.Ice == 0, $"twelve minutes frosts it nearly half over, no icicles yet ({f.Level:0.00})");
        for (int i = 0; i < 14; i++) f.Step(60, true, false, null, false);
        Check(f.Level == 1 && f.Ice == 1, "it's solid after 25 minutes");
        f.Step(60, false, false, null, false);
        Check(f.Level is > .7 and < .9, "a short close keeps most of it");
        f.Step(.7, true, true, null, false);
        Check(f.Level == 0, "an approval melts it at once");
        f.Step(35, false, false, null, true);
        Check(f.Level == 1, "Preview freezes it in under a minute");
        f.Step(7, false, false, null, false);
        Check(f.Level == 0, "and it thaws afterwards");

        // A Pomodoro's focus freezes it and the break thaws it.
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var s = AgyPet.Modules.Pomodoro.PomodoroEngine.Start(25, 5, 3, now);
        double At(double minutes)
        {
            var t = now.AddMinutes(minutes);
            return FrostModel.TimerLevel(AgyPet.Modules.Pomodoro.PomodoroEngine.Advance(s, t, new(true, true)).State, t) ?? -1;
        }
        Check(At(0) == 0 && Math.Abs(At(12.5) - .5) < 1e-6 && At(24.9) > .99, "focus freezes the pod as it runs");
        Check(At(25.01) > .99 && Math.Abs(At(27.5) - .5) < 1e-6 && At(29.99) < .01, "the break thaws it");
        Check(FrostModel.TimerLevel(AgyPet.Modules.Pomodoro.PomodoroState.Idle, now) == null, "with no session the pod freezes by itself");
        var follow = new FrostModel();
        for (int i = 0; i < 30; i++) follow.Step(1, false, false, .5, false);
        Check(Math.Abs(follow.Level - .5) < 1e-6, "the frost follows the timer even with the pod closed");

        // The pattern: thick at the ends, nearly clear over the text.
        var field = new FrostField(1, 1.3, 23);
        double Mean(int x0, int x1, int y0, int y1)
        {
            double sum = 0;
            for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) sum += Math.Max(field.Line[y * field.Width + x], field.Haze[y * field.Width + x]);
            return sum / ((x1 - x0) * (y1 - y0));
        }
        double end = Mean(4, 16, 10, 36), text = Mean(60, 160, 12, 34);
        Check(end > .3 && text < .08, $"frost is thick at the ends and clear over the text (end {end:0.00}, text {text:0.00})");
        Check(field.LineBirth.Max() <= 1 - FrostField.Fade + 1e-6 && field.HazeBirth.Max() <= 1 - FrostField.Fade + 1e-6, "everything has frozen by level 1");
    }

    static void BudgetTests()
    {
        // Around the pod: no flakes far from it.
        var near = new SnowSimulation(7);
        near.Resize(1920, 1032);
        Run(near, 10, Pod(), Falling(wholeScreen: false));
        Check(near.Flakes.Count > 0 && near.Flakes.All(f => f.BaseX > 857 - 80 && f.BaseX < 1063 + 80), "around the pod keeps flakes near it");

        var whole = new SnowSimulation(8);
        whole.Resize(1920, 1032);
        Run(whole, 10, Pod(), Falling());
        Check(whole.Flakes.Any(f => f.X < 300) && whole.Flakes.Any(f => f.X > 1600), "whole screen spreads flakes across it");
        Run(whole, 40, Pod(), Falling());
        Check(whole.Flakes.Count is > 200 and < 900, $"Steady keeps a few hundred flakes on screen ({whole.Flakes.Count})");

        var blizzard = new SnowSimulation(9);
        blizzard.Resize(3840, 2100);
        Run(blizzard, 90, Pod(), new SnowOptions(.0183, .45, true, true, true));
        Check(blizzard.Flakes.Count <= SnowSimulation.MaxFlakes && blizzard.Grains.Count <= SnowSimulation.MaxGrains, "flakes and grains stay within the caps");

        // When it stops snowing, what's falling still lands.
        Run(whole, 120, null, Stopped);
        Check(whole.Flakes.Count == 0, "flakes in the air land after the snow stops");
    }
}
