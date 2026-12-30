using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AgyPet.Controls;

static partial class Program
{
    // Every stored shape at every weight, to compare with the mockup. dotnet run --project Tests -- --system-shapes
    static void RunSystemShapes()
    {
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen())
        {
            draw.DrawRectangle(Brushes.White, null, new Rect(0, 0, 900, 700));
            double y = 40;
            foreach (double weight in new[] { 100.0, 180, 250, 400, 520, 650, 780, 900 })
            {
                double x = 10;
                foreach (char c in "ABCabc0123456789%") { Put(draw, x, y, g => ShapeBlend.WriteLetter(g, c, weight, 40)); x += ShapeBlend.LetterAdvance(c, weight) * 40; }
                y += 44;
            }
            foreach (double fill in new[] { 0.0, 0.5, 1.0 })
            {
                double x = 30;
                foreach (double weight in new[] { 100.0, 250, 400, 700 })
                    foreach (int icon in new[] { SystemShapes.Bolt, SystemShapes.Leaf, SystemShapes.SignIn, SystemShapes.Plane, SystemShapes.PlaneOff, SystemShapes.Restart })
                    { Put(draw, x, y, g => ShapeBlend.WriteIcon(g, icon, weight, fill, 34)); x += 36; }
                y += 44;
            }
            Put(draw, 30, y, g => ShapeBlend.WriteIcon(g, SystemShapes.Mic, 500, 1, 34));
            Put(draw, 66, y, g => ShapeBlend.WriteIcon(g, SystemShapes.Camera, 500, 1, 34));
        }
        var bitmap = new RenderTargetBitmap(900, 520, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        Directory.CreateDirectory("obj");
        using var file = File.Create("obj/system-shapes.png");
        png.Save(file);

        static void Put(DrawingContext draw, double x, double y, System.Action<StreamGeometry> write)
        {
            var shape = new StreamGeometry();
            write(shape);
            draw.PushTransform(new TranslateTransform(x, y));
            draw.DrawGeometry(Brushes.Black, null, shape);
            draw.Pop();
        }
    }
}

static partial class Program
{
    // Every pop-up at moments of its animation, then at rest, then full, to put next to the mockup.
    // dotnet run --project Tests -- --system-cards [scale]
    static void RunSystemCards(double scale)
    {
        CreateTestApp();
        double[] moments = { 0, 200, 300, 400, 500, 650, 800, 1000, 1200, 1e6 };
        var kinds = System.Enum.GetValues<AgyPet.Modules.SystemMod.PopKind>();
        double rowHeight = 46, left = 90, step = 122;
        double width = left + moments.Length * step + 210;
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen())
        {
            draw.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xEE, 0xF0, 0xF3)), null, new Rect(0, 0, width, kinds.Length * rowHeight + 6));
            for (int i = 0; i < kinds.Length; i++)
            {
                var pop = AgyPet.Modules.SystemMod.SystemModule.Sample(kinds[i]);
                var (title, detail) = pop.Words(false, false);
                draw.DrawText(new FormattedText(kinds[i].ToString(), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, Brushes.Black, 1), new Point(6, i * rowHeight + 16));
                for (int m = 0; m <= moments.Length; m++)
                {
                    bool full = m == moments.Length;
                    double w = full ? pop.Spec.Full : PopFace.ShortWidth(kinds[i], title);
                    draw.PushTransform(new TranslateTransform(left + m * step, i * rowHeight + 6));
                    draw.PushClip(new RectangleGeometry(new Rect(0, 0, w, 40), 20, 20));
                    draw.DrawRectangle(new SolidColorBrush(pop.Spec.Card), null, new Rect(0, 0, w, 40));
                    new PopFace().Draw(draw, new Size(w, 40), w, pop, title, detail, full, full ? 1e6 : moments[m], 1, scale);
                    draw.Pop();
                    draw.Pop();
                }
            }
        }
        var bitmap = new RenderTargetBitmap((int)(width * scale), (int)((kinds.Length * rowHeight + 6) * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        Directory.CreateDirectory("obj");
        using var file = File.Create("obj/system-cards.png");
        new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } }.Save(file);
    }
}
