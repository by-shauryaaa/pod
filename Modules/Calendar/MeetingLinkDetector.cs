using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace AgyPet.Modules.Calendar;

// Finds a joinable meeting link. Only allowlisted providers are accepted, matched on a
// dot boundary, without user-info, and always launched over https.
public static class MeetingLinkDetector
{
    private static readonly (string Domain, MeetingProvider Provider)[] Allowlist =
    {
        ("meet.google.com", MeetingProvider.GoogleMeet),
        ("zoom.us", MeetingProvider.Zoom),
        ("teams.microsoft.com", MeetingProvider.Teams),
        ("teams.live.com", MeetingProvider.Teams),
        ("webex.com", MeetingProvider.Webex)
    };

    private static readonly Regex UrlPattern = new(@"https?://[^\s<>""'\)\]]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private const int MaxLength = 2048;

    // Candidate order: conference entry points, Meet link, location, then description URLs.
    public static MeetingLink? Detect(IEnumerable<string?> conferenceUris, string? hangoutLink, string? location, string? description)
    {
        foreach (var candidate in conferenceUris.Append(hangoutLink))
        {
            if (TryValidate(candidate, out var link)) return link;
        }
        foreach (var text in new[] { location, description })
        {
            if (string.IsNullOrEmpty(text)) continue;
            foreach (Match m in UrlPattern.Matches(WebUtility.HtmlDecode(text)))
            {
                if (TryValidate(m.Value, out var link)) return link;
            }
        }
        return null;
    }

    public static bool TryValidate(string? raw, out MeetingLink link) => TryValidate(raw, out link, allowUnwrap: true);

    private static bool TryValidate(string? raw, out MeetingLink link, bool allowUnwrap)
    {
        link = null!;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string trimmed = raw.Trim().TrimEnd('.', ',', ';', ':', '!', '?');
        if (trimmed.Length > MaxLength) return false;
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) return false;
        if (!string.IsNullOrEmpty(uri.UserInfo)) return false;

        string host;
        try { host = uri.IdnHost.ToLowerInvariant(); }
        catch (UriFormatException) { return false; }

        // Outlook Safe Links: unwrap once, and only to an allowlisted host.
        if (allowUnwrap && host.EndsWith(".safelinks.protection.outlook.com", StringComparison.Ordinal))
        {
            string? inner = GetQueryParameter(uri, "url");
            return inner != null && TryValidate(inner, out link, allowUnwrap: false);
        }

        foreach (var (domain, provider) in Allowlist)
        {
            if (host == domain || host.EndsWith("." + domain, StringComparison.Ordinal))
            {
                var builder = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 };
                link = new MeetingLink { Uri = builder.Uri, Provider = provider };
                return true;
            }
        }
        return false;
    }

    // Event pages open only on Google Calendar hosts.
    public static Uri? ValidateEventPage(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > MaxLength) return null;
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo)) return null;
        string host = uri.IdnHost.ToLowerInvariant();
        return host is "calendar.google.com" or "www.google.com" ? uri : null;
    }

    private static string? GetQueryParameter(Uri uri, string name)
    {
        foreach (var part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            if (string.Equals(Uri.UnescapeDataString(part[..eq]), name, StringComparison.OrdinalIgnoreCase))
                return Uri.UnescapeDataString(part[(eq + 1)..]);
        }
        return null;
    }
}

// Converts untrusted event text to plain, safe display text. HTML is never rendered.
public static class EventText
{
    private static readonly Regex BlockTags = new(@"<\s*(br|/p|/div|/li|/h[1-6]|/tr)\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Tags = new(@"<[^>]*>", RegexOptions.Compiled);
    private static readonly Regex Spaces = new(@"[ \t\f\v]+", RegexOptions.Compiled);
    private static readonly Regex BlankLines = new(@"\n{2,}", RegexOptions.Compiled);
    private static readonly Regex GoogleConferenceBlock = new(@"-::~:~::~[\s\S]*::-", RegexOptions.Compiled);
    private static readonly Regex TeamsBlock = new(@"_{20,}[\s\S]*_{20,}", RegexOptions.Compiled);

    public static string? Clean(string? raw, int maxLength, bool singleLine = false, bool dropConferenceBoilerplate = false)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string text = raw.Replace("\r\n", "\n").Replace('\r', '\n');
        text = BlockTags.Replace(text, "\n");
        text = Tags.Replace(text, "");
        text = WebUtility.HtmlDecode(text);
        if (dropConferenceBoilerplate)
        {
            text = GoogleConferenceBlock.Replace(text, "");
            text = TeamsBlock.Replace(text, "");
        }

        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (IsBidiControl(c)) continue;
            if (c == '\n') { sb.Append(singleLine ? ' ' : '\n'); continue; }
            if (char.IsControl(c) || char.IsWhiteSpace(c)) { sb.Append(' '); continue; }
            sb.Append(c);
        }

        text = Spaces.Replace(sb.ToString(), " ");
        text = string.Join("\n", text.Split('\n').Select(l => l.Trim()));
        // The card's description box is four lines tall: no blank lines.
        text = BlankLines.Replace(text, "\n").Trim();
        if (text.Length == 0) return null;
        if (text.Length > maxLength) text = text[..maxLength].TrimEnd() + "…";
        return text;
    }

    private static bool IsBidiControl(char c) =>
        c is '‎' or '‏' or '؜' or (>= '‪' and <= '‮') or (>= '⁦' and <= '⁩');
}
