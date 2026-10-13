using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using AgyPet.Security;

namespace AgyPet.Modules.Calendar;

public sealed class CalendarCacheData
{
    public int Version { get; set; } = 1;
    // Events per calendar ("accountId\ncalendarId"), so a failed calendar keeps its last good copy.
    public Dictionary<string, List<CalendarEvent>> EventsByCalendar { get; set; } = new();
    // Reminder/auto-expand keys already handled, with the time they can be forgotten.
    public Dictionary<string, DateTimeOffset> FiredKeys { get; set; } = new();
    public DateOnly? BirthdayShownDate { get; set; }
    public DateTimeOffset? BirthdayDisplayStartedUtc { get; set; }

    public IEnumerable<CalendarEvent> AllEvents => EventsByCalendar.Values.SelectMany(e => e);

    public static string CalendarKey(string accountId, string calendarId) => accountId + "\n" + calendarId;
}

// Upcoming events (next 48 h) for offline startup, encrypted with DPAPI for the current user.
public sealed class CalendarCache
{
    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agPod", "calendar");

    private readonly string _path;

    public CalendarCache(string directory)
    {
        _path = Path.Combine(directory, "cache.bin");
    }

    public CalendarCacheData Load()
    {
        try
        {
            if (!File.Exists(_path)) return new CalendarCacheData();
            byte[] plain = Dpapi.Unprotect(File.ReadAllBytes(_path));
            try
            {
                var data = JsonSerializer.Deserialize<CalendarCacheData>(plain);
                return data is { Version: 1 } ? data : new CalendarCacheData();
            }
            finally
            {
                Array.Clear(plain);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException or NotSupportedException)
        {
            // Unreadable or corrupt: discard and resync.
            Delete();
            return new CalendarCacheData();
        }
    }

    public void Save(CalendarCacheData data, DateTimeOffset nowUtc)
    {
        Purge(data, nowUtc);
        try
        {
            string dir = Path.GetDirectoryName(_path)!;
            Directory.CreateDirectory(dir);
            byte[] plain = JsonSerializer.SerializeToUtf8Bytes(data);
            byte[] cipher;
            try { cipher = Dpapi.Protect(plain); }
            finally { Array.Clear(plain); }
            string temp = Path.Combine(dir, $"{Guid.NewGuid():N}.tmp");
            File.WriteAllBytes(temp, cipher);
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            // The cache is an optimisation; the next sync rebuilds it.
        }
    }

    public void Delete()
    {
        try
        {
            if (File.Exists(_path)) File.Delete(_path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // Drops past events and expired keys; keeps only what can still be shown.
    public static void Purge(CalendarCacheData data, DateTimeOffset nowUtc)
    {
        var cutoff = nowUtc - TimeSpan.FromDays(1);
        var cutoffDate = DateOnly.FromDateTime(cutoff.UtcDateTime);
        foreach (var key in data.EventsByCalendar.Keys.ToList())
        {
            data.EventsByCalendar[key] = data.EventsByCalendar[key]
                .Where(e => e.IsAllDay ? (e.EndDateExclusive ?? cutoffDate) > cutoffDate : e.EndUtc > cutoff)
                .ToList();
        }
        foreach (var key in data.FiredKeys.Where(k => k.Value < nowUtc).Select(k => k.Key).ToList())
            data.FiredKeys.Remove(key);
    }
}
