using System;
using System.Diagnostics.CodeAnalysis;

namespace AgyPet.Modules.CaptivePortal;

public static class PortalUrlRules
{
    public const string ProbeUrl = "http://www.msftconnecttest.com/connecttest.txt";
    public const string FallbackUrl = "http://www.msftconnecttest.com/redirect";
    public static readonly Uri ProbeUri = new(ProbeUrl);
    public static readonly Uri FallbackUri = new(FallbackUrl);

    public const int MaxUrlLength = 2048;

    public static bool TrySanitize(string? rawUrl, Uri baseUri, [NotNullWhen(true)] out Uri? cleanUri)
    {
        cleanUri = null;
        if (string.IsNullOrWhiteSpace(rawUrl)) return false;

        if (!Uri.TryCreate(baseUri, rawUrl.Trim(), out var resolved) || !resolved.IsAbsoluteUri)
        {
            return false;
        }

        // Scheme must be plain http or https
        if (resolved.Scheme != Uri.UriSchemeHttp && resolved.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        // Reject UNC paths
        if (resolved.IsUnc)
        {
            return false;
        }

        // Reject user-info (e.g. user:pass@host)
        if (!string.IsNullOrEmpty(resolved.UserInfo))
        {
            return false;
        }

        // Length limit
        if (resolved.AbsoluteUri.Length > MaxUrlLength)
        {
            return false;
        }

        cleanUri = resolved;
        return true;
    }

    public static string GetDisplayHost(Uri uri)
    {
        if (string.Equals(uri.AbsoluteUri, FallbackUrl, StringComparison.OrdinalIgnoreCase) ||
            (string.Equals(uri.Host, "www.msftconnecttest.com", StringComparison.OrdinalIgnoreCase) &&
             string.Equals(uri.AbsolutePath, "/redirect", StringComparison.OrdinalIgnoreCase)))
        {
            return "Windows sign-in page";
        }

        string host = uri.IdnHost;
        bool isAscii = true;
        foreach (char c in host)
        {
            if (c > 127)
            {
                isAscii = false;
                break;
            }
        }

        return isAscii ? host : uri.DnsSafeHost;
    }
}
