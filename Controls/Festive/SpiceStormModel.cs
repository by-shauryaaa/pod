using System;

namespace AgyPet.Controls.Festive;

// Layered Arrakis spice desert storm (far & near wind-sheared dust streaks + backlit gold & sapphire spice motes).
// Pure simulation with no WPF.
public sealed class SpiceStormModel
{
    public struct Streak { public double X, Y, Len, Speed, Phase, Alpha; public bool Near; }
    public struct SpiceMote { public double X, Y, Speed, Phase, Size, Glint; public bool Sapphire; }

    private const int FarCount = 48, NearCount = 42, MoteCount = 58;
    private readonly Random _rng;
    private bool _seeded;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public double Time { get; private set; }
    public double Opacity { get; private set; }
    public bool IsGone => Opacity <= 0.001;

    public readonly Streak[] Streaks = new Streak[FarCount + NearCount];
    public readonly SpiceMote[] Motes = new SpiceMote[MoteCount];

    public SpiceStormModel(int? seed = null) { _rng = seed is int s ? new Random(s) : new Random(); }

    private double Rnd(double a, double b) => a + _rng.NextDouble() * (b - a);

    public void Resize(int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if (width == Width && height == Height && _seeded) return;
        Width = width;
        Height = height;
        SeedParticles();
    }

    public void Clear()
    {
        Opacity = 0;
        _seeded = false;
    }

    private void SeedParticles()
    {
        _seeded = true;
        for (int i = 0; i < FarCount; i++)
        {
            Streaks[i] = new Streak
            {
                X = Rnd(0, Width),
                Y = Rnd(0, Height),
                Len = Rnd(14, 38),
                Speed = Rnd(85, 165),
                Phase = Rnd(0, 6.28),
                Alpha = Rnd(0.06, 0.14),
                Near = false
            };
        }
        for (int i = 0; i < NearCount; i++)
        {
            Streaks[FarCount + i] = new Streak
            {
                X = Rnd(0, Width),
                Y = Rnd(0, Height),
                Len = Rnd(8, 22),
                Speed = Rnd(145, 245),
                Phase = Rnd(0, 6.28),
                Alpha = Rnd(0.11, 0.22),
                Near = true
            };
        }
        for (int i = 0; i < MoteCount; i++)
        {
            Motes[i] = new SpiceMote
            {
                X = Rnd(0, Width),
                Y = Rnd(0, Height),
                Speed = Rnd(42, 118),
                Phase = Rnd(0, 6.28),
                Size = Rnd(0.95, 2.0),
                Sapphire = i % 4 == 0
            };
        }
    }

    public bool Step(double dt, bool wanted)
    {
        if (Width <= 1 || Height <= 1 || dt <= 0) return false;
        dt = Math.Min(dt, 0.05);
        if (!_seeded) SeedParticles();

        Opacity = Math.Clamp(Opacity + (wanted ? dt / 1.1 : -dt / 0.8), 0, 1);
        if (Opacity <= 0.001 && !wanted) return false;

        Time += dt;
        double wrapW = Width + 48;
        for (int i = 0; i < Streaks.Length; i++)
        {
            var s = Streaks[i];
            double slope = s.Near ? 0.14 : 0.11;
            s.X = (s.X + s.Speed * dt) % wrapW;
            s.Y = (s.Y + s.Speed * slope * dt + Math.Sin(Time * (s.Near ? 2.4 : 1.5) + s.Phase) * (s.Near ? 7 : 4) * dt + Height) % Height;
            Streaks[i] = s;
        }
        for (int i = 0; i < Motes.Length; i++)
        {
            var m = Motes[i];
            m.X = (m.X + m.Speed * dt) % (Width + 24);
            m.Y = (m.Y + Math.Sin(Time * 1.9 + m.Phase) * 14 * dt + Height) % Height;
            double s = 0.5 + 0.5 * Math.Sin(Time * 4.4 + m.Phase);
            m.Glint = s * s;
            Motes[i] = m;
        }
        return true;
    }
}
