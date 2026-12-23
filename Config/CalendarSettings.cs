using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgyPet.Config;

// Calendar module settings stored in config.json. Never holds secrets: the OAuth client and
// refresh tokens live in Windows Credential Manager (see Security/SecretStore).
public class CalendarSettings
{
    public bool Enabled { get; set; } = false;
    public bool AutoExpandEnabled { get; set; } = true;
    public int AutoExpandLeadMinutes { get; set; } = 5;
    public bool ToastsEnabled { get; set; } = false;
    public bool ShowAllDay { get; set; } = false;
    // Off: an event shows from its earliest Google reminder (if any), as it starts, and in its
    // last 5 minutes. On: it also stays for its whole duration.
    public bool ShowWholeDuration { get; set; } = false;
    public bool HideDeclined { get; set; } = true;
    public bool ShowBirthdays { get; set; } = true;
    public bool GoogleClientConfigured { get; set; } = false;
    public List<CalendarAccountConfig> Accounts { get; set; } = new();
    public List<CalendarSelection> Calendars { get; set; } = new();

    // Preserves legacy keys (e.g. old PrivacyMode/PrivacyHotkey) until migrated by PetConfig.Load.
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }

    // Meetings never open before their card appears (their earliest reminder, or "Starting now").
    public static readonly int[] AutoExpandLeadChoices = { 0, 1, 2, 5, 10, 15 };
}

public class CalendarAccountConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    // The account's address, from its primary calendar id. Shown so accounts can be told apart.
    public string Label { get; set; } = "";
    public string Status { get; set; } = CalendarAccountStatus.Connected;
}

public static class CalendarAccountStatus
{
    public const string Connected = "Connected";
    public const string ReconnectNeeded = "ReconnectNeeded";
    public const string BlockedByAdmin = "BlockedByAdmin";
    public const string ScopeMissing = "ScopeMissing";
    public const string InvalidClient = "InvalidClient";
}

public class CalendarSelection
{
    public string AccountId { get; set; } = "";
    public string CalendarId { get; set; } = "";
    public bool Enabled { get; set; }
    public int Order { get; set; }
    // Google's own name and colour, cached for offline display; never user-overridden.
    public string Name { get; set; } = "";
    public string ColorHex { get; set; } = "#9FEEFF";
    public bool IsPrimary { get; set; }
    public bool IsAvailable { get; set; } = true;
    public string? TimeZone { get; set; }
    // freeBusyReader access: times only, shown as "Busy".
    public bool FreeBusyOnly { get; set; }
    // The calendar's default notification reminders (minutes before), from Google.
    public List<int> DefaultReminderMinutes { get; set; } = new();
}
