using System;
using System.Linq;
using System.Text.Json;
using AgyPet.Security;

namespace AgyPet.Modules.Calendar.Google;

// The user's own Desktop OAuth client from their Google Cloud project. agPod ships none.
public sealed class OAuthClient
{
    public string ClientId { get; init; } = "";
    public string ClientSecret { get; init; } = "";

    public override string ToString() => "OAuthClient(redacted)";
}

public static class OAuthClientStore
{
    public const string Target = "agPod/google-client";

    // Validates pasted values; returns an error message, or null when valid.
    public static string? Validate(string? clientId, string? clientSecret)
    {
        clientId = clientId?.Trim();
        clientSecret = clientSecret?.Trim();
        if (string.IsNullOrEmpty(clientId)) return "Enter the client ID.";
        if (clientId.Any(char.IsWhiteSpace) || !clientId.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal))
            return "The client ID should end with .apps.googleusercontent.com.";
        if (string.IsNullOrEmpty(clientSecret)) return "Enter the client secret.";
        if (clientSecret.Any(char.IsWhiteSpace)) return "The client secret can't contain spaces.";
        return null;
    }

    // Parses the client_secret_*.json file downloaded from Google Cloud Console.
    public static bool TryParseJson(string json, out OAuthClient? client, out string error)
    {
        client = null;
        error = "";
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "That file isn't a Google OAuth client file.";
                return false;
            }
            if (root.TryGetProperty("web", out _))
            {
                error = "This is a \"Web application\" client. Create a \"Desktop app\" client instead (step 4).";
                return false;
            }
            if (!root.TryGetProperty("installed", out var installed))
            {
                error = "That file isn't a Google OAuth client file.";
                return false;
            }
            string? id = GoogleEventMapper.Str(installed, "client_id");
            string? secret = GoogleEventMapper.Str(installed, "client_secret");
            string? problem = Validate(id, secret);
            if (problem != null)
            {
                error = problem;
                return false;
            }
            client = new OAuthClient { ClientId = id!.Trim(), ClientSecret = secret!.Trim() };
            return true;
        }
        catch (JsonException)
        {
            error = "That file isn't a Google OAuth client file.";
            return false;
        }
    }

    public static OAuthClient? Load(ISecretStore store)
    {
        string? json = store.Read(Target);
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            string? id = GoogleEventMapper.Str(doc.RootElement, "id");
            string? secret = GoogleEventMapper.Str(doc.RootElement, "secret");
            return Validate(id, secret) == null ? new OAuthClient { ClientId = id!, ClientSecret = secret! } : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static void Save(ISecretStore store, OAuthClient client) =>
        store.Write(Target, JsonSerializer.Serialize(new { id = client.ClientId, secret = client.ClientSecret }));

    public static void Delete(ISecretStore store) => store.Delete(Target);
}
