using System.IO;
using System.Windows.Media.Imaging;

namespace AgyPet.Modules.Screenshots;

public sealed record ScreenshotImage(BitmapSource Thumbnail, int Width, int Height);

// WIC decoding (the codecs Explorer uses for thumbnails). Safe to call off the UI thread: results are frozen.
public static class ScreenshotImages
{
    // The preview is 184 DIP wide; 460 px covers 250 % scaling.
    public const int ThumbnailWidth = 460;

    private static FileStream Open(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    public static long? Length(string path)
    {
        try { return new FileInfo(path).Length; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    // Null when the file is locked, incomplete, too large or not a decodable image.
    public static ScreenshotImage? Decode(string path, int width = ThumbnailWidth)
    {
        try
        {
            using var stream = Open(path);
            if (stream.Length == 0 || stream.Length > ScreenshotRules.MaxBytes || !IsComplete(stream)) return null;
            stream.Position = 0;
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            int pixelWidth = frame.PixelWidth, pixelHeight = frame.PixelHeight;
            if (pixelWidth <= 0 || pixelHeight <= 0 || pixelWidth > ScreenshotRules.MaxSide || pixelHeight > ScreenshotRules.MaxSide) return null;
            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.StreamSource = stream;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.DecodePixelWidth = Math.Min(pixelWidth, width);
            image.EndInit();
            image.Freeze();
            return new ScreenshotImage(image, pixelWidth, pixelHeight);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
            or FileFormatException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        { return null; }
    }

    // WIC decodes a truncated file without complaint (missing rows come out blank), so check the end marker:
    // a finished PNG ends with its IEND chunk and a finished JPEG with FFD9 (some writers pad a few bytes after it).
    public static bool IsComplete(Stream stream)
    {
        if (stream.Length < 16) return false;
        Span<byte> head = stackalloc byte[4];
        stream.Position = 0; stream.ReadExactly(head);
        int tailLength = (int)Math.Min(64, stream.Length);
        var tail = new byte[tailLength];
        stream.Position = stream.Length - tailLength; stream.ReadExactly(tail);
        if (head is [0x89, 0x50, 0x4E, 0x47])
            return tail.AsSpan(tailLength - 12).SequenceEqual(new byte[] { 0, 0, 0, 0, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82 });
        if (head[0] == 0xFF && head[1] == 0xD8)
            for (int i = tailLength - 2; i >= 0; i--) if (tail[i] == 0xFF && tail[i + 1] == 0xD9) return true;
        return false;
    }

    public static BitmapSource? LoadFull(string path) => Decode(path, ScreenshotRules.MaxSide)?.Thumbnail;
}
