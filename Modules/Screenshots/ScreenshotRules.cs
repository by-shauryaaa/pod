using System.IO;
using AgyPet.Modules.Downloads;

namespace AgyPet.Modules.Screenshots;

public static class ScreenshotRules
{
    public static readonly TimeSpan FreshWindow = TimeSpan.FromSeconds(30);
    public const long MaxBytes = 64L * 1024 * 1024;
    public const int MaxSide = 16384;

    public static bool IsImage(string path) => Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg";

    // A move keeps the old creation time, so files moved in from elsewhere (or restored by OneDrive) are ignored.
    public static bool IsFresh(DateTime createdUtc, DateTime nowUtc) => nowUtc - createdUtc <= FreshWindow;

    public static bool IsDirectChild(string folder, string path) => TempFileRules.IsDirectChild(folder, path);

    // Any app can drop a file into the folder, so names get the same treatment as download names.
    public static string DisplayName(string path) => TempFileRules.Sanitize(Path.GetFileName(path));

    public static string Dimensions(int width, int height) => $"{width}x{height}";

    public static string Ago(TimeSpan age) => age.TotalMinutes < 1 ? "just now"
        : age.TotalHours < 1 ? $"{(int)age.TotalMinutes} min ago"
        : age.TotalDays < 1 ? $"{(int)age.TotalHours} h ago" : $"{(int)age.TotalDays} d ago";
}
