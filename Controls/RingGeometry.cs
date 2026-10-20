using System.Windows;
using System.Windows.Media;

namespace AgyPet.Controls;

// Frozen arc geometry shared by the pod's progress rings. Angles are degrees clockwise from 12 o'clock.
public static class RingGeometry
{
    public static Geometry Arc(Point center, double radius, double startAngle, double sweepAngle)
    {
        sweepAngle = Math.Clamp(sweepAngle, 0, 360);
        Geometry geometry;
        if (sweepAngle >= 360) geometry = new EllipseGeometry(center, radius, radius);
        else
        {
            Point At(double degrees)
            {
                double r = (degrees - 90) * Math.PI / 180;
                return new(center.X + radius * Math.Cos(r), center.Y + radius * Math.Sin(r));
            }
            var figure = new PathFigure { StartPoint = At(startAngle) };
            figure.Segments.Add(new ArcSegment(At(startAngle + sweepAngle), new Size(radius, radius), 0, sweepAngle > 180, SweepDirection.Clockwise, true));
            geometry = new PathGeometry(new[] { figure });
        }
        geometry.Freeze();
        return geometry;
    }
}
