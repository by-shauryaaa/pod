using System;
using System.Windows;
using System.Windows.Media.Media3D;

namespace AgyPet.Controls.Festive;

// Builds smooth-normal MeshGeometry3D primitives for procedural 3D festive models.
internal sealed class MeshBuilder
{
    private readonly MeshGeometry3D _mesh = new();

    public MeshGeometry3D ToFrozenMesh()
    {
        _mesh.Freeze();
        return _mesh;
    }

    private int AddVertex(Point3D p, Vector3D n)
    {
        if (n.LengthSquared > 1e-8) n.Normalize();
        int idx = _mesh.Positions.Count;
        _mesh.Positions.Add(p);
        _mesh.Normals.Add(n);
        return idx;
    }

    private void Tri(int a, int b, int c)
    {
        _mesh.TriangleIndices.Add(a);
        _mesh.TriangleIndices.Add(b);
        _mesh.TriangleIndices.Add(c);
    }

    public void AddEllipsoid(double cx, double cy, double cz, double rx, double ry, double rz, int segU = 14, int segV = 8)
    {
        int baseIdx = _mesh.Positions.Count;
        for (int v = 0; v <= segV; v++)
        {
            double phi = Math.PI * v / segV;
            double sp = Math.Sin(phi), cp = Math.Cos(phi);
            for (int u = 0; u <= segU; u++)
            {
                double th = 2 * Math.PI * u / segU;
                double ct = Math.Cos(th), st = Math.Sin(th);
                double nx = sp * ct, ny = cp, nz = sp * st;
                AddVertex(
                    new Point3D(cx + rx * nx, cy + ry * ny, cz + rz * nz),
                    new Vector3D(nx / Math.Max(0.01, rx), ny / Math.Max(0.01, ry), nz / Math.Max(0.01, rz)));
            }
        }
        int row = segU + 1;
        for (int v = 0; v < segV; v++)
            for (int u = 0; u < segU; u++)
            {
                int i0 = baseIdx + v * row + u;
                int i1 = i0 + 1;
                int i2 = i0 + row;
                int i3 = i2 + 1;
                if (v > 0) Tri(i0, i1, i2);
                if (v < segV - 1) Tri(i1, i3, i2);
            }
    }

    public void AddFrustum(Point3D a, Point3D b, double rA, double rB, int seg = 10, bool capA = true, bool capB = true)
    {
        Vector3D axis = b - a;
        if (axis.LengthSquared < 1e-8) return;
        Vector3D dir = axis;
        dir.Normalize();
        Vector3D up = Math.Abs(dir.Y) < 0.9 ? new Vector3D(0, 1, 0) : new Vector3D(1, 0, 0);
        Vector3D u = Vector3D.CrossProduct(up, dir); u.Normalize();
        Vector3D w = Vector3D.CrossProduct(dir, u); w.Normalize();

        int baseIdx = _mesh.Positions.Count;
        for (int i = 0; i <= seg; i++)
        {
            double ang = 2 * Math.PI * i / seg;
            Vector3D rad = u * Math.Cos(ang) + w * Math.Sin(ang);
            AddVertex(a + rad * rA, rad);
            AddVertex(b + rad * rB, rad);
        }
        for (int i = 0; i < seg; i++)
        {
            int a0 = baseIdx + i * 2, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
            Tri(a0, a1, b0);
            Tri(b0, a1, b1);
        }

        if (capA && rA > 0.01)
        {
            int c = AddVertex(a, -dir);
            int ring = _mesh.Positions.Count;
            for (int i = 0; i <= seg; i++)
            {
                double ang = 2 * Math.PI * i / seg;
                AddVertex(a + (u * Math.Cos(ang) + w * Math.Sin(ang)) * rA, -dir);
            }
            for (int i = 0; i < seg; i++) Tri(c, ring + i + 1, ring + i);
        }
        if (capB && rB > 0.01)
        {
            int c = AddVertex(b, dir);
            int ring = _mesh.Positions.Count;
            for (int i = 0; i <= seg; i++)
            {
                double ang = 2 * Math.PI * i / seg;
                AddVertex(b + (u * Math.Cos(ang) + w * Math.Sin(ang)) * rB, dir);
            }
            for (int i = 0; i < seg; i++) Tri(c, ring + i, ring + i + 1);
        }
    }

    public void AddBox(double cx, double cy, double cz, double sx, double sy, double sz, double yawDeg = 0, double rollDeg = 0)
    {
        double hx = sx / 2, hy = sy / 2, hz = sz / 2;
        var q = new Quaternion(new Vector3D(0, 1, 0), yawDeg) * new Quaternion(new Vector3D(0, 0, 1), rollDeg);
        var mat = new Matrix3D();
        mat.Rotate(q);

        void Quad(Point3D p0, Point3D p1, Point3D p2, Point3D p3, Vector3D n)
        {
            var rn = mat.Transform(n);
            Point3D Xf(Point3D p)
            {
                var t = mat.Transform(new Vector3D(p.X, p.Y, p.Z));
                return new Point3D(cx + t.X, cy + t.Y, cz + t.Z);
            }
            int i0 = AddVertex(Xf(p0), rn), i1 = AddVertex(Xf(p1), rn), i2 = AddVertex(Xf(p2), rn), i3 = AddVertex(Xf(p3), rn);
            Tri(i0, i1, i2);
            Tri(i0, i2, i3);
        }

        Quad(new Point3D(-hx, -hy, hz), new Point3D(hx, -hy, hz), new Point3D(hx, hy, hz), new Point3D(-hx, hy, hz), new Vector3D(0, 0, 1));
        Quad(new Point3D(hx, -hy, -hz), new Point3D(-hx, -hy, -hz), new Point3D(-hx, hy, -hz), new Point3D(hx, hy, -hz), new Vector3D(0, 0, -1));
        Quad(new Point3D(hx, -hy, hz), new Point3D(hx, -hy, -hz), new Point3D(hx, hy, -hz), new Point3D(hx, hy, hz), new Vector3D(1, 0, 0));
        Quad(new Point3D(-hx, -hy, -hz), new Point3D(-hx, -hy, hz), new Point3D(-hx, hy, hz), new Point3D(-hx, hy, -hz), new Vector3D(-1, 0, 0));
        Quad(new Point3D(-hx, hy, hz), new Point3D(hx, hy, hz), new Point3D(hx, hy, -hz), new Point3D(-hx, hy, -hz), new Vector3D(0, 1, 0));
        Quad(new Point3D(-hx, -hy, -hz), new Point3D(hx, -hy, -hz), new Point3D(hx, -hy, hz), new Point3D(-hx, -hy, hz), new Vector3D(0, -1, 0));
    }

    // Extrudes a closed 2D polygon along Z in [z0, z1], useful for sculpted sleigh sides and curved runners.
    public void AddExtrudedPolygon(Point[] contour, double z0, double z1)
    {
        if (contour.Length < 3) return;
        int n = contour.Length;
        // Front (+Z) and back (-Z) caps using fan triangulation from centroid (contour is convex-ish / star-shaped around centroid).
        double mx = 0, my = 0;
        foreach (var p in contour) { mx += p.X; my += p.Y; }
        mx /= n; my /= n;

        int fc = AddVertex(new Point3D(mx, my, z1), new Vector3D(0, 0, 1));
        int fBase = _mesh.Positions.Count;
        for (int i = 0; i < n; i++) AddVertex(new Point3D(contour[i].X, contour[i].Y, z1), new Vector3D(0, 0, 1));
        for (int i = 0; i < n; i++) Tri(fc, fBase + i, fBase + (i + 1) % n);

        int bc = AddVertex(new Point3D(mx, my, z0), new Vector3D(0, 0, -1));
        int bBase = _mesh.Positions.Count;
        for (int i = 0; i < n; i++) AddVertex(new Point3D(contour[i].X, contour[i].Y, z0), new Vector3D(0, 0, -1));
        for (int i = 0; i < n; i++) Tri(bc, bBase + (i + 1) % n, bBase + i);

        // Side walls with outward edge normals
        for (int i = 0; i < n; i++)
        {
            var p0 = contour[i];
            var p1 = contour[(i + 1) % n];
            double dx = p1.X - p0.X, dy = p1.Y - p0.Y;
            var normal = new Vector3D(dy, -dx, 0);
            int v0 = AddVertex(new Point3D(p0.X, p0.Y, z1), normal);
            int v1 = AddVertex(new Point3D(p0.X, p0.Y, z0), normal);
            int v2 = AddVertex(new Point3D(p1.X, p1.Y, z0), normal);
            int v3 = AddVertex(new Point3D(p1.X, p1.Y, z1), normal);
            Tri(v0, v1, v2);
            Tri(v0, v2, v3);
        }
    }
}
