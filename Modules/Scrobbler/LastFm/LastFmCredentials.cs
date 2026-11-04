using System.Text.Json;
using AgyPet.Security;

namespace AgyPet.Modules.Scrobbler.LastFm;

// The user's own Last.fm API account (last.fm/api/account/create). agPod ships none.
public sealed class LastFmApp
{
    public string ApiKey { get; init; } = "";
    public string Secret { get; init; } = "";

    public override string ToString() => "LastFmApp(redacted)";
}

// What auth.getSession returns once the user approved Pod. The key doesn't expire.
public sealed class LastFmSession
{
    public string Key { get; init; } = "";
    public string Username { get; init; } = "";

    public override string ToString() => "LastFmSession(redacted)";
}

// Both live in Windows Credential Manager; config.json holds no Last.fm secrets.
public static class LastFmCredentials
{
    public const string AppTarget = "agPod/lastfm-api";
    public const string SessionTarget = "agPod/lastfm-session";

    // Validates pasted values; returns an error message, or null when valid.
    public static string? Validate(string? apiKey, string? secret)
    {
        apiKey = apiKey?.Trim();
        secret = secret?.Trim();
        if (string.IsNullOrEmpty(apiKey)) return "Enter the API key.";
        if (!IsKey(apiKey)) return "The API key should be 32 characters, using only 0–9 and a–f.";
        if (string.IsNullOrEmpty(secret)) return "Enter the shared secret.";
        if (!IsKey(secret)) return "The shared secret should be 32 characters, using only 0–9 and a–f.";
        if (string.Equals(apiKey, secret, StringComparison.OrdinalIgnoreCase))
            return "The API key and the shared secret are the same. Copy the shared secret from its own row.";
        return null;
    }

    public static LastFmApp? LoadApp(ISecretStore store)
    {
        var values = Read(store, AppTarget, "key", "secret");
        return values != null && Validate(values[0], values[1]) == null ? new LastFmApp { ApiKey = values[0], Secret = values[1] } : null;
    }

    public static void SaveApp(ISecretStore store, LastFmApp app) =>
        store.Write(AppTarget, JsonSerializer.Serialize(new { key = app.ApiKey.Trim(), secret = app.Secret.Trim() }));

    public static LastFmSession? LoadSession(ISecretStore store)
    {
        var values = Read(store, SessionTarget, "key", "name");
        return values != null && values[0].Length > 0 ? new LastFmSession { Key = values[0], Username = values[1] } : null;
    }

    public static void SaveSession(ISecretStore store, LastFmSession session) =>
        store.Write(SessionTarget, JsonSerializer.Serialize(new { key = session.Key, name = session.Username }));

    public static void DeleteSession(ISecretStore store) => store.Delete(SessionTarget);

    // Disconnect with "forget my key too", and uninstall cleanup.
    public static void DeleteAll(ISecretStore store)
    {
        store.Delete(SessionTarget);
        store.Delete(AppTarget);
    }

    private static bool IsKey(string value) => value.Length == 32 && value.All(Uri.IsHexDigit);

    private static string[]? Read(ISecretStore store, string target, params string[] names)
    {
        string? json = store.Read(target);
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            return names.Select(n => doc.RootElement.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "").ToArray();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
