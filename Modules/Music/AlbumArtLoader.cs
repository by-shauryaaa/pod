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

    // Hash identifies the picture's bytes. Suspect: it is the same picture as another album's song from this app,
    // which usually means the app has sent the new title but still has the previous song's cover.
    private sealed record Entry(AlbumArt Art, bool FromThumbnail, long Stamp, string AppId, string Album, string? Hash, bool Suspect);
    private sealed record Loading(Task<AlbumArt> Task, long Stamp);
    private readonly Dictionary<string, Entry> _cache = new();
    private readonly LinkedList<string> _order = new();
    private readonly Dictionary<string, Loading> _loading = new();
    private readonly Func<Stream, AlbumArt> _decode;

    public AlbumArtLoader(Func<Stream, AlbumArt>? decode = null) => _decode = decode ?? Decode;

    public bool TryGet(string trackKey, out AlbumArt art)
    {
        if (_cache.TryGetValue(trackKey, out var entry)) { Touch(trackKey); art = entry.Art; return true; }
        art = new AlbumArt(null, null);
        return false;
    }

    public bool IsSuspect(string trackKey) => _cache.TryGetValue(trackKey, out var entry) && entry.Suspect;

    // The app kept sending the same picture, so it really is this song's.
    public void Accept(string trackKey)
    {
        if (_cache.TryGetValue(trackKey, out var entry)) _cache[trackKey] = entry with { Suspect = false };
    }

    // Loads the snapshot's art, and again only when the app may have changed it (a newer stamp); the same picture
    // isn't decoded twice. Call on the UI thread; the result is cached before the task completes.
    public Task<AlbumArt> LoadAsync(MediaSessionSnapshot snapshot)
    {
        string key = snapshot.TrackKey;
        bool hasThumbnail = snapshot.OpenThumbnail != null;
        if (_cache.TryGetValue(key, out var cached) && (!hasThumbnail || (cached.FromThumbnail && snapshot.ThumbnailStamp <= cached.Stamp)))
        { Touch(key); return Task.FromResult(cached.Art); }
        if (_loading.TryGetValue(key, out var running) && (!hasThumbnail || snapshot.ThumbnailStamp <= running.Stamp)) return running.Task;
        var task = LoadCoreAsync(snapshot);
        // A load without a thumbnail finishes synchronously.
        if (!task.IsCompleted) _loading[key] = new Loading(task, snapshot.ThumbnailStamp);
        return task;
    }

    private async Task<AlbumArt> LoadCoreAsync(MediaSessionSnapshot snapshot)
    {
        string key = snapshot.TrackKey;
        string? known = _cache.TryGetValue(key, out var before) ? before.Hash : null, hash = null;
        var art = new AlbumArt(null, null);
        try
        {
            if (snapshot.OpenThumbnail != null)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                using var stream = await snapshot.OpenThumbnail(timeout.Token);
                if (stream != null)
                    (hash, art) = await Task.Run(() =>
                    {
                        using var copy = new MemoryStream();
                        stream.CopyTo(copy);
                        string read = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(copy.GetBuffer().AsSpan(0, (int)copy.Length)));
                        copy.Position = 0;
                        return (read, read == known ? before!.Art : _decode(copy));
                    });
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { hash = null; art = new AlbumArt(null, null); }
        if (_loading.TryGetValue(key, out var mine) && mine.Stamp == snapshot.ThumbnailStamp) _loading.Remove(key);
        // A newer picture may have finished first.
        if (_cache.TryGetValue(key, out var current) && current.FromThumbnail && current.Stamp > snapshot.ThumbnailStamp) return current.Art;

        bool borrowed = hash != null && IsBorrowed(key, snapshot, hash);
        bool holdsGood = current is { Art.Image: not null, Suspect: false };
        // Keep a good picture over an unreadable one, or over the previous song's when returning to a song.
        if (hash != null && hash == current?.Hash || holdsGood && (art.Image == null || borrowed))
            Store(key, current! with { Stamp = snapshot.ThumbnailStamp });
        else
            Store(key, new Entry(art, snapshot.OpenThumbnail != null, snapshot.ThumbnailStamp, snapshot.AppId, snapshot.Track.Album, hash, borrowed));
        return _cache[key].Art;
    }

    private bool IsBorrowed(string key, MediaSessionSnapshot snapshot, string hash)
    {
        var same = _cache.Where(other => other.Key != key && other.Value.Hash == hash && other.Value.AppId == snapshot.AppId).Select(other => other.Value).ToList();
        string album = snapshot.Track.Album;
        return same.Count > 0 && (album.Length == 0 || !same.Any(e => e.Album == album && !e.Suspect));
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
