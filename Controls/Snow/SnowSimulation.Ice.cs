using System;
using System.Collections.Generic;

namespace AgyPet.Controls.Snow;

// Icicles under the pod: they grow once it's frosty, drip dents into the drift, and snap off when a card opens.
public sealed partial class SnowSimulation
{
    // Dx: from the shell's centre, so icicles travel with the pod. Max and Len in DIPs; Drip: seconds to the next drop.
    public struct Icicle { public double Dx, Max, Len, W, Threshold, Drip; }
    public struct Drop { public double X, Y, Vx, Vy, Size, Life; }
    // A snapped icicle: root at Y, tip Len below. Stuck: standing in the drift, its tip Tip above the taskbar.
    public struct Shard { public double X, Y, Vy, Len, W, Angle, Spin, Delay, Tip; public bool Stuck; }

    public const double IcicleGrowth = .1;
    private const double IceInset = 18, DripMinLength = 4, StandDepth = 2;
    private const int IcicleSlots = 64, MaxShards = 160;

    public readonly List<Icicle> Icicles = new();
    public readonly List<Drop> Drops = new();
    public readonly List<Shard> Shards = new();

    private SnowSurface _iceSurface;

    // Where the icicles hang, in overlay DIPs: the pod's bottom edge at this x, a little inside the shell.
    public (double X, double Y) IcicleRoot(Icicle i)
    {
        var s = _iceSurface;
        double x = s.CentreX + i.Dx, r = s.Height / 2;
        double past = Math.Max(0, Math.Abs(i.Dx) - (s.Width / 2 - r));
        return (x, s.Top + r + Math.Sqrt(Math.Max(0, r * r - past * past)) - 1.5);
    }

    private void ClearIce() { Icicles.Clear(); Drops.Clear(); Shards.Clear(); }

    private void EnsureIcicles()
    {
        if (Icicles.Count > 0) return;
        for (int k = -IcicleSlots / 2; k <= IcicleSlots / 2; k++)
        {
            if (_rng.NextDouble() < .22) continue;
            double max = 4.5 + 13 * Math.Pow(_rng.NextDouble(), 1.7);
            Icicles.Add(new Icicle { Dx = k * 12 + Rnd(-5, 5), Max = max, W = 2.2 + max * .17, Threshold = Rnd(0, .6), Drip = Rnd(5, 16) });
        }
    }

    // Every icicle comes off and falls.
    public void SnapIcicles()
    {
        for (int i = 0; i < Icicles.Count; i++) Snap(i);
    }

    private void Snap(int i)
    {
        var ice = Icicles[i];
        if (ice.Len <= 0) return;
        if (ice.Len > 2 && Shards.Count < MaxShards)
        {
            var (x, y) = IcicleRoot(ice);
            Shards.Add(new Shard { X = x, Y = y, Len = ice.Len, W = ice.W, Spin = Rnd(-.22, .22), Delay = Rnd(0, .18) });
        }
        ice.Len = 0;
        ice.Drip = Rnd(5, 16);
        Icicles[i] = ice;
    }

    private void StepIce(double dt, SnowSurface? surface, double amount, double rate)
    {
        // Snapped before the surface is replaced, so they fall from where they hung.
        if (surface is SnowSurface s && s.Width > 2)
        {
            for (int i = 0; i < Icicles.Count; i++)
                if (Icicles[i].Len > 0 && Math.Abs(Icicles[i].Dx) > s.Width / 2 - IceInset + 4) Snap(i);
            _iceSurface = s;
            if (amount > 0) EnsureIcicles();
            GrowIcicles(dt, s, Math.Clamp(amount, 0, 1), rate);
        }
        else SnapIcicles();
        StepDrops(dt);
        StepShards(dt);
    }

    private void GrowIcicles(double dt, SnowSurface s, double amount, double rate)
    {
        for (int i = 0; i < Icicles.Count; i++)
        {
            var ice = Icicles[i];
            bool fits = Math.Abs(ice.Dx) <= s.Width / 2 - IceInset;
            double target = fits ? ice.Max * Math.Clamp((amount - ice.Threshold) / (1 - ice.Threshold), 0, 1) : 0;
            bool thawing = target < ice.Len - .05;
            if (target > ice.Len) ice.Len = Math.Min(target, ice.Len + rate * dt);
            else ice.Len = Math.Max(target, ice.Len - .5 * dt);
            if (ice.Len > DripMinLength)
            {
                ice.Drip -= dt * (thawing ? 4 : 1);
                if (ice.Drip <= 0)
                {
                    var (x, y) = IcicleRoot(ice);
                    Drops.Add(new Drop { X = x, Y = y + ice.Len + 1, Size = 2.2, Life = double.PositiveInfinity });
                    ice.Drip = Rnd(5, 16);
                }
            }
            Icicles[i] = ice;
        }
    }

    private void StepDrops(double dt)
    {
        int k = 0, n = Drops.Count;
        for (int i = 0; i < n; i++)
        {
            var d = Drops[i];
            d.Vy = Math.Min(650, d.Vy + Gravity * dt);
            d.X += d.Vx * dt; d.Y += d.Vy * dt; d.Life -= dt;
            if (d.Life <= 0) continue;
            if (d.Y >= Height - GroundAt(d.X))
            {
                if (!double.IsPositiveInfinity(d.Life)) continue;
                Dent(d.X, 1.1);
                for (int q = 0; q < 3; q++)
                    Drops.Add(new Drop { X = d.X, Y = Height - GroundAt(d.X) - 1.5, Vx = Rnd(-38, 38), Vy = -Rnd(50, 95), Size = 1.1, Life = .3 });
                continue;
            }
            Drops[k++] = d;
        }
        // Splashes were added past n; keep them.
        Drops.RemoveRange(k, n - k);
    }

    // Pushes snow aside rather than removing it, so steady drips don't clear the taskbar under the pod.
    private void Dent(double x, double v)
    {
        int c = (int)Math.Floor(x / GroundCell);
        if (c < 2 || c >= Ground.Length - 2) return;
        float moved = 0;
        for (int i = c - 1; i <= c + 1; i++)
        {
            float m = (float)Math.Min(Ground[i], i == c ? v : v / 2);
            Ground[i] -= m; moved += m;
        }
        Ground[c - 2] += moved / 2; Ground[c + 2] += moved / 2;
    }

    private void StepShards(double dt)
    {
        int k = 0;
        for (int i = 0; i < Shards.Count; i++)
        {
            var s = Shards[i];
            if (s.Stuck) { Shards[k++] = s; continue; }
            if (s.Delay > 0) { s.Delay -= dt; Shards[k++] = s; continue; }
            s.Vy = Math.Min(950, s.Vy + Gravity * dt);
            s.Y += s.Vy * dt;
            s.Angle += s.Spin * dt;
            double ground = GroundAt(s.X);
            if (s.Y + s.Len >= Height - ground)
            {
                // Deep enough snow holds it upright; otherwise it shatters.
                if (ground < StandDepth)
                {
                    int bits = 3 + (int)(s.Len / 3);
                    for (int q = 0; q < bits; q++)
                        AddGrain(s.X + Rnd(-2, 2), Height - ground - 1, Rnd(-70, 70), -Rnd(40, 130), 0, Gravity, 400, 0, 0);
                    continue;
                }
                double embed = Math.Min(ground, s.Len * .4);
                s.Tip = ground - embed;
                s.Y = Height - s.Tip - s.Len;
                s.Stuck = true;
            }
            Shards[k++] = s;
        }
        Shards.RemoveRange(k, Shards.Count - k);
        MeltShards(dt);
    }

    // Icicles standing in the drift sink as it melts, and go quickly once there's no snow to hold them.
    private void MeltShards(double dt)
    {
        int k = 0;
        for (int i = 0; i < Shards.Count; i++)
        {
            var s = Shards[i];
            if (s.Stuck)
            {
                double ground = GroundAt(s.X);
                s.Tip = Math.Min(s.Tip, Math.Max(0, ground - .5));
                s.Len -= dt * (ground < 1 ? .6 : .07);
                s.Y = Height - s.Tip - s.Len;
                if (s.Len <= .5) continue;
            }
            Shards[k++] = s;
        }
        Shards.RemoveRange(k, Shards.Count - k);
    }
}
