using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AgyPet.Modules.Calendar.Google;

public enum AuthError
{
    None,
    Cancelled,
    TimedOut,
    AccessDenied,
    BlockedByAdmin,
    ScopeMissing,
    InvalidClient,
    ReconnectNeeded,
    Network,
    Unexpected
}

public sealed class TokenSet
{
    public string AccessToken { get; init; } = "";
    public string? RefreshToken { get; init; }
    public DateTimeOffset ExpiresUtc { get; init; }
    public string GrantedScopes { get; init; } = "";

    public override string ToString() => "TokenSet(redacted)";
}

public sealed record AuthResult(AuthError Error, TokenSet? Tokens)
{
    public bool Success => Error == AuthError.None && Tokens != null;
}

// OAuth 2.0 for installed apps: system browser + loopback redirect + PKCE (RFC 8252).
// Never logs or surfaces tokens, codes or Google's raw error text.
public sealed class GoogleAuthService
{
    public const string AuthEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    public const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    public const string RevokeEndpoint = "https://oauth2.googleapis.com/revoke";
    public const string CalendarListScope = "https://www.googleapis.com/auth/calendar.calendarlist.readonly";
    public const string EventsScope = "https://www.googleapis.com/auth/calendar.events.readonly";
    public const string CalendarReadonlyScope = "https://www.googleapis.com/auth/calendar.readonly";

    public static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(5);

    private readonly HttpClient _http;
    private readonly Func<DateTimeOffset> _now;

    public GoogleAuthService(HttpClient http, Func<DateTimeOffset>? now = null)
    {
        _http = http;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    public static bool HasRequiredScopes(string granted)
    {
        var scopes = granted.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        return scopes.Contains(CalendarReadonlyScope) || (scopes.Contains(CalendarListScope) && scopes.Contains(EventsScope));
    }

    public async Task<AuthResult> SignInAsync(OAuthClient client, Action<Uri> openBrowser, CancellationToken cancel,
        string scopes = CalendarListScope + " " + EventsScope)
    {
        string verifier = Base64Url(RandomNumberGenerator.GetBytes(48));
        string challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        string state = Base64Url(RandomNumberGenerator.GetBytes(24));

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            string redirect = $"http://127.0.0.1:{port}";
            var query = new Dictionary<string, string>
            {
                ["client_id"] = client.ClientId,
                ["redirect_uri"] = redirect,
                ["response_type"] = "code",
                ["scope"] = scopes,
                ["code_challenge"] = challenge,
                ["code_challenge_method"] = "S256",
                ["state"] = state,
                ["access_type"] = "offline",
                ["prompt"] = "consent"
            };
            openBrowser(new Uri(AuthEndpoint + "?" + Encode(query)));

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(SignInTimeout);
            Dictionary<string, string> response;
            try
            {
                response = await WaitForRedirectAsync(listener, state, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return new AuthResult(cancel.IsCancellationRequested ? AuthError.Cancelled : AuthError.TimedOut, null);
            }

            if (response.TryGetValue("error", out var error))
            {
                return new AuthResult(error switch
                {
                    "access_denied" => AuthError.AccessDenied,
                    "admin_policy_enforced" or "org_internal" => AuthError.BlockedByAdmin,
                    "invalid_client" or "unauthorized_client" => AuthError.InvalidClient,
                    _ => AuthError.Unexpected
                }, null);
            }

            var form = new Dictionary<string, string>
            {
                ["code"] = response["code"],
                ["client_id"] = client.ClientId,
                ["client_secret"] = client.ClientSecret,
                ["redirect_uri"] = redirect,
                ["grant_type"] = "authorization_code",
                ["code_verifier"] = verifier
            };
            var result = await PostTokenAsync(form, cancel).ConfigureAwait(false);
            if (!result.Success) return result;
            if (string.IsNullOrEmpty(result.Tokens!.RefreshToken)) return new AuthResult(AuthError.Unexpected, null);
            if (!HasRequiredScopes(result.Tokens.GrantedScopes)) return new AuthResult(AuthError.ScopeMissing, null);
            return result;
        }
        finally
        {
            listener.Stop();
        }
    }

    public Task<AuthResult> RefreshAsync(OAuthClient client, string refreshToken, CancellationToken cancel) =>
        PostTokenAsync(new Dictionary<string, string>
        {
            ["client_id"] = client.ClientId,
            ["client_secret"] = client.ClientSecret,
            ["refresh_token"] = refreshToken,
            ["grant_type"] = "refresh_token"
        }, cancel, refreshToken);

    public async Task RevokeAsync(string token, CancellationToken cancel)
    {
        try
        {
            using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token });
            using var response = await _http.PostAsync(RevokeEndpoint, content, cancel).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            // Best effort: the token is deleted locally regardless.
        }
    }

    private async Task<AuthResult> PostTokenAsync(Dictionary<string, string> form, CancellationToken cancel, string? existingRefresh = null)
    {
        try
        {
            using var content = new FormUrlEncodedContent(form);
            using var response = await _http.PostAsync(TokenEndpoint, content, cancel).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (!response.IsSuccessStatusCode)
            {
                return new AuthResult(GoogleEventMapper.Str(root, "error") switch
                {
                    "invalid_grant" => AuthError.ReconnectNeeded,
                    "invalid_client" or "unauthorized_client" => AuthError.InvalidClient,
                    "admin_policy_enforced" or "org_internal" => AuthError.BlockedByAdmin,
                    _ => AuthError.Unexpected
                }, null);
            }
            string? access = GoogleEventMapper.Str(root, "access_token");
            if (string.IsNullOrEmpty(access)) return new AuthResult(AuthError.Unexpected, null);
            int expiresIn = root.TryGetProperty("expires_in", out var exp) && exp.TryGetInt32(out var seconds) ? seconds : 3600;
            return new AuthResult(AuthError.None, new TokenSet
            {
                AccessToken = access,
                RefreshToken = GoogleEventMapper.Str(root, "refresh_token") ?? existingRefresh,
                ExpiresUtc = _now() + TimeSpan.FromSeconds(expiresIn),
                GrantedScopes = GoogleEventMapper.Str(root, "scope") ?? ""
            });
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new AuthResult(cancel.IsCancellationRequested ? AuthError.Cancelled : AuthError.Network, null);
        }
        catch (JsonException)
        {
            return new AuthResult(AuthError.Unexpected, null);
        }
    }

    // Accepts loopback connections until one carries this sign-in's state; others get a 404.
    private static async Task<Dictionary<string, string>> WaitForRedirectAsync(TcpListener listener, string state, CancellationToken cancel)
    {
        while (true)
        {
            using var client = await listener.AcceptTcpClientAsync(cancel).ConfigureAwait(false);
            using var stream = client.GetStream();
            using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            readTimeout.CancelAfter(TimeSpan.FromSeconds(10));

            string? target;
            try { target = await ReadRequestTargetAsync(stream, readTimeout.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { continue; }
            catch (IOException) { continue; }

            var query = target == null ? null : ParseQuery(target);
            bool ours = query != null && query.TryGetValue("state", out var s) && CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(s), Encoding.ASCII.GetBytes(state));
            if (!ours || (!query!.ContainsKey("code") && !query.ContainsKey("error")))
            {
                await WriteResponseAsync(stream, 404, "Not found", cancel).ConfigureAwait(false);
                continue;
            }

            bool ok = query.ContainsKey("code");
            await WriteResponseAsync(stream, 200, ok
                ? "agPod is connected to Google Calendar. You can close this tab."
                : "Google sign-in didn't complete. You can close this tab and return to agPod.", cancel).ConfigureAwait(false);
            return query;
        }
    }

    private static async Task<string?> ReadRequestTargetAsync(NetworkStream stream, CancellationToken cancel)
    {
        var buffer = new byte[8192];
        int total = 0;
        while (total < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(total), cancel).ConfigureAwait(false);
            if (read == 0) break;
            total += read;
            if (Encoding.ASCII.GetString(buffer, 0, total).Contains("\r\n\r\n")) break;
        }
        string head = Encoding.ASCII.GetString(buffer, 0, total);
        int lineEnd = head.IndexOf("\r\n", StringComparison.Ordinal);
        string firstLine = lineEnd >= 0 ? head[..lineEnd] : head;
        var parts = firstLine.Split(' ');
        return parts.Length >= 2 && parts[0] == "GET" ? parts[1] : null;
    }

    private static Dictionary<string, string>? ParseQuery(string target)
    {
        int q = target.IndexOf('?');
        string path = q >= 0 ? target[..q] : target;
        if (path != "/") return null;
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (q < 0) return result;
        foreach (var pair in target[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            string key = Uri.UnescapeDataString((eq >= 0 ? pair[..eq] : pair).Replace('+', ' '));
            string value = eq >= 0 ? Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' ')) : "";
            result[key] = value;
        }
        return result;
    }

    private static async Task WriteResponseAsync(NetworkStream stream, int status, string message, CancellationToken cancel)
    {
        string html = "<!doctype html><html><head><meta charset=\"utf-8\"><title>agPod</title></head>" +
            "<body style=\"font-family:Segoe UI,sans-serif;margin:48px;color:#1f1f1f\"><p>" +
            WebUtility.HtmlEncode(message) + "</p></body></html>";
        byte[] body = Encoding.UTF8.GetBytes(html);
        string reason = status == 200 ? "OK" : "Not Found";
        string header = $"HTTP/1.1 {status} {reason}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\n" +
            "Cache-Control: no-store\r\nConnection: close\r\n\r\n";
        try
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes(header), cancel).ConfigureAwait(false);
            await stream.WriteAsync(body, cancel).ConfigureAwait(false);
        }
        catch (IOException) { }
    }

    private static string Encode(Dictionary<string, string> values) =>
        string.Join("&", values.Select(kv => Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
