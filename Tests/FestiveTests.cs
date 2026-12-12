using System;
using System.Linq;
using AgyPet.Config;
using AgyPet.Controls.Festive;
using AgyPet.Models;

// docs/ultra-festive-plan.md: dates, songs, the lights, the snowman and the sky.
static class FestiveTests
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception("Festive: " + message); }

    const double Dt = 1 / 30.0;

    public static void Run()
    {
        RuleTests();
        SongTests();
        LightTests();
        SnowmanTests();
        TaskbarFestiveTests();
        SkyTests();
        CinemaTests();
        Console.WriteLine("Ultra Festive: dates, long tasks, Christmas songs, lights, snowman, taskbar trees, gifts, Santa, cinema modes and fireworks tests passed.");
    }

    static DateTime At(int month, int day, int h = 12, int m = 0, int s = 0) => new(month == 1 ? 2027 : 2026, month, day, h, m, s);

    static void RuleTests()
    {
        Check(!FestiveRules.IsSeason(At(12, 21, 23, 59)) && FestiveRules.IsSeason(At(12, 22)) && FestiveRules.IsSeason(At(12, 31, 23, 59)), "22 to 31 December");
        Check(FestiveRules.IsSeason(At(1, 1, 0, 5)) && !FestiveRules.IsSeason(At(1, 1, 0, 11)), "and a little of the new year");
        var f = new FestiveSettings();
        Check(f.Schedule == FestiveSchedule.ChristmasWeek && f.Lights && f.Snowman && f.Santa && f.LightsForSongs && f.CinemaThemes, "defaults");
        Check(!f.IsOnAt(At(12, 8)) && f.IsOnAt(At(12, 25)) && new FestiveSettings { Schedule = FestiveSchedule.Always }.IsOnAt(At(7, 1)), "schedules");
        var bad = new FestiveSettings { Schedule = (FestiveSchedule)9 };
        bad.Normalize();
        Check(bad.Schedule == FestiveSchedule.ChristmasWeek, "normalises");
        Check(System.Text.Json.JsonSerializer.Deserialize<AppConfigData>("{}")!.Festive != null, "older configs get defaults");
        Check(System.Text.Json.JsonSerializer.Serialize(new AppConfigData()).Contains("\"Schedule\":\"ChristmasWeek\""), "readable in config.json");

        Check(FestiveRules.Countdown(At(12, 31, 23, 58, 59)) == null && FestiveRules.Countdown(At(12, 30, 23, 59, 30)) == null, "no countdown before the last minute");
        Check(Math.Abs(FestiveRules.Countdown(At(12, 31, 23, 59, 30))!.Value - .5) < 1e-9, "half the lights at 30 seconds");
        Check(FestiveRules.NewYearBetween(At(12, 31, 23, 59, 59), At(1, 1, 0, 0, 0)) && !FestiveRules.NewYearBetween(At(1, 1, 0, 0, 0), At(1, 1, 0, 0, 1)), "fireworks once, at midnight");
        Check(!FestiveRules.NewYearBetween(At(12, 31, 22), At(1, 1, 8)), "none after sleeping through it");
        Check(FestiveRules.SantaHourBetween(At(12, 24, 14, 59, 59), At(12, 24, 15, 0, 0)) && !FestiveRules.SantaHourBetween(At(12, 24, 15, 0, 0), At(12, 24, 15, 0, 1))
            && !FestiveRules.SantaHourBetween(At(12, 23, 14, 59, 59), At(12, 23, 15, 0, 0)), "Santa on the hour on Christmas Eve only");

        var w = new LongTaskWatch();
        w.Update(PetState.Working, At(12, 22, 12, 0));
        w.Update(PetState.NeedsApproval, At(12, 22, 12, 2));
        Check(w.Update(PetState.Done, At(12, 22, 12, 4)) && !w.Update(PetState.Done, At(12, 22, 12, 5)), "a long task counts once, approvals included");
        w.Update(PetState.Working, At(12, 22, 13, 0));
        Check(!w.Update(PetState.Done, At(12, 22, 13, 1)), "a short one doesn't");
        w.Update(PetState.Working, At(12, 22, 14, 0));
        Check(!w.Update(PetState.Error, At(12, 22, 14, 9)) && !w.Update(PetState.Done, At(12, 22, 14, 9)), "nor a failed one");
    }

    static void SongTests()
    {
        foreach (var t in new[] { "Last Christmas", "All I Want for Christmas Is You", "Jingle Bell Rock", "Rudolph the Red-Nosed Reindeer", "Let It Snow! Let It Snow! Let It Snow!",
            "Fairytale of New York (feat. Kirsty MacColl)", "Santa Tell Me", "Petit Papa Noël", "Feliz Navidad", "Carol of the Bells", "Underneath the Mistletoe", "Baby, It's Cold Outside",
            "It’s Beginning to Look a Lot Like Christmas", "Merry Xmas Everybody", "Sleigh Ride", "Winter Wonderland - Remastered 1999", "Silent Night" })
            Check(ChristmasSongs.Matches(t, ""), $"“{t}” is a Christmas song");
        foreach (var t in new[] { "Hells Bells", "Snow (Hey Oh)", "Winter", "Peggy Sue", "Joyride", "Deer Dance", "Santana Medley", "Hollywood", "Stan", "Silver Springs", "", "Snowblind" })
            Check(!ChristmasSongs.Matches(t, ""), $"“{t}” isn't");
        Check(ChristmasSongs.Matches("Cold December Night", "Christmas (Deluxe)"), "the album counts too");
        Check(!ChristmasSongs.Matches("Peggy Sue", "Buddy Holly"), "Buddy Holly isn't holly");
    }

    static void LightTests()
    {
        var l = new LightString(1);
        l.Resize(1280);
        Check(l.Bulbs.Length == 40, $"a bulb every 32 DIPs ({l.Bulbs.Length})");
        Check(l.Bulbs.All(b => b.Y > 0 && b.Y + LightString.BulbLength < LightString.StripHeight - 18), "they and their glow fit the strip");
        Check(l.IsGone && !l.Step(Dt, false, null), "nothing until they're wanted");
        void Run(double s, bool on = true, (double, double, double)? p = null, double alight = 1, bool calm = false) { for (double t = 0; t < s; t += Dt) l.Step(Dt, on, p, alight, calm); }
        Run(1.2);
        Check(l.Bulbs[0].Bright > .2 && l.Bulbs[^1].Bright < .05, "they come on left to right");
        Run(3, calm: true);
        Check(l.Hang == 1 && l.Bulbs.All(b => b.Bright > .95), "then all are on");
        Check(!l.Step(Dt, true, null, calm: true), "steady lights don't redraw");

        double mid = l.Bulbs[20].X;
        Run(1, p: (mid, 30, 0), calm: true);
        Check(l.Bulbs[20].Dim < .25 && l.Bulbs[0].Dim == 1, "bulbs near the pointer dim out of the way");
        Run(1, p: (mid, 400, 0), calm: true);
        Check(l.Bulbs.All(b => b.Dim == 1), "and come back");

        // The dodgy one flickers; a tap fixes it.
        int bad = l.Dodgy;
        Check(bad >= 0, "one bulb is dodgy");
        bool dark = false, lit = false;
        for (int i = 0; i < 600; i++) { l.Step(Dt, true, null); dark |= l.Bulbs[bad].Bright < .2; lit |= l.Bulbs[bad].Bright > .5; }
        Check(dark && lit, "it goes on and off");
        l.Step(Dt, true, (l.Bulbs[bad].X, l.Bulbs[bad].Y + 11, 200));
        Check(l.Dodgy == -1 && l.Bulbs[bad].Flash > .5, "a tap fixes it");
        Run(.1);
        Check(Math.Abs(l.Bulbs[bad].Angle) > .02, "and sets it swinging");
        Run(8);
        Check(l.Bulbs[bad].Angle == 0, "which settles");
        Run(500);
        Check(l.Dodgy >= 0, "another works loose later");

        // The countdown puts them out one by one; off takes the string down.
        Run(2, alight: .5, calm: true);
        Check(l.Bulbs.Count(b => b.Bright > .5) == 20, "half are out halfway through the countdown");
        Run(2, alight: 0, calm: true);
        Check(l.Bulbs.All(b => b.Bright < .05), "all are out at midnight");
        Run(4, on: false);
        Check(l.IsGone, "the string goes away");
    }

    static void SnowmanTests()
    {
        var m = new SnowmanModel(5);
        double scooped = 0, dropped = 0;
        m.GroundAt = _ => 5; m.Scoop = (_, _) => scooped++; m.Drop = (_, v) => dropped += v;
        m.Resize(1280);
        Check(!m.Step(Dt, false, null) && m.IsAway, "no snowman unless wanted");
        void Run(double s, bool wanted = true, (double, double, double, double)? p = null) { for (double t = 0; t < s; t += Dt) m.Step(Dt, wanted, p); }
        Run(120);
        Check(m.Phase == SnowmanPhase.Standing && m.Built == 3, $"he builds himself within two minutes ({m.Phase}, {m.Built})");
        Check(scooped > 100, "out of the drift");
        Check(m.Site is > 150 and < 1100 && m.Has(SnowmanGear.Hat) && m.Has(SnowmanGear.Carrot) && !m.Has(SnowmanGear.Scarf), "a plain one to start with");

        Run(1, p: (m.Site + 50, 60, 10, 0));
        Check(m.Lean < -.05 && m.Worry > .3 && m.LookX > .5 && m.Phase == SnowmanPhase.Standing, "he leans away from a nearby pointer and watches it");
        Run(2, p: (m.Site + 600, 300, 0, 0));
        Check(Math.Abs(m.Lean) < .01, "and relaxes");

        m.Step(Dt, true, (m.Site, 40, 900, 0));
        Check(m.Phase == SnowmanPhase.Fallen && m.Built == 0 && m.Pieces.Count > 40 && dropped > 100, "a swipe knocks him over, into the drift");
        Check(m.Pieces.Where(p => p.Kind == SnowmanModel.PieceKind.Head).All(p => p.Vx > 0), "the way you swiped");
        Run(8);
        Check(m.Pieces.Count == 0, "the pieces clear up");
        Run(160);
        Check(m.Phase == SnowmanPhase.Standing && m.Has(SnowmanGear.Scarf) && !m.Has(SnowmanGear.Fence), "he comes back with a scarf");

        for (int k = 2; k <= 3; k++) { m.Step(Dt, true, (m.Site, 40, 900, 0)); Run(160); }
        Check(m.Has(SnowmanGear.Fence) && m.Has(SnowmanGear.HardHat) && !m.Has(SnowmanGear.Hat), "then a fence, then a hard hat");
        m.Step(Dt, true, (m.Site, 40, 900, 0));
        Check(m.LostHardHat && m.Built == 3, "the hard hat takes the first hit");
        Run(1.2, p: (m.Site + 700, 300, 0, 0));
        m.Step(Dt, true, (m.Site, 40, -900, 0));
        Check(m.Built == 0, "the second gets him");
        Run(160);
        Check(m.Has(SnowmanGear.Sign) && !m.LostHardHat, "finally, a sign");

        // Creeping up buys a moment.
        Run(.3, p: (m.Site, 40, 5, 0));
        Check(m.Built == 3 && !m.LostHardHat, "a slow touch doesn't knock him straight away");
        Run(4, wanted: false);
        Check(m.IsAway, "he melts when it's over");

        // Half-built is fair game too.
        var half = new SnowmanModel(6);
        half.Resize(1280);
        while (half.Built < 2) half.Step(Dt, true, null);
        half.Step(Dt, true, (half.Site, 40, 900, 0));
        Check(half.Phase == SnowmanPhase.Fallen, "half-built, he still falls");
    }

    static void TaskbarFestiveTests()
    {
        var tf = new TaskbarFestiveModel(7);
        double snow = 0;
        double? snowman = 300;
        tf.GroundAt = _ => snow;
        tf.SnowmanSite = () => snowman;
        tf.Resize(1280);

        for (double t = 0; t < 40; t += Dt) tf.Step(Dt, true, null);
        Check(tf.Trees.Count == 0, "no trees when taskbar has no snow");

        snow = 5.0;
        for (double t = 0; t < 80; t += Dt) tf.Step(Dt, true, null);
        Check(tf.Trees.Count is >= 1 and <= 3, $"rare small trees sprout where snow collects ({tf.Trees.Count})");
        Check(tf.Trees.All(tr => tr.Height is >= 15 and <= 24 && Math.Abs(tr.X - 300) >= 58), "trees stay small and clear of the snowman");

        snow = 0.5;
        for (double t = 0; t < 3; t += Dt) tf.Step(Dt, true, null);
        Check(tf.Trees.Count == 0, "trees vanish when snow melts");

        tf.AddLandedGift(500, 11, 0);
        for (double t = 0; t < 30; t += Dt) tf.Step(Dt, false, null);
        Check(tf.Gifts.Count == 1, "landed gifts stay for a while");

        // Moving cursor over a landed gift bursts it into sparkles.
        tf.Step(Dt, false, (500, 5, 20, 0));
        Check(tf.Gifts.Count == 0 && tf.Sparkles.Count > 15, "hovering a gift bursts it into sparkles");
        for (double t = 0; t < 3; t += Dt) tf.Step(Dt, false, null);
        Check(tf.Sparkles.Count == 0, "burst sparkles fade away");
    }

    static void SkyTests()
    {
        var s = new SkyShow(3);
        int landed = 0;
        s.OnGiftLanded = (_, _, _) => landed++;
        s.Resize(1280, 752);
        Check(s.IsIdle, "the sky starts empty");
        s.FlySanta();
        double min = double.MaxValue, max = double.MinValue;
        for (double t = 0; t < SkyShow.SantaSeconds + 3; t += Dt)
        {
            s.Step(Dt);
            if (!s.SantaFlying) continue;
            var (x, y, _) = s.SantaAt(s.Santa);
            min = Math.Min(min, x); max = Math.Max(max, x);
            Check(y > 60 && y < 500, "Santa stays in the sky");
        }
        Check(min < -(SkyShow.SantaLength - 30) && max > 1280 + (SkyShow.SantaLength - 30), "he crosses the whole screen");
        Check(landed is >= 3 and <= 4, $"Santa drops gifts while flying ({landed})");
        Check(s.IsIdle, "and is gone");

        s.StartFireworks(Enumerable.Range(0, 300).Select(i => (300.0 + i, 250.0)).ToList());
        for (double t = 0; t < 4; t += Dt) s.Step(Dt);
        Check(s.Sparks.Count(p => p.Writes && Math.Abs(p.X - p.ToX) < 1 && Math.Abs(p.Y - p.ToY) < 1) == 300, "sparks spell the year");
        for (double t = 0; t < SkyShow.FireworkSeconds + 4; t += Dt)
        {
            s.Step(Dt);
            Check(s.Sparks.Count <= SkyShow.MaxSparks, "within budget");
        }
        Check(s.IsIdle, "the fireworks end");
    }

    static void CinemaTests()
    {
        Check(CinemaSongs.MatchesDune("Dream of Arrakis", "Hans Zimmer", "Dune"), "Dune title matches");
        Check(CinemaSongs.MatchesDune("Kiss the Ring", "Hans Zimmer", "Dune: Part Two"), "Dune contextual track matches");
        Check(!CinemaSongs.MatchesDune("Cornfield Chase", "Hans Zimmer", "Interstellar"), "Interstellar does not trigger Dune");

        Check(CinemaSongs.MatchesDoomsday("Doctor Doom", "Alan Silvestri", "Avengers: Doomsday"), "Doomsday title matches");
        Check(CinemaSongs.MatchesDoomsday("The End Of The World", "Sienna Spiro", "Avengers: Doomsday"), "Doomsday End of the World matches with context");
        Check(!CinemaSongs.MatchesDoomsday("The End Of The World", "Skeeter Davis", "The End of the World"), "1962 original does not trigger Doomsday");

        Check(CinemaRules.IsDoomsdayDay(At(12, 17, 0, 1)) && CinemaRules.IsDoomsdayDay(At(12, 17, 23, 59)), "Dec 17 is all-day Doomsday");
        Check(!CinemaRules.IsDoomsdayDay(At(12, 16)) && !CinemaRules.IsDoomsdayDay(At(12, 18)), "only Dec 17");
        Check(CinemaRules.CameoAt(At(12, 16, 12)) == CinemaTheme.None && CinemaRules.CameoAt(At(12, 17, 12)) == CinemaTheme.None, "no cameo before Dec 18");
        Check(CinemaRules.CameoAt(At(12, 31, 23, 57)) == CinemaTheme.None, "no cameo right before New Year midnight");

        int cameosOnDec20 = 0;
        for (int m = 0; m < 24 * 60; m++)
        {
            var t = At(12, 20, 0, 0).AddMinutes(m);
            if (CinemaRules.CameoAt(t) != CinemaTheme.None && CinemaRules.CameoAt(t.AddMinutes(-1)) == CinemaTheme.None)
                cameosOnDec20++;
        }
        Check(cameosOnDec20 == 8, $"one rare cameo per 3-hour window on Dec 20 ({cameosOnDec20})");

        var spice = new SpiceStormModel(1);
        spice.Resize(1280, 720);
        for (int i = 0; i < 60; i++) spice.Step(Dt, true);
        Check(spice.Opacity > 0.9 && spice.Streaks.Length > 50 && spice.Motes.Length > 30, "spice storm fades in and moves");
        for (int i = 0; i < 60; i++) spice.Step(Dt, false);
        Check(spice.IsGone, "spice storm fades out");

        var aurora = new AuroraModel();
        aurora.Resize(1280);
        for (int i = 0; i < 60; i++) aurora.Step(Dt, true, (300, 40));
        Check(aurora.Opacity > 0.9 && aurora.PointerX == 300, "aurora fades in and tracks top pointer");
        for (int i = 0; i < 60; i++) aurora.Step(Dt, false, null);
        Check(aurora.IsGone, "aurora fades out");
    }
}
