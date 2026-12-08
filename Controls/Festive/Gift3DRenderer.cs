using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace AgyPet.Controls.Festive;

// Lightweight 3D-projected wrapped gift box + crossed ribbon + bow and burst sparkles for DrawingContext.
internal static class Gift3DRenderer
{
    private static readonly (Color Box, Color Ribbon)[] Palettes =
    {
        (Color.FromRgb(0xD2, 0x2A, 0x36), Color.FromRgb(0xF6, 0xCB, 0x4E)), // Crimson & gold
        (Color.FromRgb(0x26, 0x92, 0x52), Color.FromRgb(0xF6, 0xCB, 0x4E)), // Emerald & gold
        (Color.FromRgb(0x32, 0x72, 0xD2), Color.FromRgb(0xEC, 0xF2, 0xFA)), // Sapphire & silver
        (Color.FromRgb(0x9C, 0x38, 0x98), Color.FromRgb(0xFA, 0xE6, 0xC4)), // Plum & champagne
    };

    private static readonly Color[] SparklePalette =
    {
        Color.FromRgb(0xFF, 0xD6, 0x5A),
        Color.FromRgb(0xFF, 0x58, 0x58),
        Color.FromRgb(0x64, 0xE5, 0x8A),
        Color.FromRgb(0x6A, 0xBA, 0xFF),
        Color.FromRgb(0xFF, 0x8C, 0xDC),
        Colors.White
    };

    private static readonly Vector3D LightDir = Normalize(new Vector3D(-0.4, 0.8, 0.65));

    private static Vector3D Normalize(Vector3D v) { v.Normalize(); return v; }

    public static void DrawGift3D(DrawingContext dc, double cx, double cy, double size, double rx, double ry, double rz, int colour, double opacity = 1)
    {
        if (opacity <= 0.01) return;
        var pal = Palettes[Math.Abs(colour) % Palettes.Length];
        if (opacity < 0.99) dc.PushOpacity(opacity);

        var rot = BuildRotation(rx, ry, rz);
        var faces = new List<(Point[] Pts, double Z, Color Fill)>(16);

        double h = size * 0.5;
        // Main wrapped box
        AddBoxFaces(faces, rot, cx, cy, h, h * 0.92, h, pal.Box);
        // Crossed ribbon bands slightly proud of the box
        AddBoxFaces(faces, rot, cx, cy, h * 1.03, h * 0.96, h * 0.21, pal.Ribbon);
        AddBoxFaces(faces, rot, cx, cy, h * 0.21, h * 0.96, h * 1.03, pal.Ribbon);

        faces.Sort((a, b) => a.Z.CompareTo(b.Z));
        foreach (var f in faces)
        {
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(f.Pts[0], true, true);
                ctx.PolyLineTo(new[] { f.Pts[1], f.Pts[2], f.Pts[3] }, true, false);
            }
            geo.Freeze();
            var br = new SolidColorBrush(f.Fill);
            br.Freeze();
            dc.DrawGeometry(br, null, geo);
        }

        // Bow loops on the local +Y top face
        var topCenter = rot.Transform(new Vector3D(0, h * 1.05, 0));
        var bowLeft = rot.Transform(new Vector3D(-h * 0.34, h * 1.18, 0));
        var bowRight = rot.Transform(new Vector3D(h * 0.34, h * 1.18, 0));
        var bowPen = new Pen(new SolidColorBrush(pal.Ribbon), Math.Max(1.2, size * 0.14))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        bowPen.Freeze();
        dc.DrawLine(bowPen, Project(cx, cy, topCenter), Project(cx, cy, bowLeft));
        dc.DrawLine(bowPen, Project(cx, cy, topCenter), Project(cx, cy, bowRight));
        var knotBrush = new SolidColorBrush(Shade(pal.Ribbon, 0.95));
        knotBrush.Freeze();
        var kp = Project(cx, cy, topCenter);
        dc.DrawEllipse(knotBrush, null, kp, size * 0.12, size * 0.12);

        if (opacity < 0.99) dc.Pop();
    }

    public static void DrawSparkle(DrawingContext dc, double x, double y, double size, int colour, double lifeFrac, bool fourPoint)
    {
        if (lifeFrac <= 0) return;
        var c = SparklePalette[Math.Abs(colour) % SparklePalette.Length];
        byte a = (byte)Math.Clamp(lifeFrac * 255, 0, 255);
        var br = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
        br.Freeze();

        if (fourPoint)
        {
            double r = size * 1.6;
            var pen = new Pen(br, Math.Max(0.8, size * 0.42)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            dc.DrawLine(pen, new Point(x - r, y), new Point(x + r, y));
            dc.DrawLine(pen, new Point(x, y - r), new Point(x, y + r));
        }
        else
        {
            dc.DrawEllipse(br, null, new Point(x, y), size * 0.7, size * 0.7);
        }
    }

    private static Matrix3D BuildRotation(double rx, double ry, double rz)
    {
        var m = Matrix3D.Identity;
        m.Rotate(new Quaternion(new Vector3D(1, 0, 0), rx * 180 / Math.PI));
        m.Rotate(new Quaternion(new Vector3D(0, 1, 0), ry * 180 / Math.PI));
        m.Rotate(new Quaternion(new Vector3D(0, 0, 1), rz * 180 / Math.PI));
        return m;
    }

    private static Point Project(double cx, double cy, Vector3D p)
    {
        double persp = 140.0 / Math.Max(40.0, 140.0 - p.Z);
        return new Point(cx + p.X * persp, cy - p.Y * persp);
    }

    private static Color Shade(Color baseCol, double lit)
    {
        byte C(byte v) => (byte)Math.Clamp((int)Math.Round(v * lit), 0, 255);
        return Color.FromRgb(C(baseCol.R), C(baseCol.G), C(baseCol.B));
    }

    private static void AddBoxFaces(List<(Point[] Pts, double Z, Color Fill)> faces, Matrix3D rot, double cx, double cy, double hx, double hy, double hz, Color baseCol)
    {
        void Face(Vector3D p0, Vector3D p1, Vector3D p2, Vector3D p3, Vector3D normal)
        {
            var n = rot.Transform(normal);
            if (n.Z <= -0.05) return; // back-face cull
            var w0 = rot.Transform(p0);
            var w1 = rot.Transform(p1);
            var w2 = rot.Transform(p2);
            var w3 = rot.Transform(p3);
            double z = (w0.Z + w1.Z + w2.Z + w3.Z) * 0.25;
            double lit = 0.42 + Math.Max(0, Vector3D.DotProduct(n, LightDir)) * 0.62;
            faces.Add((new[] { Project(cx, cy, w0), Project(cx, cy, w1), Project(cx, cy, w2), Project(cx, cy, w3) }, z, Shade(baseCol, lit)));
        }

        Face(new(-hx, -hy, hz), new(hx, -hy, hz), new(hx, hy, hz), new(-hx, hy, hz), new(0, 0, 1));
        Face(new(hx, -hy, -hz), new(-hx, -hy, -hz), new(-hx, hy, -hz), new(hx, hy, -hz), new(0, 0, -1));
        Face(new(hx, -hy, hz), new(hx, -hy, -hz), new(hx, hy, -hz), new(hx, hy, hz), new(1, 0, 0));
        Face(new(-hx, -hy, -hz), new(-hx, -hy, hz), new(-hx, hy, hz), new(-hx, hy, -hz), new(-1, 0, 0));
        Face(new(-hx, hy, hz), new(hx, hy, hz), new(hx, hy, -hz), new(-hx, hy, -hz), new(0, 1, 0));
        Face(new(-hx, -hy, -hz), new(hx, -hy, -hz), new(hx, -hy, hz), new(-hx, -hy, hz), new(0, -1, 0));
    }
}
