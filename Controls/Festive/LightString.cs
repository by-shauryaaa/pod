using System;
using System.Collections.Generic;

namespace AgyPet.Controls.Festive;

// A string of Christmas lights along the top of the screen, with no WPF (docs/ultra-festive-plan.md). The wire sags
// between hooks; bulbs hang from it, swing when the pointer brushes them, and one is always a bit dodgy.
public sealed class LightString
{
    public struct Bulb
    {
        public double X, Y, Angle, Velocity, Bright, Dim, Flash;
        public int Colour;
        // When it goes out in the New Year countdown: 0 goes last.
        public double Rank;
    }

    public const double StripHeight = 66, Spacing = 32, BulbLength = 18;
    public const int Colours = 5;
    private const double HookSpacing = 150, ModeSeconds = 24, NudgeRadius = 15;

    private readonly Random _rng;
    private readonly List<double> _hooks = new(), _sags = new();
    private double _time, _mode, _reveal, _dodgyFlip, _dodgyIn, _brownIn = 30, _brown;
    private bool _dodgyLit = true;

    public Bulb[] Bulbs = Array.Empty<Bulb>();
    public int Width { get; private set; }
    public IReadOnlyList<double> Hooks => _hooks;
    // 0 off-screen, 1 hung.
    public double Hang { get; private set; }
    // The bulb with the loose connection, or -1 just after one was fixed.
    public int Dodgy { get; private set; } = -1;
    public bool IsGone => Hang <= 0;
    // Going up, coming down or swinging: worth drawing smoothly. Patterns and flicker look fine at a slower rate.
    public bool IsMoving { get; private set; }

    public LightString(int? seed = null) { _rng = seed is int s ? new Random(s) : new Random(); }

    private double Rnd(double a, double b) => a + _rng.NextDouble() * (b - a);

    public void Resize(int width)
    {
        if (width == Width || width < 100) return;
        Width = width;
        _hooks.Clear(); _sags.Clear();
        int spans = Math.Max(1, (int)Math.Round(width / HookSpacing));
        for (int i = 0; i <= spans; i++)
        {
            _hooks.Add(width * i / (double)spans + (i == 0 || i == spans ? 0 : Rnd(-14, 14)));
            _sags.Add(Rnd(11, 17));
        }
        int n = (int)(width / Spacing);
        Bulbs = new Bulb[n];
        var order = new int[n];
        for (int i = 0; i < n; i++) order[i] = i;
        for (int i = n - 1; i > 0; i--) { int j = _rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
        for (int i = 0; i < n; i++)
        {
            double x = (i + .5) * width / n;
            Bulbs[i] = new Bulb { X = x, Y = WireY(x), Dim = 1, Colour = i % Colours, Rank = order[i] / (double)n };
        }
        PickDodgy();
    }

    public double WireY(double x)
    {
        for (int k = 0; k < _hooks.Count - 1; k++)
            if (x <= _hooks[k + 1] || k == _hooks.Count - 2)
            {
                double t = Math.Clamp((x - _hooks[k]) / (_hooks[k + 1] - _hooks[k]), 0, 1);
                return 1.5 + 4 * _sags[k] * t * (1 - t);
            }
        return 1.5;
    }

    // Away from the middle, where the pod usually hides a bulb or two.
    private void PickDodgy()
    {
        if (Bulbs.Length < 4) return;
        int third = Math.Max(1, Bulbs.Length / 3);
        Dodgy = _rng.Next(2) == 0 ? _rng.Next(third) : Bulbs.Length - 1 - _rng.Next(third);
    }

    // pointer: in strip DIPs, with its horizontal speed. alight: the share of bulbs allowed on (the countdown).
    // calm: no patterns or flicker. Returns whether anything looks different.
    public bool Step(double dt, bool on, (double X, double Y, double Vx)? pointer, double alight = 1, bool calm = false)
    {
        if (Bulbs.Length == 0 || dt <= 0) return false;
        dt = Math.Min(dt, .12);
        _time += dt; _mode += dt;
        bool changed = false;

        double hang = Math.Clamp(Hang + (on ? dt / .7 : _reveal <= 0 ? -dt / .5 : 0), 0, 1);
        if (hang != Hang) { Hang = hang; changed = true; }
        // The bulbs come on left to right, and go off the same way.
        double reveal = Math.Clamp(_reveal + (on ? Hang >= 1 ? dt / 1.6 : 0 : -dt / .8), 0, 1);
        if (reveal != _reveal) { _reveal = reveal; changed = true; }

        if (calm) _brown = 0;
        else if (_brown > 0) _brown = Math.Max(0, _brown - dt);
        else if ((_brownIn -= dt) <= 0) { _brown = 1.4; _brownIn = Rnd(25, 70); }
        // Two slow dips of the whole string; gentle enough not to strobe.
        double mains = _brown > 0 ? 1 - .5 * Math.Pow(Math.Sin(Math.PI * _brown / .7), 2) : 1;

        StepDodgy(dt, calm);
        IsMoving = changed;
        for (int i = 0; i < Bulbs.Length; i++)
        {
            var b = Bulbs[i];
            double target = i + .5 <= _reveal * Bulbs.Length && b.Rank < alight ? mains * (calm ? 1 : Pattern(i)) : 0;
            if (i == Dodgy && !_dodgyLit && !calm) target *= .12;
            if (b.Flash > 0) target = Math.Max(target, Math.Min(1.25, 1 + b.Flash * .25));

            double bright = i == Dodgy && b.Flash <= 0 ? target : b.Bright + (target - b.Bright) * Math.Min(1, dt * 9);
            if (Math.Abs(target - bright) < .004) bright = target;
            double dim = 1;
            if (pointer is (double px, double py, double vx))
            {
                double dx = Math.Abs(px - b.X);
                if (py < StripHeight + 6) dim = Math.Clamp(.15 + .85 * (dx - 70) / 90, .15, 1);
                double cy = b.Y + BulbLength * .6, dist = Math.Sqrt((px - b.X) * (px - b.X) + (py - cy) * (py - cy));
                if (dist < NudgeRadius && Hang >= 1)
                {
                    if (Math.Abs(vx) > 20) b.Velocity = Math.Clamp(vx * -.02, -9, 9);
                    if (i == Dodgy && b.Bright >= 0 && _reveal >= 1)
                    {
                        // A tap fixes it, until another one works loose.
                        Dodgy = -1; _dodgyIn = Rnd(180, 480); b.Flash = 1;
                        if (Math.Abs(b.Velocity) < 4) b.Velocity = 5;
                    }
                }
            }
            b.Flash = Math.Max(0, b.Flash - dt / 1.4);
            dim = Math.Max(dim, b.Flash);
            double nd = b.Dim + (dim - b.Dim) * Math.Min(1, dt * 10);
            if (Math.Abs(dim - nd) < .01) nd = dim;

            b.Velocity += (-70 * b.Angle - 2.6 * b.Velocity) * dt;
            double angle = b.Angle + b.Velocity * dt;
            if (Math.Abs(angle) < .004 && Math.Abs(b.Velocity) < .03) { angle = 0; b.Velocity = 0; }

            if (angle != 0 || b.Flash > 0 || nd != dim) IsMoving = true;
            if (Math.Abs(bright - b.Bright) > .0005 || nd != b.Dim || angle != b.Angle) changed = true;
            b.Bright = bright; b.Dim = nd; b.Angle = Math.Clamp(angle, -1.1, 1.1);
            Bulbs[i] = b;
        }
        return changed;
    }

    private void StepDodgy(double dt, bool calm)
    {
        if (Dodgy < 0) { if ((_dodgyIn -= dt) <= 0) PickDodgy(); return; }
        if (calm || (_dodgyFlip -= dt) > 0) return;
        _dodgyLit = !_dodgyLit;
        _dodgyFlip = _dodgyLit ? (_rng.NextDouble() < .3 ? Rnd(1, 4) : Rnd(.12, .5)) : Rnd(.06, .35);
    }

    // Three patterns in turn: steady with the odd twinkle, alternating, and a slow wave.
    private double Pattern(int i) => ((int)(_mode / ModeSeconds) % 3) switch
    {
        0 => Math.Pow(Math.Sin(_time * .5 + i * 2.4), 24) > .5 ? .55 : 1,
        1 => .62 + .38 * Math.Clamp(Math.Sin(_time * 2.2 + (i % 2) * Math.PI) * 3, -1, 1),
        _ => .65 + .35 * Math.Sin(_time * 2.6 - i * .55)
    };
}
