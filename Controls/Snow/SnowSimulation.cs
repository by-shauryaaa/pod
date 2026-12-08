using System;
using System.Collections.Generic;

namespace AgyPet.Controls.Snow;

// The pod's shell in overlay-local DIPs: the snow lands on its top edge.
public readonly record struct SnowSurface(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double CentreX => Left + Width / 2;
}

// Density: flakes per second per DIP of width. Falling: whether new flakes spawn this step. SettleGround: whether
// snow collects on the taskbar. Ice: how far icicles may grow under the pod, 0 to 1, at up to IceRate DIPs a second.
public readonly record struct SnowOptions(double Density, double SpeedFactor, bool WholeScreen, bool Settle, bool Falling,
    bool SettleGround = true, double Ice = 0, double IceRate = SnowSimulation.IcicleGrowth);

// Snow physics with no WPF (docs/snow-plan.md). The overlay is Width × Height DIPs; the bottom edge is the ground.
// The pile on the pod is a height field with one column per DIP, kept in overlay coordinates so a shell that
// grows or shrinks around its centre leaves the snow where it is; a shell that moves carries it along.
public sealed partial class SnowSimulation
{
    public struct Flake { public double X, BaseX, Y, Vy, Size, Phase, Amp, Freq, Drift; }
    public struct Grain { public double X, Y, Vx, Vy, Hang, G, Term, Size, Flutter, Phase, Freq, Off; public int Slide; }
    public struct Glint { public double X, Y, T, Life; }

    public const int MaxFlakes = 3000, MaxGrains = 6000, GroundCell = 4;
    public const double MaxPile = 12, GroundMax = 14;
    // How much snow one average flake adds to the pile (DIP² of height × width): more than it looks, so the pile builds in minutes.
    public const double FlakeVolume = 4.5;
    // The same for the taskbar drift, spread over GroundSpread cells each side. With the melt below, the drift settles
    // at about 4 DIPs in Flurries and 11 in a Blizzard, and is gone some 5 minutes after the last flake.
    public const double FlakeGroundVolume = 22;
    private const int GroundSpread = 4;
    private const double GroundMeltShare = .006, GroundMeltBase = .014;
    private const double Friction = .3, Gravity = 900;

    private readonly Random _rng;
    public int Width { get; private set; }
    public int Height { get; private set; }
    public readonly List<Flake> Flakes = new();
    public readonly List<Grain> Grains = new();
    public readonly List<Glint> Glints = new();
    public float[] Pile = Array.Empty<float>();
    public float[] Floor = Array.Empty<float>();
    private byte[] _steep = Array.Empty<byte>();
    public float[] Ground = Array.Empty<float>();
    // How fast each cell melts compared with the average, so the drift thins into patches.
    private float[] _groundMelt = Array.Empty<float>();
    private bool _settleGround = true;

    // The columns currently held up by the shell, [A, B); null when nothing holds snow.
    public (int A, int B)? Support { get; private set; }
    public double Cap { get; private set; }
    public double SurfaceTop { get; private set; }
    private int _lipL = -1, _lipR = -1;
    private readonly double[] _buf = new double[2];
    private readonly double[] _thr = { 6, 6 };
    private double _spawnAcc, _time, _slCool, _centreShift;
    private double? _lastCentre;
    private bool _hadSupport;

    public SnowSimulation(int? seed = null) { _rng = seed is int s ? new Random(s) : new Random(); }

    private double Rnd(double a, double b) => a + _rng.NextDouble() * (b - a);

    public void Resize(int width, int height)
    {
        width = Math.Max(1, width); height = Math.Max(1, height);
        if (width == Width && height == Height) return;
        Width = width; Height = height;
        Pile = new float[width]; Floor = new float[width]; _steep = new byte[width];
        Ground = new float[(width + GroundCell - 1) / GroundCell];
        _groundMelt = new float[Ground.Length];
        for (int i = 0; i < _groundMelt.Length; i++)
            _groundMelt[i] = (float)(1 + .2 * Math.Sin(i * .071 + 1.3) + .14 * Math.Sin(i * .183 + 4.1) + .07 * Math.Sin(i * .47));
        Flakes.Clear(); Grains.Clear(); Glints.Clear();
        ClearIce();
        Support = null; _lastCentre = null; _hadSupport = false;
    }

    public void Clear()
    {
        Array.Clear(Pile); Array.Clear(Ground);
        Flakes.Clear(); Grains.Clear(); Glints.Clear();
        ClearIce();
        _buf[0] = _buf[1] = 0; Support = null; _lastCentre = null; _hadSupport = false;
    }

    // Nothing left to draw or move: the overlay can stop rendering.
    public bool IsIdle
    {
        get
        {
            if (!IsStill || Shards.Count > 0) return false;
            foreach (float g in Ground) if (g > 0) return false;
            return true;
        }
    }

    // Nothing is moving: all that's left, if anything, is snow melting on the taskbar.
    public bool IsStill
    {
        get
        {
            if (Flakes.Count > 0 || Grains.Count > 0 || Drops.Count > 0) return false;
            foreach (var s in Shards) if (!s.Stuck) return false;
            foreach (var i in Icicles) if (i.Len > 0) return false;
            foreach (float h in Pile) if (h > 0) return false;
            return true;
        }
    }

    public double MaxGround { get { float m = 0; foreach (float g in Ground) m = Math.Max(m, g); return m; } }

    // Melts what's on the taskbar while nothing else moves, so the overlay needn't draw every frame.
    public void Melt(double seconds, bool settleGround)
    {
        SetSettleGround(settleGround);
        for (seconds = Math.Min(seconds, 900); seconds > 0; seconds -= .25)
        {
            StepGround(Math.Min(.25, seconds));
            MeltShards(Math.Min(.25, seconds));
        }
    }

    private void SetSettleGround(bool on)
    {
        if (!on && _settleGround) Array.Clear(Ground);
        _settleGround = on;
    }

    public double PileVolume { get { double s = 0; foreach (float h in Pile) s += h; return s; } }

    public double MaxPileHeight { get { float m = 0; foreach (float h in Pile) m = Math.Max(m, h); return m; } }

    public void Step(double dt, SnowSurface? surface, SnowOptions o)
    {
        if (Width <= 1 || dt <= 0) return;
        dt = Math.Min(dt, .05);
        _time += dt;

        SetSettleGround(o.SettleGround);
        ComputeSupport(surface, o.Settle);
        ReleaseUnsupported();

        if (o.Falling) Spawn(dt, surface, o);
        StepFlakes(dt);
        if (Support != null) { Relax(dt); Shed(dt); }
        StepGrains(dt);
        StepIce(dt, surface, o.Ice, o.IceRate);
        StepGround(dt);
        StepGlints(dt);
    }

    // ---- Surface ----
    private void ComputeSupport(SnowSurface? surface, bool settle)
    {
        bool had = Support != null;
        Support = null;
        if (surface is not SnowSurface s || s.Width < 2 || s.Height < 2)
        {
            _lastCentre = null;
            _hadSupport = had;
            return;
        }

        // A shell that moves (dragged, or anchored to a card) carries its snow.
        if (_lastCentre is double last && had)
        {
            _centreShift += s.CentreX - last;
            int shift = (int)Math.Truncate(_centreShift);
            if (shift != 0) { ShiftPile(shift); _centreShift -= shift; }
        }
        else _centreShift = 0;
        _lastCentre = s.CentreX;

        Cap = Math.Min(MaxPile, s.Top - 1);
        SurfaceTop = s.Top;
        if (!settle || Cap < 2) { _hadSupport = had; return; }

        double r = s.Height / 2, L = s.Left, R = s.Right, T = s.Top;
        int a = Math.Max(0, (int)Math.Ceiling(L)), b = Math.Min(Width, (int)Math.Floor(R));
        if (b - a < 2) { _hadSupport = had; return; }
        for (int x = a; x < b; x++)
        {
            double xc = x + .5, y = T;
            if (xc < L + r) { double dx = L + r - xc; y = T + r - Math.Sqrt(Math.Max(0, r * r - dx * dx)); }
            else if (xc > R - r) { double dx = xc - (R - r); y = T + r - Math.Sqrt(Math.Max(0, r * r - dx * dx)); }
            Floor[x] = (float)y;
        }
        _lipL = -1; _lipR = -1;
        for (int x = a; x < b; x++)
        {
            double slope = Math.Abs(Floor[Math.Min(x + 1, b - 1)] - Floor[Math.Max(x - 1, a)]) / 2;
            _steep[x] = slope > 1 ? (byte)1 : (byte)0;
            if (_steep[x] == 0) { if (_lipL < 0) _lipL = x; _lipR = x; }
        }
        Support = (a, b);
        _hadSupport = had;
    }

    private void ShiftPile(int shift)
    {
        var next = new float[Width];
        for (int x = 0; x < Width; x++)
        {
            int to = x + shift;
            if (to >= 0 && to < Width) next[to] = Pile[x];
        }
        Pile = next;
        var floor = new float[Width];
        for (int x = 0; x < Width; x++) { int to = x + shift; if (to >= 0 && to < Width) floor[to] = Floor[x]; }
        Floor = floor;
    }

    // Snow over columns the shell no longer covers comes loose where it is.
    private void ReleaseUnsupported()
    {
        // When the whole surface vanishes at once (the pod hides), the slab hangs for a beat first.
        double hang = Support == null && _hadSupport ? .1 : .05;
        for (int x = 0; x < Width; x++)
        {
            if (Pile[x] <= 0) continue;
            if (Support is (int a, int b) && x >= a && x < b) continue;
            if (Pile[x] > .01) ReleaseColumn(x, 1, hang + Rnd(0, .03), 0, 0, 0, 0, Gravity, null, null);
            Pile[x] = 0;
        }
        if (Support == null) _buf[0] = _buf[1] = 0;
    }

    // ---- Grains ----
    private void AddGrain(double x, double y, double vx, double vy, double hang, double g, double term, double flutter, int slide)
    {
        if (Grains.Count >= MaxGrains) return;
        int col = Math.Clamp((int)Math.Floor(x), 0, Width - 1);
        Grains.Add(new Grain
        {
            X = x, Y = y, Vx = vx, Vy = vy, Hang = hang, G = g, Term = term, Size = Rnd(1.3, 2.4),
            Flutter = flutter, Phase = Rnd(0, 6.28), Freq = Rnd(2, 5), Slide = slide,
            Off = slide != 0 ? Math.Max(0, Floor[col] - y) : 0
        });
    }

    // Takes the top `frac` of a column's snow off as grains, each starting where its snow was.
    private void ReleaseColumn(int x, double frac, double hang, double clumpVx, double clumpVy, double vxBias, int slide,
        double g, double? term, double? flutter)
    {
        double amount = Pile[x] * frac;
        if (amount <= .01) return;
        double top = Floor[x] - Pile[x];
        int n = (int)Math.Floor(amount + _rng.NextDouble());
        for (int k = 0; k < n; k++)
        {
            double y = top + (k + _rng.NextDouble()) * amount / Math.Max(1, n);
            AddGrain(x + _rng.NextDouble(), y, clumpVx + vxBias + Rnd(-6, 6), clumpVy + Rnd(0, 4), hang,
                g * Rnd(.82, 1.18), term ?? Rnd(300, 420), flutter ?? Rnd(0, 6), slide);
        }
        Pile[x] -= (float)amount;
        if (Pile[x] < 0) Pile[x] = 0;
    }

    private void Deposit(int c, double v)
    {
        if (Support is not (int a, int b)) return;
        int r = Math.Clamp((int)Math.Round(1 + v * 1.4), 1, 16);
        double tot = 0;
        for (int x = c - r; x <= c + r; x++) if (x >= a && x < b) tot += r + 1 - Math.Abs(x - c);
        if (tot <= 0) return;
        for (int x = c - r; x <= c + r; x++) if (x >= a && x < b) Pile[x] += (float)(v * (r + 1 - Math.Abs(x - c)) / tot);
    }

    // Adds `volume` (DIP² of height × width) to the drift, spread over `r` cells each side. Deep snow packs down.
    private void DepositGround(double x, double volume, int r)
    {
        if (!_settleGround) return;
        int c = Math.Clamp((int)Math.Floor(x / GroundCell), 0, Ground.Length - 1);
        double v = volume / GroundCell / ((r + 1) * (r + 1));
        for (int i = Math.Max(0, c - r); i <= Math.Min(Ground.Length - 1, c + r); i++)
            Ground[i] = (float)Math.Min(GroundMax, Ground[i] + v * (r + 1 - Math.Abs(i - c)) * (1 - Ground[i] / GroundMax));
    }

    // The drift's height at x; 0 before the overlay has a size.
    public double GroundHeight(double x) => Ground.Length == 0 ? 0 : GroundAt(x);

    // A rolling snowball takes the snow under it. Returns whether there was any.
    public bool ScoopGround(double x, double radius)
    {
        bool any = false;
        for (int i = Math.Max(0, (int)((x - radius) / GroundCell)); i <= Math.Min(Ground.Length - 1, (int)((x + radius) / GroundCell)); i++)
        {
            if (Ground[i] < .3) continue;
            Ground[i] *= .55f;
            any = true;
        }
        return any;
    }

    public void AddGround(double x, double volume) { if (Ground.Length > 0) DepositGround(x, volume, 2); }

    private double GroundAt(double x) => Ground[Math.Clamp((int)Math.Floor(x / GroundCell), 0, Ground.Length - 1)];

    // ---- Flakes ----
    private void Spawn(double dt, SnowSurface? surface, SnowOptions o)
    {
        double x0 = 0, x1 = Width;
        if (!o.WholeScreen)
        {
            if (surface is not SnowSurface s) return;
            x0 = Math.Max(0, s.Left - 50); x1 = Math.Min(Width, s.Right + 50);
        }
        if (x1 <= x0) return;
        // Scale spawn rate gently with speed so Floaty (0.45x) doesn't double on-screen flake count.
        double speedScale = Math.Sqrt(Math.Max(0.1, o.SpeedFactor));
        _spawnAcc += o.Density * speedScale * (x1 - x0) * dt;
        while (_spawnAcc >= 1)
        {
            _spawnAcc--;
            if (Flakes.Count >= MaxFlakes) { _spawnAcc = 0; break; }
            double x = Rnd(x0, x1);
            Flakes.Add(new Flake
            {
                X = x, BaseX = x, Y = -4, Vy = Rnd(18, 34) * o.SpeedFactor, Size = Rnd(1.6, 3.4),
                Phase = Rnd(0, 6.28), Amp = Rnd(5, 14), Freq = Rnd(.6, 1.4), Drift = Rnd(-4, 4)
            });
        }
    }

    private void StepFlakes(double dt)
    {
        int k = 0;
        for (int i = 0; i < Flakes.Count; i++)
        {
            var f = Flakes[i];
            f.Y += f.Vy * dt; f.BaseX += f.Drift * dt;
            f.X = f.BaseX + f.Amp * Math.Sin(f.Phase + f.Freq * _time);
            int c = (int)Math.Floor(f.X);
            if (Support is (int a, int b) && c >= a && c < b)
            {
                double surf = Floor[c] - Pile[c];
                // Only flakes coming from above land; ones that drift in lower pass behind the pod.
                if (f.Y < Floor[c] + 3 && f.Y + f.Size * .4 >= surf) 
                {
                    Deposit(c, FlakeVolume * f.Size / 2.5);
                    // The drift gets its share too, or the pod would shelter a bare patch for its icicles to land on.
                    DepositGround(f.X, FlakeGroundVolume * f.Size / 2.5, GroundSpread);
                    continue;
                }
            }
            if (f.Y >= Height - GroundAt(f.X)) { DepositGround(f.X, FlakeGroundVolume * f.Size / 2.5, GroundSpread); continue; }
            if (f.X < -20 || f.X > Width + 20) continue;
            Flakes[k++] = f;
        }
        Flakes.RemoveRange(k, Flakes.Count - k);
    }

    // ---- Pile ----
    private void Relax(double dt)
    {
        if (Support is not (int a, int b)) return;
        double K = Math.Min(.25, 15 * dt);
        for (int it = 0; it < 4; it++)
        {
            bool fwd = it % 2 == 0;
            for (int j = 0; j < b - a - 1; j++)
            {
                int x = fwd ? a + j : b - 2 - j;
                double d = (Floor[x + 1] - Pile[x + 1]) - (Floor[x] - Pile[x]); // > 0: x is higher than x + 1.
                double ad = Math.Abs(d);
                if (ad <= Friction) continue;
                int src = d > 0 ? x : x + 1, dst = d > 0 ? x + 1 : x;
                float m = (float)Math.Min((ad - Friction) * K, Pile[src]);
                Pile[src] -= m; Pile[dst] += m;
            }
        }
    }

    public double Fullness
    {
        get
        {
            if (Support == null || _lipL < 0 || _lipR < _lipL || Cap <= 0) return 0;
            double s = 0;
            for (int x = _lipL; x <= _lipR; x++) s += Pile[x];
            return Math.Clamp(s / ((_lipR - _lipL + 1) * Cap * .8), 0, 1);
        }
    }

    private void Shed(double dt)
    {
        if (Support is not (int a, int b) || _lipL < 0) return;
        int cx = (a + b) / 2;

        // Snow on the steep part of the rounded caps can't hold: it collects and slides off in small bursts.
        for (int x = a; x < b; x++)
            if (_steep[x] != 0 && Pile[x] > 0) { _buf[x < cx ? 0 : 1] += Pile[x]; Pile[x] = 0; }
        for (int side = 0; side < 2; side++)
        {
            if (_buf[side] < _thr[side]) continue;
            int dir = side == 1 ? 1 : -1, lx = side == 1 ? _lipR : _lipL;
            int n = (int)Math.Round(_buf[side]);
            for (int k = 0; k < n; k++)
            {
                double x = Math.Clamp(lx - dir * Rnd(0, 3), a, b - 1);
                AddGrain(x, Floor[(int)x] - Rnd(.3, 2.5), dir * Rnd(10, 30), Rnd(0, 10), 0, 520, Rnd(150, 220), Rnd(6, 14), dir);
            }
            _buf[side] = 0; _thr[side] = Rnd(4, 14);
        }

        // Too much: a clump slides off one end.
        _slCool -= dt;
        double mx = 0;
        for (int x = _lipL; x <= _lipR; x++) mx = Math.Max(mx, Pile[x]);
        if (mx > Cap && _slCool <= 0)
        {
            int side = _rng.NextDouble() < .5 ? 0 : 1, dir = side == 1 ? 1 : -1, k = (int)Math.Round(Rnd(16, 36));
            double cvx = dir * Rnd(20, 40);
            for (int j = 0; j < k; j++)
            {
                int x = side == 1 ? _lipR - j : _lipL + j;
                if (x < _lipL || x > _lipR) break;
                ReleaseColumn(x, Rnd(.45, .65) * (1 - j / (k * 1.6)), 0, cvx, 0, 0, dir, Gravity, null, null);
            }
            _slCool = Rnd(1, 2.2);
        }
        // Hard limit: anything taller avalanches off toward the nearer end.
        for (int x = _lipL; x <= _lipR; x++)
        {
            if (Pile[x] > Cap + 1.5)
            {
                int dir = x < cx ? -1 : 1;
                ReleaseColumn(x, (Pile[x] - Cap) / Pile[x], 0, 0, 0, dir * 25, dir, Gravity, null, null);
            }
        }

        // Puffs: a gust lifts a little powder off the top.
        double full = Fullness;
        if (full > .3 && _rng.NextDouble() < .14 * dt * (1 + full) * ((b - a) / 206.0))
        {
            int dir = _rng.NextDouble() < .5 ? -1 : 1, w = (int)Math.Round(Rnd(18, 40));
            int start = (int)Math.Round(Rnd(_lipL, Math.Max(_lipL, _lipR - w)));
            for (int x = start; x < start + w && x <= _lipR; x++)
            {
                double amt = Math.Min(Pile[x], Rnd(.15, .35));
                if (amt <= 0) continue;
                double top = Floor[x] - Pile[x];
                int n = (int)Math.Floor(amt * 1.6 + _rng.NextDouble());
                for (int q = 0; q < n; q++) AddGrain(x + _rng.NextDouble(), top - Rnd(0, 1), dir * Rnd(28, 70), -Rnd(4, 18), 0, 150, Rnd(55, 85), Rnd(8, 16), 0);
                Pile[x] -= (float)amt;
            }
        }
    }

    private void StepGrains(double dt)
    {
        int k = 0;
        for (int i = 0; i < Grains.Count; i++)
        {
            var p = Grains[i];
            if (p.Hang > 0) { p.Hang -= dt; Grains[k++] = p; continue; }
            if (p.Slide != 0)
            {
                int c = (int)Math.Floor(p.X);
                if (Support is (int a, int b) && c >= a && c < b)
                {
                    // Ride the surface outward, faster as the shoulder steepens, then drop off the end.
                    double slope = Math.Abs(Floor[Math.Min(c + 1, b - 1)] - Floor[Math.Max(c - 1, a)]);
                    p.Vx += p.Slide * (160 + 30 * slope) * dt;
                    p.X += p.Vx * dt;
                    double ny = Floor[Math.Clamp((int)Math.Floor(p.X), a, b - 1)] - p.Off;
                    p.Vy = Math.Max(0, (ny - p.Y) / dt) * .6; p.Y = ny;
                    Grains[k++] = p; continue;
                }
                p.Slide = 0;
            }
            p.Vy = Math.Min(p.Term, p.Vy + p.G * dt);
            p.Vx *= Math.Max(0, 1 - 1.4 * dt);
            p.X += p.Vx * dt + Math.Cos(p.Phase + _time * p.Freq) * p.Flutter * dt * (p.Vy / p.Term);
            p.Y += p.Vy * dt;
            if (p.Y >= Height - GroundAt(p.X)) { DepositGround(p.X, .5 * p.Size, 1); continue; }
            if (p.X < -20 || p.X > Width + 20) continue;
            Grains[k++] = p;
        }
        Grains.RemoveRange(k, Grains.Count - k);
    }

    // The drift on the taskbar settles and slowly melts.
    private void StepGround(double dt)
    {
        var g = Ground;
        for (int it = 0; it < 2; it++)
            for (int i = 0; i < g.Length - 1; i++)
            {
                double d = g[i] - g[i + 1], ad = Math.Abs(d);
                if (ad <= .9) continue;
                float m = (float)((ad - .9) * .3);
                if (d > 0) { g[i] -= m; g[i + 1] += m; } else { g[i + 1] -= m; g[i] += m; }
            }
        for (int i = 0; i < g.Length; i++)
            if (g[i] > 0) g[i] = (float)Math.Max(0, g[i] - (GroundMeltShare * g[i] + GroundMeltBase) * _groundMelt[i] * dt);
    }

    private void StepGlints(double dt)
    {
        if (Support is (int a, int b) && _rng.NextDouble() < 4 * dt * ((b - a) / 206.0))
        {
            int x = _rng.Next(a, b);
            if (Pile[x] > 1.5) Glints.Add(new Glint { X = x + .5, Y = Floor[x] - Pile[x] + .6, Life = Rnd(.5, .9) });
        }
        for (int i = Glints.Count - 1; i >= 0; i--)
        {
            var gl = Glints[i];
            gl.T += dt;
            if (gl.T > gl.Life || Support == null) Glints.RemoveAt(i); else Glints[i] = gl;
        }
    }
}
