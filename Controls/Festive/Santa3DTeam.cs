using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace AgyPet.Controls.Festive;

// Builds and animates the frozen 3D meshes for Santa, his sleigh, and his 4-reindeer tandem team.
internal sealed class Santa3DTeam
{
    private sealed class DeerRig
    {
        public double X, Z, Phase;
        public required TranslateTransform3D BodyBob;
        public required (RotateTransform3D Upper, RotateTransform3D Lower, Point3D Hip, Point3D Knee, double Phase, bool Front)[] Legs;
    }

    private readonly Model3DGroup _root = new();
    private readonly RotateTransform3D _yaw = new(new AxisAngleRotation3D(new Vector3D(0, 1, 0), -14));
    private readonly RotateTransform3D _pitch = new(new AxisAngleRotation3D(new Vector3D(0, 0, 1), 0));
    private readonly RotateTransform3D _roll = new(new AxisAngleRotation3D(new Vector3D(1, 0, 0), 7));
    private readonly RotateTransform3D _waveArm = new(new AxisAngleRotation3D(new Vector3D(0, 0, 1), 0), new Point3D(-51, 14, 7.5));
    private readonly RotateTransform3D _hatTip = new(new AxisAngleRotation3D(new Vector3D(0, 0, 1), 0), new Point3D(-54, 28, 0));
    private readonly List<DeerRig> _deer = new();

    public Model3DGroup Root => _root;

    // Shared frozen materials
    private static readonly Material MatSleighRed = Glossy(0xC6, 0x1B, 0x26, 45, 0x55);
    private static readonly Material MatSleighDark = Matte(0x7A, 0x10, 0x18);
    private static readonly Material MatGold = Glossy(0xE8, 0xB2, 0x34, 75, 0xA0);
    private static readonly Material MatWood = Matte(0x6C, 0x42, 0x24);
    private static readonly Material MatSantaRed = Velvet(0xD6, 0x24, 0x30);
    private static readonly Material MatFur = Matte(0xF6, 0xF8, 0xFC);
    private static readonly Material MatSkin = Matte(0xF3, 0xC2, 0x9E);
    private static readonly Material MatCheek = Matte(0xE4, 0x82, 0x76);
    private static readonly Material MatLeather = Glossy(0x24, 0x20, 0x24, 30, 0x40);
    private static readonly Material MatSack = Matte(0x9A, 0x6C, 0x42);
    private static readonly Material MatDeerFur = Velvet(0x94, 0x5E, 0x36);
    private static readonly Material MatDeerBelly = Matte(0xE0, 0xCE, 0xB4);
    private static readonly Material MatAntler = Matte(0x58, 0x38, 0x20);
    private static readonly Material MatGiftBlue = Glossy(0x36, 0x78, 0xD4, 35, 0x40);
    private static readonly Material MatGiftGreen = Glossy(0x28, 0x98, 0x56, 35, 0x40);
    private static readonly Material MatLantern = Glowing(0xFF, 0xDC, 0x78, 0xFF, 0xC8, 0x50);
    private static readonly Material MatRudolphNose = Glowing(0xFF, 0x3B, 0x30, 0xFF, 0x28, 0x20);

    private static Material Matte(byte r, byte g, byte b)
    {
        var m = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(r, g, b)));
        m.Freeze();
        return m;
    }

    private static Material Velvet(byte r, byte g, byte b)
    {
        var g2 = new MaterialGroup();
        g2.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(r, g, b))));
        g2.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(40, 255, 235, 225)), 12));
        g2.Freeze();
        return g2;
    }

    private static Material Glossy(byte r, byte g, byte b, double power, byte specAlpha)
    {
        var g2 = new MaterialGroup();
        g2.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(r, g, b))));
        g2.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(specAlpha, 255, 250, 235)), power));
        g2.Freeze();
        return g2;
    }

    private static Material Glowing(byte r, byte g, byte b, byte er, byte eg, byte eb)
    {
        var g2 = new MaterialGroup();
        g2.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(r, g, b))));
        g2.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromRgb(er, eg, eb))));
        g2.Freeze();
        return g2;
    }

    private static GeometryModel3D Part(Action<MeshBuilder> build, Material mat)
    {
        var mb = new MeshBuilder();
        build(mb);
        return new GeometryModel3D(mb.ToFrozenMesh(), mat) { BackMaterial = mat };
    }

    public Santa3DTeam()
    {
        var tf = new Transform3DGroup();
        tf.Children.Add(_pitch);
        tf.Children.Add(_roll);
        tf.Children.Add(_yaw);
        _root.Transform = tf;

        // Lighting rig inside the team group so lights stay aligned with the sleigh/Rudolph
        _root.Children.Add(new AmbientLight(Color.FromRgb(0x52, 0x5A, 0x6E)));
        _root.Children.Add(new DirectionalLight(Color.FromRgb(0xFF, 0xF5, 0xE6), new Vector3D(-0.4, -0.78, -0.52)));
        _root.Children.Add(new DirectionalLight(Color.FromRgb(0x88, 0xB8, 0xFF), new Vector3D(0.5, 0.35, 0.8)));
        _root.Children.Add(new PointLight(Color.FromRgb(0xFF, 0x45, 0x3A), new Point3D(96, 12, 2.5)) { Range = 55, LinearAttenuation = 0.04 });
        _root.Children.Add(new PointLight(Color.FromRgb(0xFF, 0xC6, 0x64), new Point3D(-34, 9, 0)) { Range = 48, LinearAttenuation = 0.04 });

        BuildSleighAndSanta();
        BuildReindeerTeam();
    }

    private void BuildSleighAndSanta()
    {
        const double sx = -55;
        // Sculpted curved sleigh body + bottom + interior seat
        var sideContour = new[]
        {
            new Point(sx - 18, 12), new Point(sx - 16, 1), new Point(sx - 12, -4.5),
            new Point(sx + 10, -4.5), new Point(sx + 16, 2), new Point(sx + 20, 9),
            new Point(sx + 16, 10), new Point(sx + 11, 4), new Point(sx - 8, 4),
            new Point(sx - 13, 12)
        };
        _root.Children.Add(Part(mb =>
        {
            mb.AddExtrudedPolygon(sideContour, 8.0, 9.6);
            mb.AddExtrudedPolygon(sideContour, -9.6, -8.0);
        }, MatSleighRed));
        _root.Children.Add(Part(mb =>
        {
            mb.AddBox(sx - 1, -2.5, 0, 26, 3.6, 16.4);
            mb.AddBox(sx - 14, 6, 0, 5, 11, 16.4, rollDeg: -10);
            mb.AddBox(sx + 13, 3, 0, 8, 3.5, 16.4, rollDeg: 35);
        }, MatSleighDark));

        // Gold trim rails, runners, struts, lantern bracket
        _root.Children.Add(Part(mb =>
        {
            foreach (double z in new[] { -9.2, 9.2 })
            {
                mb.AddFrustum(new Point3D(sx - 17.5, 12.2, z), new Point3D(sx - 9, 4.5, z), 0.85, 0.85, 7);
                mb.AddFrustum(new Point3D(sx - 9, 4.5, z), new Point3D(sx + 11, 4.5, z), 0.85, 0.85, 7);
                mb.AddFrustum(new Point3D(sx + 11, 4.5, z), new Point3D(sx + 19, 9.6, z), 0.85, 0.85, 7);
                mb.AddEllipsoid(sx + 19.2, 9.6, z, 2.2, 2.2, 1.0, 10, 6);
                // Runner blade & upturned curl
                mb.AddFrustum(new Point3D(sx - 19, -9.0, z * 0.9), new Point3D(sx + 16, -9.0, z * 0.9), 0.95, 0.95, 7);
                mb.AddFrustum(new Point3D(sx + 16, -9.0, z * 0.9), new Point3D(sx + 22.5, -4.5, z * 0.9), 0.95, 0.75, 7);
                mb.AddFrustum(new Point3D(sx + 22.5, -4.5, z * 0.9), new Point3D(sx + 21.5, 0.5, z * 0.9), 0.75, 0.55, 7);
            }
            // Seat buckle & lantern cap
            mb.AddBox(sx + 11.4, 8.5, 0, 1.0, 2.4, 2.8);
            mb.AddFrustum(new Point3D(sx + 20.5, 12.2, 0), new Point3D(sx + 20.5, 13.6, 0), 1.8, 0.5, 7);
        }, MatGold));

        _root.Children.Add(Part(mb =>
        {
            foreach (double z in new[] { -8.3, 8.3 })
            {
                mb.AddFrustum(new Point3D(sx - 10, -9.0, z), new Point3D(sx - 8.5, -3.5, z), 0.75, 0.75, 6);
                mb.AddFrustum(new Point3D(sx + 8, -9.0, z), new Point3D(sx + 9, -3.5, z), 0.75, 0.75, 6);
            }
        }, MatWood));

        // Glowing front lantern
        _root.Children.Add(Part(mb => mb.AddEllipsoid(sx + 20.5, 10.2, 0, 1.7, 2.2, 1.7, 10, 6), MatLantern));

        // Toy sack + gifts peeking out in rear of sleigh
        _root.Children.Add(Part(mb =>
        {
            mb.AddEllipsoid(sx - 9.5, 9.0, 0, 7.2, 8.2, 7.0, 12, 8);
            mb.AddEllipsoid(sx - 10.5, 17.2, 0, 2.8, 2.0, 2.8, 10, 5);
        }, MatSack));
        _root.Children.Add(Part(mb => mb.AddBox(sx - 7, 16.2, 3.2, 4.6, 4.6, 4.6, yawDeg: 22, rollDeg: 10), MatGiftGreen));
        _root.Children.Add(Part(mb => mb.AddBox(sx - 12, 15.6, -3.4, 4.2, 5.2, 4.2, yawDeg: -18, rollDeg: -14), MatGiftBlue));

        // --- SANTA ---
        double px = sx + 4;
        _root.Children.Add(Part(mb =>
        {
            mb.AddEllipsoid(px, 9.0, 0, 7.2, 8.0, 7.4, 14, 8); // coat torso
            mb.AddFrustum(new Point3D(px + 1.5, 12.5, -6.5), new Point3D(px + 9.5, 9.5, -3.5), 2.1, 1.6, 8); // left arm to reins
            mb.AddFrustum(new Point3D(px + 0.2, 24.5, 0), new Point3D(px - 2.8, 29.8, 0), 4.4, 2.1, 10); // hat base
        }, MatSantaRed));

        // Fur trim, beard, mustache, hat brim, gloves
        _root.Children.Add(Part(mb =>
        {
            mb.AddEllipsoid(px, 15.6, 0, 5.4, 1.8, 5.6, 12, 6); // collar
            mb.AddEllipsoid(px + 3.4, 16.8, 0, 4.0, 4.3, 4.1, 12, 8); // upper beard
            mb.AddEllipsoid(px + 4.5, 13.4, 0, 2.8, 3.0, 3.0, 10, 6); // beard tip
            mb.AddEllipsoid(px + 4.8, 18.6, 1.5, 1.9, 0.95, 1.4, 8, 5); // mustache R
            mb.AddEllipsoid(px + 4.8, 18.6, -1.5, 1.9, 0.95, 1.4, 8, 5); // mustache L
            mb.AddEllipsoid(px + 0.3, 24.0, 0, 5.0, 1.6, 5.0, 12, 6); // hat brim
            mb.AddEllipsoid(px + 9.8, 9.4, -3.3, 1.7, 1.7, 1.7, 8, 5); // left glove
        }, MatFur));

        // Belt & eyes
        _root.Children.Add(Part(mb =>
        {
            mb.AddEllipsoid(px, 8.5, 0, 7.4, 1.35, 7.6, 12, 5);
            mb.AddEllipsoid(px + 3.9, 21.6, 1.7, 0.6, 0.7, 0.6, 8, 4);
            mb.AddEllipsoid(px + 3.9, 21.6, -1.7, 0.6, 0.7, 0.6, 8, 4);
        }, MatLeather));

        // Head & nose
        _root.Children.Add(Part(mb => mb.AddEllipsoid(px + 0.6, 20.5, 0, 4.5, 4.6, 4.5, 14, 8), MatSkin));
        _root.Children.Add(Part(mb =>
        {
            mb.AddEllipsoid(px + 5.1, 20.2, 0, 1.2, 1.0, 1.2, 8, 5);
            mb.AddEllipsoid(px + 4.0, 20.0, 2.3, 1.1, 0.9, 0.8, 8, 4);
            mb.AddEllipsoid(px + 4.0, 20.0, -2.3, 1.1, 0.9, 0.8, 8, 4);
        }, MatCheek));

        // Animated waving arm
        var armGroup = new Model3DGroup { Transform = _waveArm };
        armGroup.Children.Add(Part(mb => mb.AddFrustum(new Point3D(px, 14, 7.5), new Point3D(px - 2.5, 22.0, 9.2), 2.1, 1.6, 8), MatSantaRed));
        armGroup.Children.Add(Part(mb => mb.AddEllipsoid(px - 2.6, 22.2, 9.2, 1.8, 1.8, 1.8, 8, 5), MatFur));
        _root.Children.Add(armGroup);

        // Animated floppy hat tail + pom-pom
        var hatGroup = new Model3DGroup { Transform = _hatTip };
        hatGroup.Children.Add(Part(mb => mb.AddFrustum(new Point3D(px - 2.8, 29.8, 0), new Point3D(px - 7.5, 27.6, 0), 2.0, 0.9, 8), MatSantaRed));
        hatGroup.Children.Add(Part(mb => mb.AddEllipsoid(px - 8.1, 27.2, 0, 1.8, 1.8, 1.8, 8, 5), MatFur));
        _root.Children.Add(hatGroup);

        // Reins from sleigh prow to first reindeer
        _root.Children.Add(Part(mb =>
        {
            mb.AddFrustum(new Point3D(sx + 18, 7.5, -2.5), new Point3D(-12 + 6, 3.0, -2.5), 0.32, 0.32, 5);
            mb.AddFrustum(new Point3D(sx + 18, 7.5, 2.5), new Point3D(-12 + 6, 3.0, -2.5), 0.32, 0.32, 5);
            mb.AddFrustum(new Point3D(-12 + 6, 3.0, -2.5), new Point3D(78 + 6, 3.0, 2.5), 0.30, 0.30, 5);
        }, MatLeather));
    }

    private void BuildReindeerTeam()
    {
        // Scaled-down single-file 4-deer tandem with slight alternating Z-stagger for true 3D depth
        var specs = new (double X, double Z, double Phase, bool Rudolph)[]
        {
            (-12, -2.5, 0.0, false),
            ( 18,  2.5, 1.1, false),
            ( 48, -2.5, 2.2, false),
            ( 78,  2.5, 3.3, true),
        };

        foreach (var s in specs)
        {
            var bob = new TranslateTransform3D();
            var deerGroup = new Model3DGroup { Transform = bob };

            // Body, neck, head, ears
            deerGroup.Children.Add(Part(mb =>
            {
                mb.AddEllipsoid(s.X, 1.5, s.Z, 10.2, 4.5, 4.1, 12, 7);
                mb.AddFrustum(new Point3D(s.X + 5.8, 3.2, s.Z), new Point3D(s.X + 11.2, 11.4, s.Z), 3.1, 2.2, 8);
                mb.AddEllipsoid(s.X + 13.8, 12.6, s.Z, 4.5, 2.6, 2.4, 10, 6);
                mb.AddEllipsoid(s.X + 9.8, 14.4, s.Z + 1.8, 1.8, 0.9, 0.7, 6, 4);
                mb.AddEllipsoid(s.X + 9.8, 14.4, s.Z - 1.8, 1.8, 0.9, 0.7, 6, 4);
            }, MatDeerFur));

            // Cream underbelly & fluffy white tail
            deerGroup.Children.Add(Part(mb => mb.AddEllipsoid(s.X, 0.3, s.Z, 7.6, 3.3, 3.3, 10, 6), MatDeerBelly));
            deerGroup.Children.Add(Part(mb => mb.AddEllipsoid(s.X - 10.2, 4.0, s.Z, 1.9, 1.4, 1.4, 8, 5), MatFur));

            // Branching 3D antlers
            deerGroup.Children.Add(Part(mb =>
            {
                foreach (int side in new[] { -1, 1 })
                {
                    var p0 = new Point3D(s.X + 11.6, 14.8, s.Z + side * 1.1);
                    var p1 = new Point3D(s.X + 9.6, 20.4, s.Z + side * 3.0);
                    var p2 = new Point3D(s.X + 8.0, 24.4, s.Z + side * 4.2);
                    mb.AddFrustum(p0, p1, 0.55, 0.38, 6);
                    mb.AddFrustum(p1, p2, 0.38, 0.22, 6);
                    mb.AddFrustum(p1, new Point3D(s.X + 12.8, 22.8, s.Z + side * 3.5), 0.34, 0.18, 6);
                    mb.AddFrustum(new Point3D(s.X + 10.2, 18.2, s.Z + side * 2.2), new Point3D(s.X + 13.6, 19.6, s.Z + side * 2.5), 0.32, 0.16, 6);
                }
            }, MatAntler));

            // Eyes + nose (Rudolph glows!)
            deerGroup.Children.Add(Part(mb =>
            {
                mb.AddEllipsoid(s.X + 14.6, 13.7, s.Z + 1.9, 0.55, 0.65, 0.45, 6, 4);
                mb.AddEllipsoid(s.X + 14.6, 13.7, s.Z - 1.9, 0.55, 0.65, 0.45, 6, 4);
                if (!s.Rudolph) mb.AddEllipsoid(s.X + 18.2, 12.2, s.Z, 1.0, 1.0, 1.0, 8, 5);
            }, MatLeather));
            if (s.Rudolph)
                deerGroup.Children.Add(Part(mb => mb.AddEllipsoid(s.X + 18.4, 12.2, s.Z, 1.6, 1.6, 1.6, 10, 6), MatRudolphNose));

            // Red collar & brass jingle bell
            deerGroup.Children.Add(Part(mb => mb.AddFrustum(new Point3D(s.X + 5.2, 4.4, s.Z), new Point3D(s.X + 8.4, 0.3, s.Z), 3.8, 3.8, 9), MatSantaRed));
            deerGroup.Children.Add(Part(mb => mb.AddEllipsoid(s.X + 8.6, -1.8, s.Z, 1.25, 1.25, 1.25, 8, 5), MatGold));

            // 4 Articulated 3D legs (upper thigh/shoulder + lower shin/hoof)
            var legSpecs = new (double Hx, double Hz, double Ph, bool Front)[]
            {
                ( 6.4,  2.3, 0.0, true),
                ( 6.4, -2.3, 0.55, true),
                (-6.6,  2.3, Math.PI, false),
                (-6.6, -2.3, Math.PI + 0.55, false),
            };
            var legs = new (RotateTransform3D, RotateTransform3D, Point3D, Point3D, double, bool)[4];
            for (int i = 0; i < 4; i++)
            {
                var ls = legSpecs[i];
                var hip = new Point3D(s.X + ls.Hx, -0.5, s.Z + ls.Hz);
                var knee = new Point3D(hip.X, hip.Y - 5.6, hip.Z);
                var hoof = new Point3D(knee.X, knee.Y - 5.4, knee.Z);
                var rUpper = new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 0, 1), 0), hip);
                var rLower = new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 0, 1), 0), knee);

                var upperGroup = new Model3DGroup { Transform = rUpper };
                upperGroup.Children.Add(Part(mb => mb.AddFrustum(hip, knee, 1.15, 0.85, 6), MatDeerFur));

                var lowerGroup = new Model3DGroup { Transform = rLower };
                lowerGroup.Children.Add(Part(mb => mb.AddFrustum(knee, hoof, 0.85, 0.65, 6), MatDeerFur));
                lowerGroup.Children.Add(Part(mb => mb.AddEllipsoid(hoof.X, hoof.Y, hoof.Z, 0.85, 0.7, 0.85, 6, 4), MatLeather));
                upperGroup.Children.Add(lowerGroup);

                deerGroup.Children.Add(upperGroup);
                legs[i] = (rUpper, rLower, hip, knee, ls.Ph, ls.Front);
            }

            _root.Children.Add(deerGroup);
            _deer.Add(new DeerRig { X = s.X, Z = s.Z, Phase = s.Phase, BodyBob = bob, Legs = legs });
        }
    }

    public void Update(int direction, double pitchRad, double time)
    {
        // Three-quarter angle so 3D depth is always visible whether flying left or right.
        ((AxisAngleRotation3D)_yaw.Rotation).Angle = direction >= 0 ? -14 : 180 + 14;
        ((AxisAngleRotation3D)_pitch.Rotation).Angle = (direction >= 0 ? 1 : -1) * (pitchRad * 180 / Math.PI);
        ((AxisAngleRotation3D)_roll.Rotation).Angle = 7 + Math.Sin(time * 2.4) * 2.5;

        ((AxisAngleRotation3D)_waveArm.Rotation).Angle = Math.Sin(time * 6.5) * 18 + 8;
        ((AxisAngleRotation3D)_hatTip.Rotation).Angle = Math.Sin(time * 7.2) * 8;

        double gallop = time * 9.5;
        foreach (var d in _deer)
        {
            d.BodyBob.OffsetY = Math.Sin(time * 5.8 - d.Phase) * 1.9;
            foreach (var leg in d.Legs)
            {
                double a = Math.Sin(gallop - d.Phase + leg.Phase) * 0.78 + (leg.Front ? 0.22 : -0.22);
                double bend = (leg.Front ? -0.72 : 0.52) * (0.6 + 0.4 * Math.Cos(gallop - d.Phase + leg.Phase));
                ((AxisAngleRotation3D)leg.Upper.Rotation).Angle = a * 180 / Math.PI;
                ((AxisAngleRotation3D)leg.Lower.Rotation).Angle = bend * 180 / Math.PI;
            }
        }
    }
}
