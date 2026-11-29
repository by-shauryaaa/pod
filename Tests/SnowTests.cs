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
        Console.WriteLine("Snow settings (defaults, normalising, the December window) and simulation (building, limit, shrinking, hiding, moving, coverage, budget, going idle) tests passed.");
    }

    static void Run(SnowSimulation sim, double seconds, SnowSurface? surface, SnowOptions o)
    {
        for (double t = 0; t < seconds; t += Dt) sim.Step(Dt, surface, o);
    }

    static void SettingsTests()
    {
        var s = new SnowSettings();
        Check(s.Schedule == SnowSchedule.December && s.Intensity == 2 && s.Speed == 2 && s.Coverage == SnowCoverage.WholeScreen && s.SettleOnPod,
            "defaults: in December, Steady, Normal, whole screen, settles");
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
