using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;

namespace AgyPet.Modules.Screenshots;

// Windows' built-in text recognition. Runs on this device; nothing is sent anywhere.
public static class ScreenshotText
{
    // Null when no recognition language is installed; "" when the image has no text.
    public static async Task<string?> RecognizeAsync(string path)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine == null) return null;
        var file = await StorageFile.GetFileFromPathAsync(path);
        using var stream = await file.OpenAsync(FileAccessMode.Read);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        // The engine refuses images larger than MaxImageDimension on either side, so scale those down.
        var transform = new BitmapTransform();
        double max = OcrEngine.MaxImageDimension, scale = Math.Min(1, Math.Min(max / decoder.PixelWidth, max / decoder.PixelHeight));
        if (scale < 1) { transform.ScaledWidth = (uint)(decoder.PixelWidth * scale); transform.ScaledHeight = (uint)(decoder.PixelHeight * scale); }
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        var result = await engine.RecognizeAsync(bitmap);
        return string.Join(Environment.NewLine, result.Lines.Select(line => line.Text)).Trim();
    }
}
