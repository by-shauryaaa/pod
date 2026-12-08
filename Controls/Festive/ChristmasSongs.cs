using System;
using System.Linq;
using System.Text;
using AgyPet.Modules.Music;

namespace AgyPet.Controls.Festive;

// Whether a track is a Christmas song, from its title and album. Words that only appear in Christmas songs, plus the
// famous titles that have none ("Fairytale of New York"). Left out: bells, snow, winter, joy and holly on their own,
// which would light up for AC/DC, the Chili Peppers and Buddy Holly.
public static class ChristmasSongs
{
    private static readonly string[] Words =
    {
        "christmas", "xmas", "santa", "jingle", "rudolph", "noel", "navidad", "yuletide", "mistletoe", "sleigh", "reindeer",
        "frosty", "bethlehem", "kringle", "yule", "christmastime", "weihnachten", "weihnacht", "natale", "natal"
    };

    private static readonly string[] Phrases =
    {
        "let it snow", "silent night", "o holy night", "oh holy night", "winter wonderland", "carol of the bells",
        "fairytale of new york", "deck the halls", "deck the hall", "joy to the world", "little drummer boy",
        "feliz navidad", "silver bells", "away in a manger", "the first nowell", "first noel", "hark the herald",
        "o come all ye faithful", "oh come all ye faithful", "we three kings", "chestnuts roasting", "holly jolly", "holly and the ivy", "baby it s cold outside",
        "i ll be home for", "walking in the air", "stay another day", "twelve days of", "12 days of", "last xmas", "do they know it s",
        "it s the most wonderful time of the year", "it s beginning to look a lot like", "have yourself a merry", "god rest ye merry",
        "good king wenceslas", "ding dong merrily", "stop the cavalry", "nutcracker", "snowman", "o tannenbaum"
    };

    public static bool Matches(MediaTrack track) => Matches(track.Title, track.Album);

    public static bool Matches(string title, string album) => Hit(title) || Hit(album);

    private static bool Hit(string text)
    {
        string norm = " " + Normalize(text) + " ";
        return norm.Length > 2 && (Words.Any(w => norm.Contains(" " + w + " ")) || Phrases.Any(p => norm.Contains(" " + p + " ")));
    }

    // Lower case without accents, every run of punctuation a space: "Noël!" becomes "noel", "It's" becomes "it s".
    private static string Normalize(string text)
    {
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
