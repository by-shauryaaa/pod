using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AgyPet.Modules.Calendar.Google;

public sealed class GoogleCalendarInfo
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string ColorHex { get; init; } = "#9FEEFF";
    public bool IsPrimary { get; init; }
    public string AccessRole { get; init; } = "reader";
    public string? TimeZone { get; init; }
    public List<int> DefaultReminders { get; init; } = new();

    public override string ToString() => "GoogleCalendarInfo(redacted)";
}

// Carries only an HTTP status and Google's machine-readable reason, never response text.
public sealed class GoogleApiException : Exception
{
    public HttpStatusCode Status { get; }
    public string Reason { get; }
    public GoogleApiException(HttpStatusCode status, string reason) : base($"Google Calendar API {(int)status} {reason}")
    {
        Status = status;
        Reason = reason;
    }

    public bool IsRateLimit => Status == (HttpStatusCode)429 || Reason is "rateLimitExceeded" or "userRateLimitExceeded" or "quotaExceeded";
    public bool IsUnauthorized => Status == HttpStatusCode.Unauthorized;
    public bool IsNotFound => Status == HttpStatusCode.NotFound;
}

// Read-only Google Calendar API v3 client: two GET endpoints, field-filtered responses.
public sealed class GoogleCalendarClient
{
    public const string ApiBase = "https://www.googleapis.com/calendar/v3/";
    private const int MaxResponseBytes = 5 * 1024 * 1024;
    private const int MaxPages = 20;

    private readonly HttpClient _http;

    public GoogleCalendarClient(HttpClient http) => _http = http;

    public async Task<List<GoogleCalendarInfo>> ListCalendarsAsync(string accessToken, CancellationToken cancel)
    {
        var result = new List<GoogleCalendarInfo>();
        string? page = null;
        for (int i = 0; i < MaxPages; i++)
        {
            string url = ApiBase + "users/me/calendarList?minAccessRole=freeBusyReader&maxResults=250"
                + "&fields=items(id,summary,summaryOverride,backgroundColor,primary,accessRole,timeZone,defaultReminders),nextPageToken"
                + (page != null ? "&pageToken=" + Uri.EscapeDataString(page) : "");
            using var doc = await GetJsonAsync(url, accessToken, cancel).ConfigureAwait(false);
            if (doc.RootElement.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray())
                {
                    string? id = GoogleEventMapper.Str(item, "id");
                    if (string.IsNullOrEmpty(id)) continue;
                    result.Add(new GoogleCalendarInfo
                    {
                        Id = id,
                        Name = EventText.Clean(GoogleEventMapper.Str(item, "summaryOverride") ?? GoogleEventMapper.Str(item, "summary"), 120, singleLine: true) ?? id,
                        ColorHex = GoogleEventMapper.Str(item, "backgroundColor") ?? "#9FEEFF",
                        IsPrimary = GoogleEventMapper.Bool(item, "primary"),
                        AccessRole = GoogleEventMapper.Str(item, "accessRole") ?? "reader",
                        TimeZone = GoogleEventMapper.Str(item, "timeZone"),
                        DefaultReminders = GoogleEventMapper.PopupMinutes(item, "defaultReminders").ToList()
                    });
                }
            }
            page = GoogleEventMapper.Str(doc.RootElement, "nextPageToken");
            if (page == null) break;
        }
        return result;
    }

    public async Task<List<CalendarEvent>> ListEventsAsync(string accessToken, MapperContext context,
        DateTimeOffset timeMin, DateTimeOffset timeMax, CancellationToken cancel)
    {
        var result = new List<CalendarEvent>();
        string? page = null;
        for (int i = 0; i < MaxPages; i++)
        {
            string url = ApiBase + "calendars/" + Uri.EscapeDataString(context.CalendarId) + "/events"
                + "?singleEvents=true&orderBy=startTime&maxResults=250"
                + "&timeMin=" + Uri.EscapeDataString(timeMin.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))
                + "&timeMax=" + Uri.EscapeDataString(timeMax.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))
                + "&fields=" + Uri.EscapeDataString("items(id,status,htmlLink,summary,description,location,start,end,"
                    + "attendees(displayName,email,self,resource,responseStatus),conferenceData(entryPoints(entryPointType,uri)),"
                    + "hangoutLink,eventType,visibility,reminders),nextPageToken")
                + (page != null ? "&pageToken=" + Uri.EscapeDataString(page) : "");
            using var doc = await GetJsonAsync(url, accessToken, cancel).ConfigureAwait(false);
            if (doc.RootElement.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray())
                {
                    var ev = GoogleEventMapper.Map(item, context);
                    if (ev != null) result.Add(ev);
                }
            }
            page = GoogleEventMapper.Str(doc.RootElement, "nextPageToken");
            if (page == null) break;
        }
        return result;
    }

    private async Task<JsonDocument> GetJsonAsync(string url, string accessToken, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength > MaxResponseBytes) throw new GoogleApiException(response.StatusCode, "responseTooLarge");

        await using var stream = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
        var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancel).ConfigureAwait(false)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxResponseBytes) throw new GoogleApiException(response.StatusCode, "responseTooLarge");
        }
        buffer.Position = 0;

        if (!response.IsSuccessStatusCode)
        {
            string reason = "error";
            try
            {
                using var err = JsonDocument.Parse(buffer);
                if (err.RootElement.TryGetProperty("error", out var e) && e.TryGetProperty("errors", out var list)
                    && list.ValueKind == JsonValueKind.Array && list.GetArrayLength() > 0)
                    reason = GoogleEventMapper.Str(list[0], "reason") ?? reason;
            }
            catch (JsonException) { }
            throw new GoogleApiException(response.StatusCode, reason);
        }

        try
        {
            return JsonDocument.Parse(buffer);
        }
        catch (JsonException)
        {
            throw new GoogleApiException(response.StatusCode, "malformedResponse");
        }
    }
}
