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
