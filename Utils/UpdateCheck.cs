using System.Net.Http;
using System.Text.Json;
using AgyPet.Config;
using AgyPet.Modules.Calendar;

namespace AgyPet.Utils;

// Settings → About & updates. Reads {"version": "1.0.1", "beta": false, "url": "https://…"} from the pod website and compares it
// with this build. It never downloads or installs anything: "Download" opens the page in the browser.
public static class UpdateCheck
{
    public static readonly string ManifestUrl = GoogleSetupGuide.HomepageUrl.TrimEnd('/') + "/version.json";
    public static readonly TimeSpan Daily = TimeSpan.FromDays(1);

    public enum Outcome { UpToDate, Available, Failed }
    public sealed record Result(Outcome Outcome, string? Version = null, string? Url = null, string? Problem = null);

    public static Version Current => typeof(UpdateCheck).Assembly.GetName().Version ?? new Version(1, 0, 0);
    public static bool IsBeta { get; } = System.Reflection.CustomAttributeExtensions
        .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(UpdateCheck).Assembly)?.InformationalVersion.Split('+')[0].Contains("-beta") == true;
    // "1.0.0 beta": what people see.
    public static string Label => Current.ToString(3) + (IsBeta ? BetaSuffix : "");
    private const string BetaSuffix = " beta";

    // The numbers stay plain in version.json so older builds can read them. The finished 1.0.0 is newer than its beta.
    private static bool IsNewer(Version latest, bool latestBeta, Version current, bool currentBeta)
    {
        int order = Normalize(latest).CompareTo(Normalize(current));
        return order > 0 || (order == 0 && currentBeta && !latestBeta);
    }

    // For the label the last check saved, which may be from before an update.
    public static bool IsNewer(string? label)
    {
        if (label == null) return false;
        bool beta = label.EndsWith(BetaSuffix, StringComparison.Ordinal);
        return Version.TryParse(beta ? label[..^BetaSuffix.Length] : label, out var v) && IsNewer(v, beta, Current, IsBeta);
    }

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    // Tests replace the fetch.
    public static Func<CancellationToken, Task<string>> Fetch { get; set; } = ct => Http.GetStringAsync(ManifestUrl, ct);

    public static async Task<Result> CheckAsync(CancellationToken ct = default)
    {
        Result result;
        try { result = Parse(await Fetch(ct), Current, IsBeta); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            result = new Result(Outcome.Failed, Problem: "Couldn't reach the pod website.");
        }
        if (result.Outcome != Outcome.Failed)
            SettingsService.Instance.SetUpdateCheck(DateTime.UtcNow, result.Outcome == Outcome.Available ? result.Version : null,
                result.Outcome == Outcome.Available ? result.Url : null);
        Changed?.Invoke(null, result);
        return result;
    }

    public static event EventHandler<Result>? Changed;

    // Untrusted input: only a well-formed version and an https link are accepted.
    public static Result Parse(string json, Version current, bool currentBeta = false)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string? v = root.TryGetProperty("version", out var ve) && ve.ValueKind == JsonValueKind.String ? ve.GetString() : null;
            string? url = root.TryGetProperty("url", out var ue) && ue.ValueKind == JsonValueKind.String ? ue.GetString() : null;
            if (v == null || !Version.TryParse(v, out var latest)) return new Result(Outcome.Failed, Problem: "The update information wasn't readable.");
            bool beta = root.TryGetProperty("beta", out var be) && be.ValueKind == JsonValueKind.True;
            if (beta) v += BetaSuffix;
            if (!IsNewer(latest, beta, current, currentBeta)) return new Result(Outcome.UpToDate, v);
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
