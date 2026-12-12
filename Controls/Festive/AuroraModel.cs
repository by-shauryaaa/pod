using System;

namespace AgyPet.Controls.Festive;

// Smooth volumetric Latverian emerald & gold aurora along the top strip of the screen. Pure simulation with no WPF.
public sealed class AuroraModel
{
    public const double StripHeight = 132;

    public int Width { get; private set; }
    public double Time { get; private set; }
    public double Opacity { get; private set; }
    public double? PointerX { get; private set; }
    public double PointerY { get; private set; }
    public bool IsGone => Opacity <= 0.001;

    public void Resize(int width)
    {
        if (width >= 100) Width = width;
    }

    public void Clear()
    {
        Opacity = 0;
        PointerX = null;
    }

    public bool Step(double dt, bool wanted, (double X, double Y)? pointer, bool calm = false)
    {
        if (Width < 100 || dt <= 0) return false;
        dt = Math.Min(dt, 0.12);

        double nextOp = Math.Clamp(Opacity + (wanted ? dt / 1.1 : -dt / 0.7), 0, 1);
        bool changed = Math.Abs(nextOp - Opacity) > 0.0005;
        Opacity = nextOp;
        if (Opacity <= 0.001 && !wanted)
        {
            PointerX = null;
            return changed;
        }

        if (!calm)
        {
            Time += dt;
            changed = true;
        }

        double? px = pointer is (double x, double y) && y < StripHeight + 16 ? x : null;
        double py = pointer is (_, double y2) ? y2 : 999;
        if (px != PointerX || (px != null && Math.Abs(py - PointerY) > 1))
        {
            PointerX = px;
            PointerY = py;
            changed = true;
        }
        return changed;
    }
}
