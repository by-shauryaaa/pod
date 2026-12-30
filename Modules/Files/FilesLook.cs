using System.IO;
using System.Windows;
using System.Windows.Media;
using AgyPet.Controls;
using AgyPet.Modules.Downloads;

namespace AgyPet.Modules.Files;

public enum FilesSide { Downloads, Screenshots }

// Something that just happened, timed by the module so both copies of a card agree on how far along it is.
// From: the colour the card had until then, when the new one sweeps across it.
public sealed record FileMoment(double At, Color? From = null, bool FromRight = false)
{
    public double Age => MotionElement.Time() - At;
    public static FileMoment Now(Color? from = null, bool fromRight = false) => new(MotionElement.Time(), from, fromRight);
}

// The numbers of docs/files-redesign-plan.md.
public static class FilesLook
{
    public const double Light = 250, Heavy = 900, Paused = 150;
    private const double Megabyte = 1024 * 1024, FastCard = 12 * Megabyte, FastRow = 8 * Megabyte;
    // Longer ones would be too small to read.
    private const int LongestType = 10;

    // The type in huge letters: heavier the faster it comes in.
    public static double Weight(DownloadSnapshot s) => s.Form switch
    {
        DownloadForm.Finished => Heavy,
        DownloadForm.Paused => Paused,
        _ => Light + (Heavy - Light) * Speed(s.Speed, FastCard)
    };

    public static double RowWeight(DownloadRow row) => row.State switch
    {
        DownloadState.Completed => 800,
        DownloadState.Paused => 200,
        _ => 300 + 600 * Speed(row.Speed, FastRow)
    };

    // The icon in the round tile goes from 100 to 700 while the letters go from 250 to 900. The tick settles at 500.
    public static double IconWeight(DownloadSnapshot s) =>
        s.Form == DownloadForm.Finished ? 500 : Math.Clamp(100 + 600 * (Weight(s) - Light) / (Heavy - Light), 100, 700);

    private static double Speed(double bytes, double fast) => Math.Clamp(Math.Sqrt(Math.Max(0, bytes) / fast), 0, 1);

    public static int Icon(DownloadForm form) => form switch
    {
        DownloadForm.Finished => SystemShapes.DownloadDone,
        DownloadForm.Paused => SystemShapes.Pause,
        _ => SystemShapes.Download
    };

    public static Color Surface(DownloadForm form) => form == DownloadForm.Finished ? DownloadsModule.FinishedSurface : DownloadsModule.DownloadingSurface;

    // "Holiday photos.zip" is "Holiday photos" and "zip". Endings that can't be written in the big letters are left on the name.
    public static (string Name, string Type) Split(string file)
    {
        string type = Path.GetExtension(file).TrimStart('.').ToLowerInvariant(), name = Path.GetFileNameWithoutExtension(file);
        bool fits = type.Length is > 0 and <= LongestType && name.Length > 0 && type.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c));
        return fits ? (name, type) : (file, "file");
    }
}
