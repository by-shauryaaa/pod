using System.Net.Http;
using System.Text.Json;
using AgyPet.Config;
using AgyPet.Modules.Calendar;

namespace AgyPet.Utils;

// Settings → About & updates. Reads {"version": "1.0.1", "url": "https://…"} from the agPod website and compares it
// with this build. It never downloads or installs anything: "Download" opens the page in the browser.
public static class UpdateCheck
{
    public static readonly string ManifestUrl = GoogleSetupGuide.HomepageUrl.TrimEnd('/') + "/version.json";
    public static readonly TimeSpan Daily = TimeSpan.FromDays(1);

    public enum Outcome { UpToDate, Available, Failed }
    public sealed record Result(Outcome Outcome, string? Version = null, string? Url = null, string? Problem = null);

    public static Version Current => typeof(UpdateCheck).Assembly.GetName().Version ?? new Version(1, 0, 0);

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    // Tests replace the fetch.
    public static Func<CancellationToken, Task<string>> Fetch { get; set; } = ct => Http.GetStringAsync(ManifestUrl, ct);

    public static async Task<Result> CheckAsync(CancellationToken ct = default)
    {
        Result result;
        try { result = Parse(await Fetch(ct), Current); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            result = new Result(Outcome.Failed, Problem: "Couldn't reach the agPod website.");
        }
        if (result.Outcome != Outcome.Failed)
            SettingsService.Instance.SetUpdateCheck(DateTime.UtcNow, result.Outcome == Outcome.Available ? result.Version : null,
                result.Outcome == Outcome.Available ? result.Url : null);
        Changed?.Invoke(null, result);
        return result;
    }

    public static event EventHandler<Result>? Changed;

    // Untrusted input: only a well-formed version and an https link are accepted.
    public static Result Parse(string json, Version current)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string? v = root.TryGetProperty("version", out var ve) && ve.ValueKind == JsonValueKind.String ? ve.GetString() : null;
            string? url = root.TryGetProperty("url", out var ue) && ue.ValueKind == JsonValueKind.String ? ue.GetString() : null;
            if (v == null || !Version.TryParse(v, out var latest)) return new Result(Outcome.Failed, Problem: "The update information wasn't readable.");
            if (Normalize(latest) <= Normalize(current)) return new Result(Outcome.UpToDate, v);
            bool safeUrl = Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
            return new Result(Outcome.Available, v, safeUrl ? uri!.ToString() : GoogleSetupGuide.HomepageUrl);
        }
        catch (JsonException) { return new Result(Outcome.Failed, Problem: "The update information wasn't readable."); }
    }

    // Once a day at most, only when "Check for updates automatically" is on.
    public static void RunDailyIfDue()
    {
        var c = SettingsService.Instance.CurrentConfig;
        if (!c.CheckForUpdates) return;
        if (c.LastUpdateCheckUtc is { } last && DateTime.UtcNow - last < Daily) return;
        _ = CheckAsync();
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
}
