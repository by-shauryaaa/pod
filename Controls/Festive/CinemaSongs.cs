using System;
using System.Linq;
using System.Text;
using AgyPet.Modules.Music;

namespace AgyPet.Controls.Festive;

public enum CinemaTheme { None, Christmas, Doomsday, Dune }

// Matches Music module tracks (Title, Artist, Album) to Dune or Avengers: Doomsday.
public static class CinemaSongs
{
    private static readonly string[] DuneWords =
    {
        "dune", "arrakis", "arrakeen", "atreides", "harkonnen", "fremen", "melange",
        "sietch", "caladan", "ornithopter", "fedaykin", "shai", "muad"
    };

    private static readonly string[] DunePhrases =
    {
        "shai hulud", "bene gesserit", "gom jabbar", "dream of arrakis", "paul s dream",
        "herald of the change", "water of life", "harvester attack", "worm ride",
        "lisan al gaib", "muad dib", "kwisatz haderach", "desert chant", "only i will remain",
        "leaving caladan", "southern messiah", "leaving arrakis", "dune messiah"
    };

    private static readonly string[] DuneContextWords = { "dune", "zimmer", "arrakis" };
    private static readonly string[] DuneContextTitles = { "kiss the ring", "worm army", "the emperor", "spice" };

    private static readonly string[] DoomsdayWords =
    {
        "doomsday", "latveria", "latverian", "incursion"
    };

    private static readonly string[] DoomsdayPhrases =
    {
        "doctor doom", "dr doom", "victor von doom", "avengers doomsday",
        "we are avengers", "tree of stories", "the coming kingdom",
        "detonator to society", "old guard new recruits", "apprehensive journey"
    };

    private static readonly string[] DoomsdayContextWords = { "doomsday", "avengers", "silvestri", "sienna spiro", "marvel" };
    private static readonly string[] DoomsdayContextTitles = { "the end of the world" };

    public static bool MatchesDune(MediaTrack track) => MatchesDune(track.Title, track.Artist, track.Album);
    public static bool MatchesDoomsday(MediaTrack track) => MatchesDoomsday(track.Title, track.Artist, track.Album);

    public static bool MatchesDune(string title, string artist, string album)
    {
        string nt = Pad(title), na = Pad(artist), nl = Pad(album);
        if (Hit(nt, DuneWords, DunePhrases) || Hit(na, DuneWords, DunePhrases) || Hit(nl, DuneWords, DunePhrases))
            return true;
        bool hasContext = ContainsAny(nt + na + nl, DuneContextWords);
        return hasContext && ContainsAny(nt, DuneContextTitles);
    }

    public static bool MatchesDoomsday(string title, string artist, string album)
    {
        string nt = Pad(title), na = Pad(artist), nl = Pad(album);
        if (Hit(nt, DoomsdayWords, DoomsdayPhrases) || Hit(na, DoomsdayWords, DoomsdayPhrases) || Hit(nl, DoomsdayWords, DoomsdayPhrases))
            return true;
        bool hasContext = ContainsAny(na + nl, DoomsdayContextWords);
        return hasContext && ContainsAny(nt, DoomsdayContextTitles);
    }

    private static bool Hit(string padded, string[] words, string[] phrases) =>
        padded.Length > 2 && (words.Any(w => padded.Contains(" " + w + " ")) || phrases.Any(p => padded.Contains(" " + p + " ")));

    private static bool ContainsAny(string padded, string[] terms) =>
        padded.Length > 2 && terms.Any(t => padded.Contains(" " + t + " "));

    private static string Pad(string text) => " " + Normalize(text) + " ";

    private static string Normalize(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder();
        foreach (char c in text.Normalize(NormalizationForm.FormD))
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            else if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }
        return sb.ToString().Trim();
    }
}
