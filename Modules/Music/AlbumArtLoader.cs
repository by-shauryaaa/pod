using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgyPet.Modules.Music;

// Square, centre-cropped, frozen album art plus its card tint. Image is null when the session has no usable art.
public sealed record AlbumArt(BitmapSource? Image, Color? Tint);

// Decodes thumbnails off the UI thread, keeping their aspect ratio, and keeps the last few in memory (nothing on disk).
public sealed class AlbumArtLoader
{
    // Longest side: the expanded card shows art 184 DIP wide, which is 460 px at 250 % scaling.
    public const int PixelSize = 512;
    public const int CacheSize = 8;

    private sealed record Entry(AlbumArt Art, bool FromThumbnail);
    private readonly Dictionary<string, Entry> _cache = new();
    private readonly LinkedList<string> _order = new();
    private readonly Dictionary<string, Task<AlbumArt>> _loading = new();
    private readonly Func<Stream, AlbumArt> _decode;

    public AlbumArtLoader(Func<Stream, AlbumArt>? decode = null) => _decode = decode ?? Decode;

    public bool TryGet(string trackKey, out AlbumArt art)
    {
        if (_cache.TryGetValue(trackKey, out var entry)) { Touch(trackKey); art = entry.Art; return true; }
        art = new AlbumArt(null, null);
        return false;
    }

    // Loads the snapshot's art once per song. A song first seen without a thumbnail is retried once one appears.
    // Call on the UI thread; the result is cached before the task completes.
    public Task<AlbumArt> LoadAsync(MediaSessionSnapshot snapshot)
    {
        string key = snapshot.TrackKey;
        bool hasThumbnail = snapshot.OpenThumbnail != null;
        if (_cache.TryGetValue(key, out var cached) && (cached.FromThumbnail || !hasThumbnail))
        { Touch(key); return Task.FromResult(cached.Art); }
        if (_loading.TryGetValue(key, out var running)) return running;
        var task = LoadCoreAsync(snapshot);
        // A load without a thumbnail finishes synchronously (and has already left _loading).
        if (!task.IsCompleted) _loading[key] = task;
        return task;
    }

    private async Task<AlbumArt> LoadCoreAsync(MediaSessionSnapshot snapshot)
    {
        string key = snapshot.TrackKey;
        var art = new AlbumArt(null, null);
        try
        {
            if (snapshot.OpenThumbnail != null)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                using var stream = await snapshot.OpenThumbnail(timeout.Token);
                if (stream != null) art = await Task.Run(() => _decode(stream));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { art = new AlbumArt(null, null); }
        finally { _loading.Remove(key); }
        Store(key, new Entry(art, snapshot.OpenThumbnail != null));
        return art;
    }

    private void Store(string key, Entry entry)
    {
        _cache[key] = entry;
        Touch(key);
        while (_order.Count > CacheSize) { _cache.Remove(_order.Last!.Value); _order.RemoveLast(); }
    }

    private void Touch(string key) { _order.Remove(key); _order.AddFirst(key); }

    public void Clear() { _cache.Clear(); _order.Clear(); }

    // Any WPF-decodable image (JPEG, PNG, BMP, GIF, TIFF, WebP with the codec). Corrupt data gives no art.
    public static AlbumArt Decode(Stream stream)
    {
        try
        {
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (frame.PixelWidth < 1 || frame.PixelHeight < 1) return new AlbumArt(null, null);
            // Whole image, scaled down so its longest side is at most PixelSize (never enlarged). The expanded card fills
            // its width with it (a 16:9 video thumbnail makes a shorter card); the round art crops to fill.
            BitmapSource scaled = frame;
            double scale = Math.Min(1.0, (double)PixelSize / Math.Max(frame.PixelWidth, frame.PixelHeight));
            if (scale < 1.0) scaled = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
            var converted = new FormatConvertedBitmap(scaled, PixelFormats.Pbgra32, null, 0);
            int width = converted.PixelWidth, height = converted.PixelHeight, stride = width * 4;
            var pixels = new byte[stride * height];
            converted.CopyPixels(pixels, stride, 0);
            // A copy at the final size, so nothing keeps the full-resolution frame alive.
            var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            image.Freeze();
            return new AlbumArt(image, ArtPalette.FromPixels(Sample(pixels, width, height)));
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException
            or IOException or System.Runtime.InteropServices.COMException or OverflowException)
        {
            return new AlbumArt(null, null);
        }
    }

    // About 24 × 24 evenly spaced pixels are plenty for the palette.
    private static byte[] Sample(byte[] pixels, int width, int height)
    {
        int step = Math.Max(1, Math.Max(width, height) / 24);
        var sample = new List<byte>();
        for (int y = 0; y < height; y += step)
            for (int x = 0; x < width; x += step)
                sample.AddRange(pixels.AsSpan((y * width + x) * 4, 4).ToArray());
        return sample.ToArray();
    }
}
