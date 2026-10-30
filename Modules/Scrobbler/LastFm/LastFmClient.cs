using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AgyPet.Modules.Scrobbler.LastFm;

public enum ScrobbleResult { Accepted, Ignored, Transient, ReconnectNeeded, BadKey, BadRequest }

// IgnoredReason is a fixed user-facing phrase, never Last.fm's own text.
public sealed record ScrobbleOutcome(ScrobbleResult Result, string? IgnoredReason = null);

// A reply from the API: Error is Last.fm's error code, 0 for success, or NetworkError when there was no usable answer.
public sealed record LastFmReply(int Error, JsonElement Body)
{
    public const int NetworkError = -1;
    public bool Ok => Error == 0;
}

// Last.fm API 2.0 over HTTPS: signed form POSTs, JSON replies. Never logs request bodies, keys or Last.fm's messages.
public sealed class LastFmClient
{
    public const string Endpoint = "https://ws.audioscrobbler.com/2.0/";

    // Last.fm asks clients to identify themselves with a User-Agent.
    public static readonly HttpClient SharedHttp = CreateHttp();

    private readonly HttpClient _http;

    public LastFmClient(HttpClient? http = null) => _http = http ?? SharedHttp;

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var version = typeof(LastFmClient).Assembly.GetName().Version;
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"agPod/{version?.ToString(3) ?? "1.0.0"}");
        return http;
    }

    // api_sig: every parameter except format and callback, sorted by name, as name + value, then the secret; MD5, lower-case hex.
    public static string Sign(IEnumerable<KeyValuePair<string, string>> parameters, string secret)
    {
        var text = new StringBuilder();
        foreach (var (name, value) in parameters.Where(p => p.Key is not ("format" or "callback")).OrderBy(p => p.Key, StringComparer.Ordinal))
            text.Append(name).Append(value);
        text.Append(secret);
        return Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    // Signs and posts one method call. Network failures, timeouts and non-JSON replies become NetworkError;
    // only the caller's own cancellation throws.
    public async Task<LastFmReply> CallAsync(string method, LastFmApp app, IDictionary<string, string> parameters, CancellationToken cancel)
    {
        var all = new Dictionary<string, string>(parameters, StringComparer.Ordinal) { ["method"] = method, ["api_key"] = app.ApiKey };
        all["api_sig"] = Sign(all, app.Secret);
        all["format"] = "json";
        try
        {
            using var response = await _http.PostAsync(Endpoint, new FormUrlEncodedContent(all), cancel).ConfigureAwait(false);
            string text = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement.Clone();
            if (root.ValueKind != JsonValueKind.Object) return new(LastFmReply.NetworkError, default);
            if (root.TryGetProperty("error", out var error))
                return new(error.ValueKind == JsonValueKind.Number && error.TryGetInt32(out int code) ? code : LastFmReply.NetworkError, root);
            return new(response.IsSuccessStatusCode ? 0 : LastFmReply.NetworkError, root);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or System.IO.IOException)
        {
            return new(LastFmReply.NetworkError, default);
        }
    }

    public async Task<ScrobbleOutcome> ScrobbleAsync(LastFmApp app, LastFmSession session, ScrobbleRequest request, CancellationToken cancel)
    {
        // Indexed names keep batching possible later (up to 50 per call).
        var parameters = new Dictionary<string, string>
        {
            ["sk"] = session.Key,
            ["artist[0]"] = request.Artist,
            ["track[0]"] = request.Title,
            ["timestamp[0]"] = request.Timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        if (request.Album.Length > 0) parameters["album[0]"] = request.Album;
        if (request.Duration is { } duration) parameters["duration[0]"] = ((int)duration.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var reply = await CallAsync("track.scrobble", app, parameters, cancel).ConfigureAwait(false);
        return reply.Ok ? ParseScrobbles(reply.Body) : new(Classify(reply.Error));
    }

    // Plan §3.4: what each error means for a scrobble.
    public static ScrobbleResult Classify(int error) => error switch
    {
        4 or 9 => ScrobbleResult.ReconnectNeeded,           // authentication failed, invalid session key
        10 or 13 or 26 => ScrobbleResult.BadKey,            // invalid API key, invalid signature (wrong secret), suspended key
        LastFmReply.NetworkError or 8 or 11 or 16 or 29 => ScrobbleResult.Transient, // operation failed, offline, temporary, rate limit
        _ => ScrobbleResult.BadRequest
    };

    private static ScrobbleOutcome ParseScrobbles(JsonElement body)
    {
        if (!body.TryGetProperty("scrobbles", out var scrobbles) || scrobbles.ValueKind != JsonValueKind.Object) return new(ScrobbleResult.Transient);
        int accepted = 0, ignored = 0;
        if (scrobbles.TryGetProperty("@attr", out var attr))
        {
            accepted = Int(attr, "accepted");
            ignored = Int(attr, "ignored");
        }
        if (accepted > 0) return new(ScrobbleResult.Accepted);
        if (ignored == 0) return new(ScrobbleResult.Transient);
        int code = 0;
        if (scrobbles.TryGetProperty("scrobble", out var scrobble))
        {
            if (scrobble.ValueKind == JsonValueKind.Array && scrobble.GetArrayLength() > 0) scrobble = scrobble[0];
            if (scrobble.ValueKind == JsonValueKind.Object && scrobble.TryGetProperty("ignoredMessage", out var message)) code = Int(message, "code");
        }
        return new(ScrobbleResult.Ignored, code switch
        {
            1 => "Last.fm ignores this artist",
            2 => "Last.fm ignores this track",
            3 => "the start time is too old",
            4 => "the start time is in the future",
            5 => "the daily scrobble limit was reached",
            _ => "Last.fm didn't say why"
        });
    }

    // Last.fm sends numbers both as numbers and as strings.
    internal static int Int(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)) return number;
        return value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out number) ? number : 0;
    }

    internal static string? Str(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
