namespace AgyPet.Modules.Scrobbler.LastFm;

public enum LastFmAuthError { None, Cancelled, TimedOut, Expired, BadKey, BadSecret, Network, Unexpected }

public sealed record LastFmAuthResult(LastFmAuthError Error, LastFmSession? Session)
{
    public bool Success => Error == LastFmAuthError.None && Session != null;
}

// Last.fm's desktop flow: auth.getToken, the user approves on last.fm in the browser, then auth.getSession.
// No password ever reaches Pod.
public sealed class LastFmAuth
{
    public const string AuthPage = "https://www.last.fm/api/auth/";
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);
    // The token itself is valid for 60 minutes; Pod stops waiting sooner.
    public static readonly TimeSpan WaitLimit = TimeSpan.FromMinutes(5);

    private readonly LastFmClient _client;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public LastFmAuth(LastFmClient client, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _client = client;
        _delay = delay ?? Task.Delay;
    }

    // Only the public API key and the one-time token go in the URL.
    public static Uri AuthUrl(string apiKey, string token) =>
        new($"{AuthPage}?api_key={Uri.EscapeDataString(apiKey)}&token={Uri.EscapeDataString(token)}");

    public async Task<LastFmAuthResult> SignInAsync(LastFmApp app, Action<Uri> openBrowser, CancellationToken cancel)
    {
        try
        {
            // A signed call, so a wrong shared secret shows up here, before the browser opens.
            var reply = await _client.CallAsync("auth.getToken", app, new Dictionary<string, string>(), cancel).ConfigureAwait(false);
            if (!reply.Ok) return Fail(TokenError(reply.Error));
            string? token = LastFmClient.Str(reply.Body, "token");
            if (string.IsNullOrEmpty(token)) return Fail(LastFmAuthError.Unexpected);

            openBrowser(AuthUrl(app.ApiKey, token));

            for (var waited = TimeSpan.Zero; waited < WaitLimit; waited += PollInterval)
            {
                await _delay(PollInterval, cancel).ConfigureAwait(false);
                reply = await _client.CallAsync("auth.getSession", app, new Dictionary<string, string> { ["token"] = token }, cancel).ConfigureAwait(false);
                switch (reply.Error)
                {
                    case 0:
                        var session = reply.Body.TryGetProperty("session", out var s) ? s : default;
                        string? key = LastFmClient.Str(session, "key"), name = LastFmClient.Str(session, "name");
                        return string.IsNullOrEmpty(key) ? Fail(LastFmAuthError.Unexpected)
                            : new(LastFmAuthError.None, new LastFmSession { Key = key, Username = name ?? "" });
                    case 14: // not approved yet
                    case LastFmReply.NetworkError or 8 or 11 or 16 or 29: // keep waiting through a blip
                        continue;
                    case 4 or 15: // invalid or expired token
                        return Fail(LastFmAuthError.Expired);
                    default:
                        return Fail(TokenError(reply.Error));
                }
            }
            return Fail(LastFmAuthError.TimedOut);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return Fail(LastFmAuthError.Cancelled);
        }
    }

    // A user-facing sentence for each failure.
    public static string Describe(LastFmAuthError error) => error switch
    {
        LastFmAuthError.Cancelled => "Connecting was cancelled.",
        LastFmAuthError.TimedOut => "No approval arrived within 5 minutes. Try again.",
        LastFmAuthError.Expired => "The request expired. Try again.",
        LastFmAuthError.BadKey => "Last.fm doesn't accept this API key. Check it on last.fm/api/accounts.",
        LastFmAuthError.BadSecret => "The shared secret doesn't match this API key.",
        LastFmAuthError.Network => "Couldn't reach Last.fm. Check your connection and try again.",
        _ => "Something went wrong while connecting to Last.fm. Try again."
    };

    private static LastFmAuthError TokenError(int error) => error switch
    {
        10 or 26 => LastFmAuthError.BadKey,
        13 => LastFmAuthError.BadSecret,
        LastFmReply.NetworkError or 8 or 11 or 16 or 29 => LastFmAuthError.Network,
        _ => LastFmAuthError.Unexpected
    };

    private static LastFmAuthResult Fail(LastFmAuthError error) => new(error, null);
}
