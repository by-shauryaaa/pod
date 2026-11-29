using System;
using System.Windows;
using AgyPet.Config;

namespace AgyPet.Controls.EdgeLight;

// When the edge light shows, and when it steps aside for the pointer (docs/edge-light-plan.md).
public static class EdgeLightRules
{
    // How far inside the band the pointer still makes it fade, in DIPs.
    public const double DodgeReach = 60;

    // What the settings and the camera ask for.
    public static bool Triggered(EdgeLightMode mode, bool cameraOn) =>
        mode == EdgeLightMode.Always || (mode == EdgeLightMode.WithCamera && cameraOn);

    // A tray-menu toggle (manual) wins over the trigger until the trigger changes; a preview wins over both.
    // Never on the lock screen.
    public static bool ShouldShow(bool triggered, bool? manual, bool previewing, bool locked) =>
        !locked && (previewing || (manual ?? triggered));

    // The pointer is on the light or close enough inside it that it should fade out of the way.
    public static bool PointerNear(Point p, double width, double height, double band)
    {
        if (p.X < -1 || p.Y < -1 || p.X > width + 1 || p.Y > height + 1) return false;
        double fromEdge = Math.Min(Math.Min(p.X, width - p.X), Math.Min(p.Y, height - p.Y));
        // The band's outer three quarters are what you see; its last quarter is a faint fall-off.
        return fromEdge < band * .75 + DodgeReach;
    }
}
