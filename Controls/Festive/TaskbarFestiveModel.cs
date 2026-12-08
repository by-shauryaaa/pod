using System;
using System.Collections.Generic;

namespace AgyPet.Controls.Festive;

// Landed gifts (which stay on the taskbar and burst into sparkles on cursor hover) and rare small Christmas trees
// growing where snow collects along the taskbar. Pure simulation with no WPF.
public sealed class TaskbarFestiveModel
{
    public struct LandedGift
    {
        public double X, H, Size, Yaw, Tilt, Age, MaxAge;
        public int Colour;
    }

    public struct BurstSparkle
    {
        public double X, H, Vx, Vh, Size, Life, MaxLife;
        public int Colour;
        public bool FourPoint;
    }

    public struct PineTree
    {
        public double X, Height, Width, Grow, Sway, SwayVel, Phase;
        public bool Removing;
    }

    public const double MinSnowToSprout = 3.0, MinSnowToKeep = 1.4, BurstRadius = 18;
    private const double Gravity = 360;

    private readonly Random _rng;
    private double _treeCooldown = 4;

    public int Width { get; private set; }
    public double Time { get; private set; }
    public readonly List<LandedGift> Gifts = new();
    public readonly List<BurstSparkle> Sparkles = new();
    public readonly List<PineTree> Trees = new();

    public Func<double, double> GroundAt { get; set; } = _ => 0;
    public Func<double?> SnowmanSite { get; set; } = () => null;
    public Action<double, double>? DropSnow { get; set; }

    public TaskbarFestiveModel(int? seed = null) { _rng = seed is int s ? new Random(s) : new Random(); }

    private double Rnd(double a, double b) => a + _rng.NextDouble() * (b - a);

    public bool IsActive => Gifts.Count > 0 || Sparkles.Count > 0 || Trees.Count > 0;
    public bool IsMoving => Sparkles.Count > 0 || HasActiveAnimation();

    private bool HasActiveAnimation()
    {
        foreach (var t in Trees)
            if ((t.Removing && t.Grow > 0) || (!t.Removing && t.Grow < 1) || Math.Abs(t.Sway) > 0.005 || Math.Abs(t.SwayVel) > 0.02)
                return true;
        foreach (var g in Gifts)
            if (g.Age > g.MaxAge - 1.5) return true;
        return false;
    }

    public void Resize(int width)
    {
        if (width == Width) return;
        Width = width;
        Trees.Clear();
        Gifts.Clear();
        Sparkles.Clear();
        _treeCooldown = 4;
    }

    public void Clear()
    {
        Gifts.Clear();
        Sparkles.Clear();
        Trees.Clear();
        _treeCooldown = 4;
    }

    public void AddLandedGift(double x, double size, int colour)
    {
        if (Width < 100) return;
        double clampedX = Math.Clamp(x, 20, Width - 20);
        Gifts.Add(new LandedGift
        {
            X = clampedX,
            H = GroundAt(clampedX),
            Size = size,
            Colour = colour,
            Yaw = Rnd(-0.45, 0.45),
            Tilt = Rnd(-0.14, 0.14),
            Age = 0,
            MaxAge = Rnd(50, 75)
        });
        // Small snow puff when the gift settles on the drift.
        for (int i = 0; i < 6; i++)
        {
            Sparkles.Add(new BurstSparkle
            {
                X = clampedX + Rnd(-6, 6),
                H = GroundAt(clampedX) + 1.5,
                Vx = Rnd(-32, 32),
                Vh = Rnd(28, 68),
                Size = Rnd(1.3, 2.0),
                Colour = 5, // white snow poof
                Life = .45,
                MaxLife = .45,
                FourPoint = false
            });
        }
    }

    // Returns whether anything visually changed this step.
    public bool Step(double dt, bool treesWanted, (double X, double H, double Vx, double Vh)? pointer, bool hurry = false)
    {
        if (Width < 300 || dt <= 0) return false;
        dt = Math.Min(dt, .12);
        Time += dt;
        bool changed = Sparkles.Count > 0 || Gifts.Count > 0 || Trees.Count > 0;

        StepGifts(dt, pointer);
        StepSparkles(dt);
        StepTrees(dt, treesWanted, pointer, hurry);
        return changed || IsActive;
    }

    private void StepGifts(double dt, (double X, double H, double Vx, double Vh)? pointer)
    {
        int k = 0;
        for (int i = 0; i < Gifts.Count; i++)
        {
            var g = Gifts[i];
            g.Age += dt;
            g.H = GroundAt(g.X);
            if (g.Age >= g.MaxAge) continue;

            if (pointer is (double px, double ph, _, _))
            {
                double cy = g.H + g.Size * .45;
                double dx = px - g.X, dh = ph - cy;
                if (dx * dx + dh * dh <= BurstRadius * BurstRadius)
                {
                    BurstGift(g);
                    continue;
                }
            }
            Gifts[k++] = g;
        }
        Gifts.RemoveRange(k, Gifts.Count - k);
    }

    private void BurstGift(LandedGift g)
    {
        double cy = g.H + g.Size * .45;
        for (int q = 0; q < 26; q++)
        {
            double ang = Rnd(0.15, Math.PI - 0.15);
            double spd = Rnd(65, 195);
            double life = Rnd(.8, 1.55);
            Sparkles.Add(new BurstSparkle
            {
                X = g.X + Rnd(-3, 3),
                H = cy + Rnd(-2, 3),
                Vx = Math.Cos(ang) * spd * (_rng.Next(2) == 0 ? 1 : -1) * .85 + Rnd(-20, 20),
                Vh = Math.Sin(ang) * spd + Rnd(15, 55),
                Size = Rnd(1.4, 2.7),
                Colour = _rng.Next(SkyShow.Colours),
                Life = life,
                MaxLife = life,
                FourPoint = q % 2 == 0
            });
        }
        DropSnow?.Invoke(g.X, 12);
    }

    private void StepSparkles(double dt)
    {
        int k = 0;
        for (int i = 0; i < Sparkles.Count; i++)
        {
            var s = Sparkles[i];
            s.Life -= dt;
            if (s.Life <= 0) continue;
            s.Vh -= Gravity * dt;
            s.Vx *= Math.Exp(-1.1 * dt);
            s.X += s.Vx * dt;
            s.H += s.Vh * dt;
            if (s.H < 0) { s.H = 0; s.Vh = Math.Abs(s.Vh) * .3; }
            Sparkles[k++] = s;
        }
        Sparkles.RemoveRange(k, Sparkles.Count - k);
    }

    private void StepTrees(double dt, bool wanted, (double X, double H, double Vx, double Vh)? pointer, bool hurry)
    {
        int maxTrees = Math.Clamp(Width / 520, 1, 3);
        double? snowmanX = SnowmanSite();

        // Update existing trees (growth, melting, snowman collision, pointer sway).
        int k = 0;
        for (int i = 0; i < Trees.Count; i++)
        {
            var t = Trees[i];
            double snow = GroundAt(t.X);
            bool tooCloseToSnowman = snowmanX is double sx && Math.Abs(t.X - sx) < 58;
            if (!wanted || snow < MinSnowToKeep || tooCloseToSnowman) t.Removing = true;

            if (t.Removing)
            {
                t.Grow = Math.Max(0, t.Grow - dt / 1.1);
                if (t.Grow <= 0) continue;
            }
            else
            {
                t.Grow = Math.Min(1, t.Grow + dt / (hurry ? 0.6 : 1.6));
            }

            if (pointer is (double px, double ph, double vx, _) && Math.Abs(px - t.X) < 22 && ph < t.Height + 10)
                t.SwayVel = Math.Clamp(t.SwayVel + vx * .0025, -2.5, 2.5);

            t.SwayVel += (-28 * t.Sway - 4.2 * t.SwayVel) * dt;
            t.Sway = Math.Clamp(t.Sway + t.SwayVel * dt, -0.28, 0.28);
            if (Math.Abs(t.Sway) < 0.002 && Math.Abs(t.SwayVel) < 0.01) { t.Sway = 0; t.SwayVel = 0; }

            Trees[k++] = t;
        }
        Trees.RemoveRange(k, Trees.Count - k);

        if (!wanted || Trees.Count >= maxTrees) return;

        if (hurry) _treeCooldown = Math.Min(_treeCooldown, 0.8);
        if ((_treeCooldown -= dt) > 0) return;
        _treeCooldown = hurry ? 1.2 : Rnd(10, 22);

        TrySpawnTree(snowmanX);
    }

    private void TrySpawnTree(double? snowmanX)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            double x = Rnd(40, Width - 40);
            // Keep away from the center taskbar icons when the screen is wide enough.
            if (Width > 800 && Math.Abs(x - Width * .5) < Width * .11) continue;
            if (snowmanX is double sx && Math.Abs(x - sx) < 68) continue;
            if (GroundAt(x) < MinSnowToSprout) continue;

            bool nearOther = false;
            foreach (var other in Trees)
                if (Math.Abs(other.X - x) < 250) { nearOther = true; break; }
            if (nearOther) continue;

            double h = Rnd(16, 23);
            Trees.Add(new PineTree
            {
                X = x,
                Height = h,
                Width = h * .62,
                Grow = 0.02,
                Phase = Rnd(0, 6.28)
            });
            return;
        }
    }
}
