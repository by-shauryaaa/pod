using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AgyPet.Config;
using AgyPet.Modules.Calendar.Google;
using AgyPet.Security;

namespace AgyPet.Modules.Calendar;

public enum SyncProblem
{
    None,
    NotConfigured,
    Network,
    RateLimited,
    ServerError
}

public sealed class SyncResult
{
    // Account id → new status (only accounts whose status should change).
    public Dictionary<string, string> AccountStatus { get; } = new();
    // Calendar key → fresh events for calendars that synced successfully.
    public Dictionary<string, List<CalendarEvent>> Events { get; } = new();
    // Full replacement selection list when calendar lists were refreshed; null otherwise.
    public List<CalendarSelection>? Selections { get; set; }
    public SyncProblem Problem { get; set; }
}

public sealed class ConnectResult
{
    public AuthError Error { get; init; }
    public string AccountLabel { get; init; } = "";
    public List<GoogleCalendarInfo> Calendars { get; init; } = new();
    public string? RefreshToken { get; init; }

    public override string ToString() => $"ConnectResult({Error})";
}

// Talks to Google for every connected account. Tokens stay in Credential Manager and memory.
public sealed class CalendarSyncService
{
    public const string TokenTargetPrefix = "agPod/google/";
    public static string TokenTarget(string accountId) => TokenTargetPrefix + accountId;

    private readonly ISecretStore _secrets;
    private readonly Func<DateTimeOffset> _now;
    private readonly Dictionary<string, TokenSet> _accessTokens = new();
    private readonly object _gate = new();

    public GoogleAuthService Auth { get; }
    public GoogleCalendarClient Api { get; }

    public CalendarSyncService(ISecretStore secrets, HttpClient http, Func<DateTimeOffset> now)
    {
        _secrets = secrets;
        _now = now;
        Auth = new GoogleAuthService(http, now);
        Api = new GoogleCalendarClient(http);
    }

    public bool HasClient => OAuthClientStore.Load(_secrets) != null;

    public async Task<ConnectResult> ConnectAsync(Action<Uri> openBrowser, CancellationToken cancel)
    {
        var client = OAuthClientStore.Load(_secrets);
        if (client == null) return new ConnectResult { Error = AuthError.InvalidClient };
        var auth = await Auth.SignInAsync(client, openBrowser, cancel).ConfigureAwait(false);
        if (!auth.Success) return new ConnectResult { Error = auth.Error };

        try
        {
            var calendars = await Api.ListCalendarsAsync(auth.Tokens!.AccessToken, cancel).ConfigureAwait(false);
            string label = calendars.FirstOrDefault(c => c.IsPrimary)?.Id ?? "Google account";
            return new ConnectResult { Error = AuthError.None, AccountLabel = label, Calendars = calendars, RefreshToken = auth.Tokens.RefreshToken };
        }
        catch (GoogleApiException ex)
        {
            return new ConnectResult { Error = ex.Status == System.Net.HttpStatusCode.Forbidden ? AuthError.BlockedByAdmin : AuthError.Unexpected };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new ConnectResult { Error = AuthError.Network };
        }
    }

    public void StoreAccount(string accountId, string refreshToken) => _secrets.Write(TokenTarget(accountId), refreshToken);

    public async Task DisconnectAsync(string accountId, CancellationToken cancel)
    {
        string? refresh = null;
        try { refresh = _secrets.Read(TokenTarget(accountId)); }
        catch (SecretStoreException) { }
        if (!string.IsNullOrEmpty(refresh)) await Auth.RevokeAsync(refresh, cancel).ConfigureAwait(false);
        try { _secrets.Delete(TokenTarget(accountId)); }
        catch (SecretStoreException) { }
        lock (_gate) _accessTokens.Remove(accountId);
    }

    // Revokes and deletes every stored Google credential (uninstall / client removal).
    public static async Task PurgeAllAsync(ISecretStore secrets, HttpClient http, CancellationToken cancel)
    {
        var auth = new GoogleAuthService(http);
        foreach (var target in secrets.List(TokenTargetPrefix))
        {
            try
            {
                string? refresh = secrets.Read(target);
                if (!string.IsNullOrEmpty(refresh)) await auth.RevokeAsync(refresh, cancel).ConfigureAwait(false);
            }
            catch (SecretStoreException) { }
            try { secrets.Delete(target); }
            catch (SecretStoreException) { }
        }
        try { OAuthClientStore.Delete(secrets); }
        catch (SecretStoreException) { }
    }

    public void ForgetAccessTokens()
    {
        lock (_gate) _accessTokens.Clear();
    }

    public async Task<SyncResult> SyncAsync(IReadOnlyList<CalendarAccountConfig> accounts, IReadOnlyList<CalendarSelection> selections,
        bool refreshCalendarLists, bool hideDeclined, CancellationToken cancel)
    {
        var result = new SyncResult();
        var client = OAuthClientStore.Load(_secrets);
        if (client == null)
        {
            result.Problem = SyncProblem.NotConfigured;
            return result;
        }

        var merged = selections.Select(Clone).ToList();
        bool listsChanged = false;
        var now = _now();

        foreach (var account in accounts)
        {
            cancel.ThrowIfCancellationRequested();
            var (token, error) = await GetAccessTokenAsync(client, account.Id, cancel).ConfigureAwait(false);
            if (token == null)
            {
                if (error is AuthError.Network) result.Problem = SyncProblem.Network;
                else if (StatusFor(error) is { } status) result.AccountStatus[account.Id] = status;
                continue;
            }
            if (account.Status != CalendarAccountStatus.Connected) result.AccountStatus[account.Id] = CalendarAccountStatus.Connected;

            try
            {
                if (refreshCalendarLists)
                {
                    var calendars = await Api.ListCalendarsAsync(token, cancel).ConfigureAwait(false);
                    merged = MergeSelections(merged, account.Id, calendars);
                    listsChanged = true;
                }

                foreach (var sel in merged.Where(s => s.AccountId == account.Id && s.Enabled && s.IsAvailable))
                {
                    var context = new MapperContext(account.Id, sel.CalendarId, sel.TimeZone, hideDeclined, sel.FreeBusyOnly, sel.DefaultReminderMinutes);
                    try
                    {
                        var events = await Api.ListEventsAsync(token, context, now - TimeSpan.FromHours(1), now + TimeSpan.FromHours(48), cancel).ConfigureAwait(false);
                        result.Events[CalendarCacheData.CalendarKey(account.Id, sel.CalendarId)] = events;
                    }
                    catch (GoogleApiException ex) when (ex.IsNotFound)
                    {
                        sel.IsAvailable = false;
                        sel.Enabled = false;
                        listsChanged = true;
                    }
                }
            }
            catch (GoogleApiException ex)
            {
                if (ex.IsUnauthorized)
                {
                    lock (_gate) _accessTokens.Remove(account.Id);
                    result.Problem = SyncProblem.ServerError;
                }
                else if (ex.IsRateLimit) result.Problem = SyncProblem.RateLimited;
                else if (ex.Status == System.Net.HttpStatusCode.Forbidden) result.AccountStatus[account.Id] = CalendarAccountStatus.BlockedByAdmin;
                else result.Problem = SyncProblem.ServerError;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancel.IsCancellationRequested)
            {
                result.Problem = SyncProblem.Network;
            }
        }

        if (listsChanged) result.Selections = merged;
        return result;
    }

    private async Task<(string? token, AuthError error)> GetAccessTokenAsync(OAuthClient client, string accountId, CancellationToken cancel)
    {
        lock (_gate)
        {
            if (_accessTokens.TryGetValue(accountId, out var cached) && cached.ExpiresUtc > _now() + TimeSpan.FromMinutes(5))
                return (cached.AccessToken, AuthError.None);
        }

        string? refresh;
        try { refresh = _secrets.Read(TokenTarget(accountId)); }
        catch (SecretStoreException) { return (null, AuthError.Unexpected); }
        if (string.IsNullOrEmpty(refresh)) return (null, AuthError.ReconnectNeeded);

        var result = await Auth.RefreshAsync(client, refresh, cancel).ConfigureAwait(false);
        if (!result.Success) return (null, result.Error);
        lock (_gate) _accessTokens[accountId] = result.Tokens!;
        if (!string.IsNullOrEmpty(result.Tokens!.RefreshToken) && result.Tokens.RefreshToken != refresh)
        {
            try { _secrets.Write(TokenTarget(accountId), result.Tokens.RefreshToken); }
            catch (SecretStoreException) { }
        }
        return (result.Tokens.AccessToken, AuthError.None);
    }

    private static string? StatusFor(AuthError error) => error switch
    {
        AuthError.ReconnectNeeded => CalendarAccountStatus.ReconnectNeeded,
        AuthError.InvalidClient => CalendarAccountStatus.InvalidClient,
        AuthError.BlockedByAdmin => CalendarAccountStatus.BlockedByAdmin,
        AuthError.ScopeMissing => CalendarAccountStatus.ScopeMissing,
        _ => null
    };

    // Applies Google's calendar list for one account: names and colours come from Google;
    // new calendars default to on only for the primary calendar.
    public static List<CalendarSelection> MergeSelections(IEnumerable<CalendarSelection> existing, string accountId, IReadOnlyList<GoogleCalendarInfo> calendars)
    {
        var list = existing.Select(Clone).ToList();
        int nextOrder = list.Count == 0 ? 0 : list.Max(s => s.Order) + 1;
        var seen = new HashSet<string>();
        foreach (var info in calendars)
        {
            seen.Add(info.Id);
            var sel = list.FirstOrDefault(s => s.AccountId == accountId && s.CalendarId == info.Id);
            if (sel == null)
            {
                sel = new CalendarSelection { AccountId = accountId, CalendarId = info.Id, Enabled = info.IsPrimary, Order = nextOrder++ };
                list.Add(sel);
            }
            sel.Name = info.Name;
            sel.ColorHex = info.ColorHex;
            sel.IsPrimary = info.IsPrimary;
            sel.IsAvailable = true;
            sel.TimeZone = info.TimeZone;
            sel.FreeBusyOnly = info.AccessRole == "freeBusyReader";
            sel.DefaultReminderMinutes = info.DefaultReminders.ToList();
        }
        foreach (var sel in list.Where(s => s.AccountId == accountId && !seen.Contains(s.CalendarId)))
        {
            sel.IsAvailable = false;
            sel.Enabled = false;
        }
        return list.OrderBy(s => s.Order).ToList();
    }

    private static CalendarSelection Clone(CalendarSelection s) => new()
    {
        AccountId = s.AccountId,
        CalendarId = s.CalendarId,
        Enabled = s.Enabled,
        Order = s.Order,
        Name = s.Name,
        ColorHex = s.ColorHex,
        IsPrimary = s.IsPrimary,
        IsAvailable = s.IsAvailable,
        TimeZone = s.TimeZone,
        FreeBusyOnly = s.FreeBusyOnly,
        DefaultReminderMinutes = s.DefaultReminderMinutes.ToList()
    };
}
