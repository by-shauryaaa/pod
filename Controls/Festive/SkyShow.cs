using System;
using System.Collections.Generic;

namespace AgyPet.Controls.Festive;

// Santa's fly-past (with gift drops) and the New Year's fireworks, with no WPF (docs/ultra-festive-plan.md). Overlay DIPs.
public sealed class SkyShow
{
    public struct Dust { public double X, Y, Vx, Vy, Life, Max, Size; }
    // A spark with a target is part of the year: it flies there, holds, then falls.
    public struct Spark { public double X, Y, Vx, Vy, Life, Max, Size, FromX, FromY, ToX, ToY, Age; public int Colour; public bool Writes; }
    public struct Rocket { public double X, Y, Vy, Top; public int Colour; }
    public struct Gift { public double X, Y, Vx, Vy, Rx, Ry, Rz, Vrx, Vry, Vrz, Size; public int Colour; }

    public const double SantaSeconds = 11, SantaLength = 215, FireworkSeconds = 26;
    public const int Colours = 6, GiftColours = 4, MaxSparks = 2600;
    private const double WriteSeconds = 1.1, HoldSeconds = 7, GiftGravity = 420, GiftMaxFall = 360, GiftBurstRadius = 18;

    private readonly Random _rng;
    private readonly List<double> _dropSchedule = new();
    private double _rocketIn, _fireworks = -1;

    public int Width { get; private set; } = 1;
    public int Height { get; private set; } = 1;
    public readonly List<Dust> DustTrail = new();
    public readonly List<Spark> Sparks = new();
    public readonly List<Rocket> Rockets = new();
    public readonly List<Gift> Gifts = new();
    // 0 to 1 across the screen; negative when he's elsewhere. Direction 1 flies right.
    public double Santa { get; private set; } = -1;
    public int SantaDirection { get; private set; } = 1;
    public double Time { get; private set; }

    // Set by the host: taskbar snow height at x, and callback when a falling gift reaches the snow drift.
    public Func<double, double> GroundAt { get; set; } = _ => 0;
    public Action<double, double, int>? OnGiftLanded { get; set; }

    public SkyShow(int? seed = null) { _rng = seed is int s ? new Random(s) : new Random(); }

    private double Rnd(double a, double b) => a + _rng.NextDouble() * (b - a);

    public bool IsIdle => Santa < 0 && _fireworks < 0 && Sparks.Count == 0 && Rockets.Count == 0 && DustTrail.Count == 0 && Gifts.Count == 0;
    public bool SantaFlying => Santa >= 0;

    public void Resize(int width, int height) { Width = Math.Max(1, width); Height = Math.Max(1, height); }

    public void Clear()
    {
        Santa = -1; _fireworks = -1;
        _dropSchedule.Clear();
        Sparks.Clear(); Rockets.Clear(); DustTrail.Clear(); Gifts.Clear();
    }

    public void FlySanta()
    {
        if (Santa >= 0) return;
        Santa = 0;
        SantaDirection = _rng.Next(2) == 0 ? 1 : -1;
        _dropSchedule.Clear();
        // Schedule 3-4 gifts between t = 0.20 and 0.62 so all finish falling before Santa exits.
        int count = _rng.Next(3, 5);
        for (int i = 0; i < count; i++)
        {
            double baseT = 0.20 + i * (0.42 / Math.Max(1, count - 1));
            _dropSchedule.Add(Math.Clamp(baseT + Rnd(-0.03, 0.03), 0.16, 0.65));
        }
        _dropSchedule.Sort();
    }

    // The sleigh's place at t, and the way it's pointing (radians, nose up positive).
    public (double X, double Y, double Angle) SantaAt(double t)
    {
        double Y(double u) => Height * (.44 - .26 * u) - Math.Sin(u * Math.PI * 2.6) * Height * .035;
        double x = -SantaLength + t * (Width + 2 * SantaLength);
        double slope = (Y(t) - Y(t + .01)) / (.01 * (Width + 2 * SantaLength));
        return (SantaDirection > 0 ? x : Width - x, Y(t), Math.Atan(slope) * .8);
    }

    // year: points that spell it, in overlay DIPs.
    public void StartFireworks(IReadOnlyList<(double X, double Y)> year)
    {
        _fireworks = 0; _rocketIn = .2;
        double cx = Width / 2.0, cy = Height * .42;
        foreach (var (x, y) in year)
        {
            if (Sparks.Count >= MaxSparks) break;
            Sparks.Add(new Spark
            {
                Writes = true, X = cx, Y = cy, FromX = cx + Rnd(-20, 20), FromY = cy + Rnd(-20, 20), ToX = x + Rnd(-.8, .8), ToY = y + Rnd(-.8, .8),
                Age = -1.2 - Rnd(0, .25), Life = 2.4, Max = 2.4, Size = Rnd(1.6, 2.8), Colour = _rng.Next(4) == 0 ? _rng.Next(Colours) : 0
            });
        }
    }

    public void Step(double dt, (double X, double Y)? pointer = null)
    {
        dt = Math.Min(dt, .05);
        Time += dt;
        if (Santa >= 0) StepSanta(dt);
        if (_fireworks >= 0)
        {
            _fireworks += dt;
            if (_fireworks > FireworkSeconds) _fireworks = -1;
            else if ((_rocketIn -= dt) <= 0)
            {
                _rocketIn = Rnd(.35, .95);
                Rockets.Add(new Rocket { X = Rnd(Width * .08, Width * .92), Y = Height, Top = Rnd(Height * .12, Height * .55), Vy = -Rnd(560, 760), Colour = _rng.Next(Colours) });
            }
        }
        StepGifts(dt, pointer);
        StepRockets(dt);
        StepSparks(dt);
        StepDust(dt);
    }

    private void StepSanta(double dt)
    {
        Santa += dt / SantaSeconds;
        if (Santa > 1) { Santa = -1; _dropSchedule.Clear(); return; }
        var (x, y, _) = SantaAt(Santa);

        while (_dropSchedule.Count > 0 && Santa >= _dropSchedule[0])
        {
            _dropSchedule.RemoveAt(0);
            DropGift(x - SantaDirection * 38, y + 6);
        }

        for (int k = 0; k < 2; k++)
            DustTrail.Add(new Dust { X = x - SantaDirection * Rnd(18, 46), Y = y + Rnd(0, 18), Vx = Rnd(-12, 12), Vy = Rnd(4, 22), Life = Rnd(.7, 1.5), Max = 1.5, Size = Rnd(.7, 1.7) });
    }

    private void DropGift(double x, double y)
    {
        if (x < 24 || x > Width - 24) return;
        Gifts.Add(new Gift
        {
            X = x, Y = y,
            Vx = SantaDirection * Rnd(16, 38) + Rnd(-10, 10),
            Vy = Rnd(10, 30),
            Rx = Rnd(0, 6.28), Ry = Rnd(0, 6.28), Rz = Rnd(0, 6.28),
            Vrx = Rnd(-3.2, 3.2), Vry = Rnd(-3.5, 3.5), Vrz = Rnd(-2.5, 2.5),
            Size = Rnd(9.5, 11.8),
            Colour = _rng.Next(GiftColours)
        });
        for (int k = 0; k < 6; k++)
            DustTrail.Add(new Dust { X = x + Rnd(-5, 5), Y = y + Rnd(-4, 4), Vx = Rnd(-24, 24), Vy = Rnd(-12, 18), Life = Rnd(.5, 1.1), Max = 1.1, Size = Rnd(1.0, 2.0) });
    }

    private void StepGifts(double dt, (double X, double Y)? pointer)
    {
        int k = 0;
        for (int i = 0; i < Gifts.Count; i++)
        {
            var g = Gifts[i];
            g.Vy = Math.Min(GiftMaxFall, g.Vy + GiftGravity * dt);
            g.Vx *= Math.Exp(-1.2 * dt);
            g.X = Math.Clamp(g.X + g.Vx * dt, 16, Width - 16);
            g.Y += g.Vy * dt;
            g.Rx += g.Vrx * dt;
            g.Ry += g.Vry * dt;
            g.Rz += g.Vrz * dt;

            if (pointer is (double px, double py))
            {
                double dx = px - g.X, dy = py - g.Y;
                if (dx * dx + dy * dy <= GiftBurstRadius * GiftBurstRadius)
                {
                    BurstGiftSparks(g.X, g.Y);
                    continue;
                }
            }

            if (_rng.NextDouble() < 0.35)
                DustTrail.Add(new Dust { X = g.X + Rnd(-3, 3), Y = g.Y - g.Size * .4, Vx = Rnd(-10, 10), Vy = Rnd(-16, 4), Life = Rnd(.35, .75), Max = .75, Size = Rnd(.8, 1.5) });

            double floor = Height - GroundAt(g.X) - g.Size * .42;
            if (g.Y >= floor)
            {
                OnGiftLanded?.Invoke(g.X, g.Size, g.Colour);
                continue;
            }
            Gifts[k++] = g;
        }
        Gifts.RemoveRange(k, Gifts.Count - k);
    }

    private void BurstGiftSparks(double x, double y)
    {
        for (int q = 0; q < 24 && Sparks.Count < MaxSparks; q++)
        {
            double a = q * 2 * Math.PI / 24 + Rnd(-.12, .12), v = Rnd(70, 175);
            double life = Rnd(.75, 1.35);
            Sparks.Add(new Spark
            {
                X = x, Y = y, Vx = Math.Cos(a) * v, Vy = Math.Sin(a) * v - 40,
                Life = life, Max = life, Size = Rnd(1.3, 2.5), Colour = _rng.Next(Colours)
            });
        }
    }

    private void StepDust(double dt)
    {
        int k = 0;
        for (int i = 0; i < DustTrail.Count; i++)
        {
            var d = DustTrail[i];
            d.Life -= dt; d.X += d.Vx * dt; d.Y += d.Vy * dt;
            if (d.Life > 0) DustTrail[k++] = d;
        }
        DustTrail.RemoveRange(k, DustTrail.Count - k);
    }

    private void StepRockets(double dt)
    {
        int k = 0;
        for (int i = 0; i < Rockets.Count; i++)
        {
            var r = Rockets[i];
            r.Y += r.Vy * dt;
            if (r.Y > r.Top) { Rockets[k++] = r; continue; }
            int n = 70;
            double speed = Rnd(150, 250);
            for (int q = 0; q < n && Sparks.Count < MaxSparks; q++)
            {
                double a = q * 2 * Math.PI / n + Rnd(-.05, .05), v = speed * (q % 3 == 0 ? Rnd(.45, .6) : Rnd(.9, 1));
                double life = Rnd(1.1, 1.9);
                Sparks.Add(new Spark { X = r.X, Y = r.Top, Vx = Math.Cos(a) * v, Vy = Math.Sin(a) * v, Life = life, Max = life, Size = Rnd(1.2, 2.3), Colour = r.Colour });
            }
        }
        Rockets.RemoveRange(k, Rockets.Count - k);
    }

    private void StepSparks(double dt)
    {
        int k = 0;
        for (int i = 0; i < Sparks.Count; i++)
        {
            var s = Sparks[i];
            s.Age += dt;
            if (s.Writes && s.Age < WriteSeconds + HoldSeconds)
            {
                double t = Math.Clamp(s.Age / WriteSeconds, 0, 1), e = 1 - Math.Pow(1 - t, 3);
                s.X = s.FromX + (s.ToX - s.FromX) * e; s.Y = s.FromY + (s.ToY - s.FromY) * e;
                s.Vx = Rnd(-16, 16); s.Vy = Rnd(-8, 16);
                Sparks[k++] = s;
                continue;
            }
            s.Life -= dt;
            if (s.Life <= 0) continue;
            double drag = s.Writes ? 0 : Math.Min(1, 1.5 * dt);
            s.Vx -= s.Vx * drag; s.Vy += 85 * dt - s.Vy * drag;
            s.X += s.Vx * dt; s.Y += s.Vy * dt;
            Sparks[k++] = s;
        }
        Sparks.RemoveRange(k, Sparks.Count - k);
    }
}
