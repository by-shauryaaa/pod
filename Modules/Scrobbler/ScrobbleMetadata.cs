using System.Text.RegularExpressions;
using AgyPet.Modules.Music;

namespace AgyPet.Modules.Scrobbler;

// Per-app cleanup before a song is identified and sent (plan §5.3). Apps other than browsers are sent as
// they report themselves; browsers (and apps with hashed AUMIDs, often PWAs or Firefox) get light YouTube rules.
public static class ScrobbleMetadata
{
    // Browser AUMIDs (kept apart from MediaAppMatch's list, which belongs to the Music module).
    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    { "Chrome", "MSEdge", "Brave", "Firefox", "Opera", "Vivaldi", "Zen", "Arc" };

    private static readonly string[] Separators = { " - ", " – ", " — " };

    // A trailing "(Official Video)", "[Lyrics]", "(Visualizer)", "(HD)"… on a YouTube title.
    private static readonly Regex VideoTag = new(
        @"\s*[\(\[]\s*(?:official\s+)?(?:(?:music|lyrics?|audio|hd|4k)\s+)?(?:video|audio|visuali[sz]er|lyrics?|mv|m/v|hd|hq|4k)\s*[\)\]]\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // The cleaned song, or null when it can't be scrobbled (no title or artist, or text cut at MediaText's cap).
    public static ScrobbleSong? Clean(string appId, MediaTrack track)
    {
        string title = track.Title.Trim(), artist = track.Artist.Trim(), album = track.Album.Trim();
        if (Truncated(title) || Truncated(artist) || Truncated(album)) return null;
        if (IsBrowser(appId))
        {
            if (CleanBrowser(artist, title, album) is not { } cleaned) return null;
            (artist, title) = cleaned;
        }
        if (title.Length == 0 || artist.Length == 0) return null;
        return new ScrobbleSong(artist, title, album);
    }

    public static bool IsBrowser(string appId)
    {
        string name = appId.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? appId[..^4] : appId;
        // Firefox-family browsers and some PWAs register a hash of the install path instead of a name.
        return Browsers.Contains(name) || name.Length >= 12 && name.All(Uri.IsHexDigit);
    }

    // Null: a video that can't be told apart from a song (no album, no "Artist - Song" title), so it's skipped.
    private static (string Artist, string Title)? CleanBrowser(string artist, string title, string album)
    {
        // YouTube Music's auto-generated channels: "Artist - Topic" with the plain song title.
        if (artist.EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase)) return (artist[..^8].Trim(), StripTags(title));
        title = StripTags(title);
        // YouTube Music and other music sites report an album, so a " - " in their titles ("Song - Remastered")
        // is kept. A YouTube video reports the channel as the artist and no album: only an "Artist - Song"
        // title says what the song is.
        if (album.Length > 0) return (artist, title);
        foreach (var separator in Separators)
        {
            int at = title.IndexOf(separator, StringComparison.Ordinal);
            if (at <= 0) continue;
            string left = title[..at].Trim(), right = StripTags(title[(at + separator.Length)..].Trim());
            if (left.Length > 0 && right.Length > 0) return (left, right);
        }
        return null;
    }

    private static string StripTags(string title)
    {
        string previous;
        do { previous = title; title = VideoTag.Replace(title, "").Trim(); } while (title != previous && title.Length > 0);
        return title.Length > 0 ? title : previous;
    }

    private static bool Truncated(string text) => text.Length >= MediaText.MaxLength - 1 && text.EndsWith('…');
}
