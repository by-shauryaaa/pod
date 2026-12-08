using System;
using System.Collections.Generic;

namespace AgyPet.Controls.Festive;

public enum SnowmanPhase { Away, Waiting, Rolling, Hopping, Dressing, Standing, Fallen, Melting }

public enum SnowmanGear { Face, Carrot, Arms, Hat, Scarf, Fence, HardHat, Sign }

// The snowman on the taskbar, with no WPF (docs/ultra-festive-plan.md). x runs along the taskbar and h up from it, in
// DIPs. Three balls roll in, gathering the drift; then he dresses. He leans away from the pointer, and falls over when
// it hits him. Each time he's rebuilt a little more prepared.
public sealed class SnowmanModel
{
    public enum PieceKind { Grain, Ball, Head, Hat, HardHat, Carrot, Stick, Scarf, Plank, Sign }
    public struct Piece { public PieceKind Kind; public double X, H, Vx, Vh, R, Angle, Spin, Life; }

    public static readonly double[] Radii = { 12.5, 9.0, 6.6 };
    public static readonly double[] Centres = { 11.5, 28.5, 41.0 };
    public const double StripHeight = 150;
    public const int MaxWorry = 4;
    private const double Gravity = 700, NoticeDistance = 100, RollSpeed = 48, GearSeconds = .5;

    private readonly Random _rng;
    private double _wait, _touch, _grace, _blinkIn = 4, _melt, _startX, _time;
    private int _direction = 1;

    public SnowmanPhase Phase { get; private set; } = SnowmanPhase.Away;
    public int Width { get; private set; }
    public double Site { get; private set; }
    public double GroundHeight { get; private set; }
    // How many balls are in place, and the one on its way.
    public int Built { get; private set; }
    public double BallX { get; private set; }
    public double BallH { get; private set; }
    public double BallR { get; private set; }
    public double BallAngle { get; private set; }
    // How many times he's been knocked over, up to MaxWorry.
    public int Knocks { get; private set; }
    public readonly List<SnowmanGear> Gear = new();
    // Counts up through Gear as he dresses; the fraction is how far the latest piece has popped on.
    public double Dressed { get; private set; }
    public double Lean { get; private set; }
    public double Worry { get; private set; }
    public double LookX { get; private set; }
    public double LookH { get; private set; }
    public bool Blinking { get; private set; }
    public double Melted => _melt;
    public bool LostHardHat { get; private set; }
    public readonly List<Piece> Pieces = new();

    // Set by the host: the drift's height at x, scooping it up, and putting snow back.
    public Func<double, double> GroundAt { get; set; } = _ => 0;
    public Action<double, double> Scoop { get; set; } = (_, _) => { };
    public Action<double, double> Drop { get; set; } = (_, _) => { };

    public SnowmanModel(int? seed = null) { _rng = seed is int s ? new Random(s) : new Random(); }

    private double Rnd(double a, double b) => a + _rng.NextDouble() * (b - a);

    public bool IsAway => Phase == SnowmanPhase.Away && Pieces.Count == 0;
    // Something to draw smoothly; a standing snowman only blinks.
    public bool IsMoving => Pieces.Count > 0 || Worry > .02 || Phase is SnowmanPhase.Rolling or SnowmanPhase.Hopping or SnowmanPhase.Dressing or SnowmanPhase.Melting;
    public bool HasBody => Built > 0 || Phase is SnowmanPhase.Rolling or SnowmanPhase.Hopping;

    public bool Has(SnowmanGear g) => Gear.IndexOf(g) is var i && i >= 0 && Dressed > i;
    // 0 to 1, overshooting a little, as a piece pops on.
    public double Pop(SnowmanGear g)
    {
        int i = Gear.IndexOf(g);
        if (i < 0) return 0;
        double t = Math.Clamp(Dressed - i, 0, 1);
        return t >= 1 ? 1 : t * t * (2.70158 * t - 1.70158) + t * (1 - t) * 1.9;
    }

    public void Resize(int width)
    {
        if (width == Width) return;
        Width = width;
        Reset();
    }

    private void Reset()
    {
        Phase = SnowmanPhase.Away;
        Built = 0; Dressed = 0; Lean = 0; Worry = 0; _melt = 0; _touch = 0; _grace = 0;
        LostHardHat = false;
        Pieces.Clear(); Gear.Clear();
    }

    // wanted: whether there should be a snowman. pointer: where it is, with its velocity. hurry: for the preview.
    // Returns whether anything looks different.
    public bool Step(double dt, bool wanted, (double X, double H, double Vx, double Vh)? pointer, bool hurry = false)
    {
        if (Width < 300 || dt <= 0) return false;
        dt = Math.Min(dt, .12);
        _time += dt;
        bool changed = Pieces.Count > 0;
        StepPieces(dt);

        if (!wanted && Phase is not (SnowmanPhase.Away or SnowmanPhase.Melting))
        {
            if (HasBody) { Phase = SnowmanPhase.Melting; _melt = 0; }
            else Reset();
        }
        switch (Phase)
        {
            case SnowmanPhase.Away:
                if (!wanted) return changed;
                Phase = SnowmanPhase.Waiting;
                _wait = hurry ? .3 : Rnd(18, 42);
                return changed;

            case SnowmanPhase.Waiting:
            case SnowmanPhase.Fallen:
                if (hurry) _wait = Math.Min(_wait, 2.5);
                if ((_wait -= dt) > 0) break;
                if (Built == 0) PickSite();
                StartBall();
                changed = true;
                break;

            case SnowmanPhase.Rolling:
                StepRolling(dt, hurry);
                changed = true;
                break;

            case SnowmanPhase.Hopping:
                StepHop(dt);
                changed = true;
                break;

            case SnowmanPhase.Dressing:
                Dressed = Math.Min(Gear.Count, Dressed + dt / (hurry ? GearSeconds * .6 : GearSeconds));
                if (Dressed >= Gear.Count) Phase = SnowmanPhase.Standing;
                changed = true;
                break;

            case SnowmanPhase.Melting:
                _melt += dt / 2.5;
                if (_melt >= 1) Reset();
                return true;
        }
        double ground = GroundAt(Site) * .7;
        if (Math.Abs(ground - GroundHeight) > .2) { GroundHeight = ground; changed = true; }
        return React(dt, pointer) || changed;
    }

    // Somewhere the taskbar's icons usually aren't.
    private void PickSite()
    {
        Site = Width * (_rng.Next(2) == 0 ? Rnd(.14, .24) : Rnd(.72, .82));
        _direction = Site < Width / 2.0 ? -1 : 1;
        Dressed = 0; Lean = 0; Worry = 0; LostHardHat = false;
        GroundHeight = GroundAt(Site) * .7;
        Gear.Clear();
        Gear.AddRange(new[] { SnowmanGear.Face, SnowmanGear.Carrot, SnowmanGear.Arms });
        Gear.Add(Knocks >= 3 ? SnowmanGear.HardHat : SnowmanGear.Hat);
        if (Knocks >= 1) Gear.Add(SnowmanGear.Scarf);
        if (Knocks >= 2) Gear.Add(SnowmanGear.Fence);
        if (Knocks >= 4) Gear.Add(SnowmanGear.Sign);
    }

    // From towards the middle of the screen, so there's a long trail.
    private void StartBall()
    {
        Phase = SnowmanPhase.Rolling;
        _startX = Math.Clamp(Site - _direction * Rnd(240, 380), 20, Width - 20);
        BallX = _startX; BallR = 3; BallAngle = 0; BallH = 3;
    }

    private void StepRolling(double dt, bool hurry)
    {
        double stop = Built == 0 ? Site : Site - _direction * (Radii[0] + Radii[Built] + 1);
        double step = RollSpeed * (hurry ? 4 : 1) * dt * _direction;
        BallX = _direction > 0 ? Math.Min(stop, BallX + step) : Math.Max(stop, BallX + step);
        double t = Math.Clamp((BallX - _startX) / (stop - _startX), 0, 1);
        BallR = 3 + (Radii[Built] - 3) * Math.Sqrt(t);
        BallAngle += step / BallR;
        Scoop(BallX, BallR * .55);
        BallH = BallR + GroundAt(BallX) * .3;
        if (BallX != stop) return;
        if (Built == 0) { Built = 1; NextBall(hurry); }
        else { Phase = SnowmanPhase.Hopping; _wait = 0; }
    }

    private void StepHop(double dt)
    {
        _wait += dt / .6;
        double t = Math.Min(1, _wait), from = Site - _direction * (Radii[0] + Radii[Built] + 1);
        BallX = from + (Site - from) * t;
        double top = GroundHeight + Centres[Built];
        BallH = Radii[Built] + (top - Radii[Built]) * t + 18 * 4 * t * (1 - t);
        BallAngle += _direction * dt * 3;
        if (t < 1) return;
        Built++;
        NextBall(false);
    }

    private void NextBall(bool hurry)
    {
        if (Built >= 3) { Phase = SnowmanPhase.Dressing; return; }
        Phase = SnowmanPhase.Waiting;
        _wait = hurry ? .3 : Rnd(3.0, 7.0);
    }

    private bool React(double dt, (double X, double H, double Vx, double Vh)? pointer)
    {
        double lean = 0, worry = 0, lookX = 0, lookH = 0;
        _grace = Math.Max(0, _grace - dt);
        if (pointer is var (x, h, vx, vh) && HasBody)
        {
            double dx = x - Site, dh = h - (GroundHeight + Centres[2]);
            double far = Math.Max(1, Math.Sqrt(dx * dx + dh * dh));
            lookX = dx / far; lookH = dh / far;
            double near = Math.Clamp(1 - far / NoticeDistance, 0, 1);
            if (Built == 3) { lean = -Math.Sign(dx) * .27 * near; worry = near; }

            if (Touches(x, h))
            {
                // Creeping up on him buys a moment; a swipe doesn't.
                _touch += dt;
                if (_grace <= 0 && (Math.Sqrt(vx * vx + vh * vh) > 150 || _touch > .45))
                {
                    KnockOver(vx);
                    return true;
                }
            }
            else _touch = 0;
        }
        bool changed = false;
        double l = Lean + (lean - Lean) * Math.Min(1, dt * 8), w = Worry + (worry - Worry) * Math.Min(1, dt * 8);
        if (Math.Abs(l) < .001 && lean == 0) l = 0;
        if (Math.Abs(w) < .005 && worry == 0) w = 0;
        if (Math.Abs(l - Lean) > .0005 || Math.Abs(w - Worry) > .002 || w > .25) changed = true;
        Lean = l; Worry = w;
        if (Math.Abs(lookX - LookX) > .08 || Math.Abs(lookH - LookH) > .08) { LookX = lookX; LookH = lookH; changed = true; }
        if ((_blinkIn -= dt) <= 0)
        {
            Blinking = !Blinking;
            _blinkIn = Blinking ? .14 : Rnd(2.5, 7);
            changed = true;
        }
        return changed && Built > 0;
    }

    // A worried snowman trembles.
    public double Tremble => Worry > .25 ? Math.Sin(_time * 46) * .7 * Worry : 0;

    public bool Touches(double x, double h)
    {
        for (int i = 0; i < Built; i++)
            if (Near(Site, GroundHeight + Centres[i], Radii[i] + 3)) return true;
        return Phase is SnowmanPhase.Rolling or SnowmanPhase.Hopping && Near(BallX, BallH, BallR + 3);
        bool Near(double cx, double ch, double r) => (x - cx) * (x - cx) + (h - ch) * (h - ch) < r * r;
    }

    private void KnockOver(double vx)
    {
        double push = Math.Clamp(vx * .25, -240, 240);
        if (Math.Abs(push) < 40) push = (Lean >= 0 ? 1 : -1) * 60;
        _touch = 0;

        // The hard hat takes the first hit.
        if (Has(SnowmanGear.HardHat) && !LostHardHat)
        {
            LostHardHat = true; _grace = .9;
            Add(PieceKind.HardHat, Site, GroundHeight + Centres[2] + 8, push * .8, Rnd(230, 290), 9, 4.5);
            return;
        }

        for (int i = 0; i < Built; i++)
        {
            double c = GroundHeight + Centres[i];
            if (i == 2) { Add(PieceKind.Head, Site, c, push * 1.1, Rnd(120, 170), Radii[2], 4.2); continue; }
            Burst(Site, c, Radii[i], push * (.35 + .35 * i), i == 0 ? 45 : 35);
        }
        if (Phase is SnowmanPhase.Rolling or SnowmanPhase.Hopping) Burst(BallX, BallH, BallR, push * .5, (int)(BallR * 3));
        if (Has(SnowmanGear.Hat)) Add(PieceKind.Hat, Site, GroundHeight + 50, push * .7, Rnd(190, 250), 6, 4.5);
        if (Has(SnowmanGear.Carrot)) Add(PieceKind.Carrot, Site, GroundHeight + 42, push * 1.3, Rnd(140, 200), 2.5, 4.5);
        if (Has(SnowmanGear.Scarf)) Add(PieceKind.Scarf, Site, GroundHeight + 35, push * .5, Rnd(80, 130), 4, 4);
        if (Has(SnowmanGear.Arms))
            foreach (int side in new[] { -1, 1 }) Add(PieceKind.Stick, Site + side * 13, GroundHeight + 30, push * .6 + side * 50, Rnd(90, 160), 1.6, 4);
        if (Has(SnowmanGear.Fence))
            for (int k = -2; k <= 2; k++) Add(PieceKind.Plank, Site + k * 9.5, GroundHeight + 6, push * .5 + k * 22, Rnd(60, 130), 2.5, 3.5);
        if (Has(SnowmanGear.Sign)) Add(PieceKind.Sign, Site + 34, GroundHeight + 17, push * .5, Rnd(100, 150), 3, 4.5);

        for (int k = -3; k <= 3; k++) Drop(Site + k * 10, Built * 40);
        Knocks = Math.Min(MaxWorry, Knocks + 1);
        Built = 0; Dressed = 0; Lean = 0; Worry = 0;
        Phase = SnowmanPhase.Fallen;
        _wait = Rnd(60, 100);
    }

    private void Add(PieceKind kind, double x, double h, double vx, double vh, double r, double life) =>
        Pieces.Add(new Piece { Kind = kind, X = x, H = h, Vx = vx, Vh = vh, R = r, Spin = vx / Math.Max(4, r) * .5 + Rnd(-2, 2), Life = life });

    private void Burst(double x, double h, double r, double vx, int n)
    {
        for (int k = 0; k < n; k++)
        {
            double a = Rnd(0, 2 * Math.PI), d = r * Math.Sqrt(_rng.NextDouble());
            Add(PieceKind.Grain, x + Math.Cos(a) * d, Math.Max(1, h + Math.Sin(a) * d), vx + Math.Cos(a) * Rnd(5, 70), Rnd(-20, 120) + Math.Sin(a) * 40, Rnd(.9, 2.8), Rnd(1.2, 2.6));
        }
    }

    private void StepPieces(double dt)
    {
        int k = 0;
        for (int i = 0; i < Pieces.Count; i++)
        {
            var p = Pieces[i];
            p.Life -= dt;
            if (p.Life <= 0)
            {
                if (p.Kind == PieceKind.Head) { Drop(p.X, 60); }
                continue;
            }
            p.Vh -= Gravity * dt;
            p.X += p.Vx * dt; p.H += p.Vh * dt; p.Angle += p.Spin * dt;
            double floor = p.Kind is PieceKind.Head or PieceKind.Ball ? p.R : Math.Min(p.R, 3);
            if (p.H < floor)
            {
                p.H = floor;
                p.Vh = p.Vh < -60 && p.Kind != PieceKind.Grain ? -p.Vh * .35 : 0;
                bool rolls = p.Kind is PieceKind.Head or PieceKind.Ball;
                p.Vx *= Math.Max(0, 1 - dt * (rolls ? .9 : 6));
                p.Spin = rolls ? p.Vx / p.R : p.Spin * Math.Max(0, 1 - dt * 8);
            }
            Pieces[k++] = p;
        }
        Pieces.RemoveRange(k, Pieces.Count - k);
    }

    // For stills and tests: built and dressed at once, as if knocked over `knocks` times.
    public void StandNow(int knocks, double site)
    {
        Reset();
        Knocks = Math.Clamp(knocks, 0, MaxWorry);
        PickSite();
        Site = site; Built = 3; Dressed = Gear.Count; Phase = SnowmanPhase.Standing;
    }
}
