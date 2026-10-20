using System.Globalization;
using System.IO;
using System.Text;

namespace AgyPet.Modules.Downloads;

public sealed record TempFileInfo(string Path, string FinalPath, string DisplayName, string Family, bool IsUnconfirmed);

public static class TempFileRules
{
    public static bool TryParse(string path, out TempFileInfo info)
    {
        info = null!;
        string? suffix = new[] { ".crdownload", ".part", ".opdownload" }.FirstOrDefault(s => path.EndsWith(s, StringComparison.OrdinalIgnoreCase));
        if (suffix == null) return false;
        string final = path[..^suffix.Length];
        string name = Path.GetFileName(final);
        bool unconfirmed = name.StartsWith("Unconfirmed ", StringComparison.OrdinalIgnoreCase) && suffix == ".crdownload";
        info = new(path, final, unconfirmed ? "Download" : Sanitize(name),
            suffix == ".part" ? "Firefox/Zen" : suffix == ".opdownload" ? "Opera" : "Chromium", unconfirmed);
        return true;
    }

    public static string Sanitize(string name)
    {
        var result = new StringBuilder();
        bool space = false;
        foreach (var rune in name.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Format or UnicodeCategory.Control) continue;
            if (Rune.IsWhiteSpace(rune)) { space = result.Length > 0; continue; }
            if (space) result.Append(' ');
            space = false;
            result.Append(rune.ToString());
        }
        string cleaned = result.ToString();
        if (cleaned.Length <= 120) return cleaned.Length == 0 ? "Download" : cleaned;
        string extension = Path.GetExtension(cleaned);
        if (extension.Length > 30) extension = extension[..30];
        return cleaned[..(119 - extension.Length)] + "…" + extension;
    }

    public static string FormatBytes(double bytes, bool speed = false)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
        double value = Math.Max(0, bytes);
        int unit = 0;
        while (Math.Round(value) >= 1000 && unit < units.Length - 1) { value /= 1024; unit++; }
        string format = value >= 10 || unit == 0 ? "0" : value < 1 ? "0.00" : "0.0";
        return value.ToString(format, CultureInfo.InvariantCulture) + " " + units[unit] + (speed ? "/s" : "");
    }

    public static bool IsDirectChild(string folder, string path)
    {
        try
        {
            return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)),
                Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ""), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException) { return false; }
    }
}
