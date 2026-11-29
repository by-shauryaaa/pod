using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls.EdgeLight;
using AgyPet.Native;

// docs/edge-light-plan.md: settings, colour, the band's shape, when it shows, and the pointer dodge.
static class EdgeLightTests
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception("Edge light: " + message); }

    public static void Run()
    {
        SettingsTests();
        ColourTests();
        ShapeTests();
        RuleTests();
        CameraTests();
        MiniTests();
        Console.WriteLine("Edge light settings, colour temperature, band shape, show rules, pointer dodge, camera detection and AOD mini tests passed.");
    }

    static void SettingsTests()
    {
        var s = new EdgeLightSettings();
        Check(s.Mode == EdgeLightMode.Off && s.Brightness == 3 && s.Warmth == 3 && s.Width == 1 && s.DodgePointer,
            "defaults: off, Bright, White, Medium, moves out of the way");
        Check(EdgeLightSettings.BrightnessNames[s.Brightness] == "Bright" && EdgeLightSettings.WarmthNames[s.Warmth] == "White"
            && EdgeLightSettings.WidthNames[s.Width] == "Medium", "default names");
        var bad = new EdgeLightSettings { Mode = (EdgeLightMode)9, Brightness = 12, Warmth = -1, Width = 9 };
        bad.Normalize();
        Check(bad.Mode == EdgeLightMode.Off && bad.Brightness == 4 && bad.Warmth == 0 && bad.Width == 4, "normalises out-of-range values");
        Check(new EdgeLightSettings { Brightness = 0 }.Opacity < new EdgeLightSettings { Brightness = 4 }.Opacity, "brighter is more opaque");
        Check(new EdgeLightSettings { Brightness = 4 }.Opacity == 1, "Max is fully opaque");
        double medium = new EdgeLightSettings().BandFor(1920, 1032);
        Check(medium > 70 && medium < 120, $"Medium band on 1080p is a sensible size ({medium})");
        for (int i = 1; i < EdgeLightSettings.WidthNames.Length; i++)
            Check(new EdgeLightSettings { Width = i - 1 }.BandFor(1920, 1032) < new EdgeLightSettings { Width = i }.BandFor(1920, 1032), $"width step {i} is wider");
        double widest = new EdgeLightSettings { Width = 4 }.BandFor(1920, 1032);
        Check(widest >= 250, $"Widest reaches a quarter of the way in ({widest})");
    }

    static void ColourTests()
    {
        Color white = EdgeLightSettings.KelvinToColor(6500);
        Check(white.R == 255 && white.G >= 250 && white.B >= 245, $"6500 K is near white ({white})");
        Color candle = EdgeLightSettings.KelvinToColor(2700);
        Check(candle.R == 255 && candle.B < 170 && candle.G > candle.B, $"2700 K is warm orange ({candle})");
        Color cool = EdgeLightSettings.KelvinToColor(8000);
        Check(cool.B == 255 && cool.R < 235, $"8000 K is bluish ({cool})");
        for (int i = 1; i < EdgeLightSettings.WarmthNames.Length; i++)
        {
            Color a = new EdgeLightSettings { Warmth = i - 1 }.Color, b = new EdgeLightSettings { Warmth = i }.Color;
            Check(b.B > a.B || (a.B == 255 && b.B == 255), $"warmth step {i} is cooler");
        }
    }

    static void ShapeTests()
    {
        const double W = 1920, H = 1032, Band = 93;
        // Profile: dark at both ends, bright in the core.
        var p = EdgeLightLayer.Profile;
        Check(p[0].Alpha == 0 && p[^1].Alpha == 0 && p[0].Offset == 0 && p[^1].Offset == 1, "profile fades at both sides");
        for (int i = 1; i < p.Length; i++) Check(p[i].Offset > p[i - 1].Offset, "profile offsets ascend");
        // The middle of the screen is dark; the band's core is fully bright on every side.
        Check(EdgeLightLayer.AlphaAt(new Point(W / 2, H / 2), W, H, Band) == 0, "centre is dark");
        double core = Band * .4;
        Check(EdgeLightLayer.AlphaAt(new Point(W / 2, core), W, H, Band) == 1, "top core is bright");
        Check(EdgeLightLayer.AlphaAt(new Point(W / 2, H - core), W, H, Band) == 1, "bottom core is bright");
        Check(EdgeLightLayer.AlphaAt(new Point(core, H / 2), W, H, Band) == 1, "left core is bright");
        Check(EdgeLightLayer.AlphaAt(new Point(W - core, H / 2), W, H, Band) == 1, "right core is bright");
        // The very corner is outside the rounded outer edge.
        Check(EdgeLightLayer.AlphaAt(new Point(1, 1), W, H, Band) == 0, "the outer corner is rounded off");
        // Along the corner's diagonal the core is still bright: corners are concentric with the band.
        double r = EdgeLightLayer.CornerRadius(Band, W, H);
        double d = (r - core) / Math.Sqrt(2);
        Check(Math.Abs(EdgeLightLayer.AlphaAt(new Point(r - d, r - d), W, H, Band) - 1) < 1e-9, "corner core is as bright as the edges");
        // Continuity where a straight edge meets a corner.
        double a1 = EdgeLightLayer.AlphaAt(new Point(r + .01, core), W, H, Band), a2 = EdgeLightLayer.AlphaAt(new Point(r - .01, core), W, H, Band);
        Check(Math.Abs(a1 - a2) < .01, "no step where edge meets corner");
        // A tiny area shrinks the corner rather than overlapping.
        Check(EdgeLightLayer.CornerRadius(Band, 200, 150) <= 75, "corner radius fits small areas");
    }

    static void RuleTests()
    {
        Check(!EdgeLightRules.Triggered(EdgeLightMode.Off, true), "Off ignores the camera");
        Check(EdgeLightRules.Triggered(EdgeLightMode.WithCamera, true) && !EdgeLightRules.Triggered(EdgeLightMode.WithCamera, false), "With the camera follows it");
        Check(EdgeLightRules.Triggered(EdgeLightMode.Always, false), "Always is always");
        Check(EdgeLightRules.ShouldShow(true, null, false, false), "shows when triggered");
        Check(!EdgeLightRules.ShouldShow(true, false, false, false), "tray toggle can turn it off");
        Check(EdgeLightRules.ShouldShow(false, true, false, false), "tray toggle can turn it on");
        Check(EdgeLightRules.ShouldShow(false, false, true, false), "preview wins");
        Check(!EdgeLightRules.ShouldShow(true, true, true, true), "never on the lock screen");

        const double W = 1920, H = 1032, Band = 93;
        Check(EdgeLightRules.PointerNear(new Point(W / 2, 10), W, H, Band), "pointer on the top band");
        Check(EdgeLightRules.PointerNear(new Point(Band + 30, H / 2), W, H, Band), "pointer just inside the band");
        Check(!EdgeLightRules.PointerNear(new Point(W / 2, H / 2), W, H, Band), "pointer in the middle");
        Check(!EdgeLightRules.PointerNear(new Point(-200, 10), W, H, Band), "pointer on another display");
    }

    static void MiniTests()
    {
        int toggles = 0;
        var mini = new AgyPet.Modules.Minis.EdgeLightMini(() => toggles++);
        int changes = 0;
        mini.MiniPresentationChanged += (_, _) => changes++;
        Check(!mini.DefaultEnabled, "the mini is off by default, like every mini but Date & time");
        var off = mini.MiniPresentation;
        Check(off.Visible && off.Text == "Edge light" && off.Surface == AgyPet.Modules.Minis.EdgeLightMini.OffSurface, "grey while the light is off");
        mini.OnMiniClicked();
        Check(toggles == 1, "clicking toggles the light");
        mini.SetLightOn(true);
        Check(changes == 1 && mini.MiniPresentation.Surface == SettingsService.Instance.EdgeLight.Color, "lit in the light's colour while on");
        mini.SetLightOn(true);
        Check(changes == 1, "no change event when nothing changed");
        mini.SetLightOn(false);
        Check(changes == 2 && mini.MiniPresentation.Surface == AgyPet.Modules.Minis.EdgeLightMini.OffSurface, "grey again when off");
        Check(AgyPet.Modules.Minis.MiniRegistry.Get(AgyPet.Modules.Minis.EdgeLightMini.Id) is AgyPet.Modules.Minis.EdgeLightMini, "registered as a built-in mini");
        Check(AgyPet.Modules.Minis.MiniRegistry.ActiveGroups.Any(g => g.Header == "Edge light"), "listed in Settings → AOD → Minis");
    }

    static void CameraTests()
    {
        Check(CameraActivity.IsActive(133000000000000000L, 0L), "started and not stopped is in use");
        Check(!CameraActivity.IsActive(133000000000000000L, 133000000100000000L), "stopped is not in use");
        Check(!CameraActivity.IsActive(null, null), "never used is not in use");
        Check(!CameraActivity.IsActive(0L, 0L), "zero start is not in use");
        // The real query never throws, whatever the machine has.
        _ = CameraActivity.IsInUse();
    }
}
