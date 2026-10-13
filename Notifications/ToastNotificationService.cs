using System;
using System.Collections.Generic;
using System.Windows;
using AgyPet.Config;
using AgyPet.Native;
using Microsoft.Toolkit.Uwp.Notifications;

namespace AgyPet.Notifications;

public static class ToastNotificationService
{
    public const string AppUserModelId = "Google.Antigravity.Pod";
    private static readonly HashSet<string> _seenNotificationKeys = new();
    private static bool _initialized = false;

    public static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;

        try
        {
            ToastNotificationManagerCompat.OnActivated += toastArgs =>
            {
                try
                {
                    var args = ToastArguments.Parse(toastArgs.Argument);
                    if (args.TryGetValue("module", out string? module) && module == "calendar")
                    {
                        string action = args.TryGetValue("action", out string? act) ? act : "open";
                        string key = args.TryGetValue("key", out string? k) ? k : "";
                        Application.Current?.Dispatcher?.BeginInvoke(() => RaiseCalendarActivation(action, key));
                        return;
                    }
                    string project = args.TryGetValue("project", out string? p) ? p : "";
                    string projectPath = args.TryGetValue("projectPath", out string? pp) ? pp : "";
                    int windowPid = args.TryGetValue("windowPid", out string? wp) && int.TryParse(wp, out int pid) ? pid : 0;

                    Application.Current?.Dispatcher?.BeginInvoke(() =>
                    {
                        AntigravityWindow.FocusProjectOrRecent(project, projectPath, windowPid);
                    });
                }
                catch { }
            };
        }
        catch { }
    }

    public static void ShowToast(string title, string message, string categoryKey, string project = "", string projectPath = "", int windowProcessId = 0)
    {
        try
        {
            var config = PetConfig.Load();
            if (!config.EnableToasts || config.ToastDoNotDisturb || !config.EnableAntigravity) return;

            // Deduplicate repeat triggers
            if (!_seenNotificationKeys.Add(categoryKey)) return;

            Initialize();

            new ToastContentBuilder()
                .AddText(title)
                .AddText(message)
                .AddArgument("project", project)
                .AddArgument("projectPath", projectPath)
                .AddArgument("windowPid", windowProcessId.ToString())
                .Show();
        }
        catch
        {
            // Native notification fallback; must never crash or block app
        }
    }

    private static Action<string, string>? _calendarToastActivated;
    private static (string Action, string Key)? _pendingCalendarActivation;

    // Raised on the UI thread with (action, event key) when a calendar toast is activated.
    // An activation that arrives before the module subscribes (app launched by the toast) is
    // delivered when it does.
    public static event Action<string, string>? CalendarToastActivated
    {
        add
        {
            _calendarToastActivated += value;
            if (_pendingCalendarActivation is { } pending && value != null)
            {
                _pendingCalendarActivation = null;
                value(pending.Action, pending.Key);
            }
        }
        remove => _calendarToastActivated -= value;
    }

    private static void RaiseCalendarActivation(string action, string key)
    {
        if (_calendarToastActivated == null) _pendingCalendarActivation = (action, key);
        else _calendarToastActivated(action, key);
    }

    // Calendar reminder. Carries only the event key: the link is looked up and re-validated on activation.
    public static void ShowCalendarReminder(string key, string title, string body, bool withJoin, DateTimeOffset expires)
    {
        try
        {
            var config = PetConfig.Load();
            if (!config.EnableToasts || config.ToastDoNotDisturb || !config.Calendar.Enabled || !config.Calendar.ToastsEnabled) return;
            Initialize();

            var builder = new ToastContentBuilder()
                .AddArgument("module", "calendar")
                .AddArgument("action", "open")
                .AddArgument("key", key)
                .AddText(title);
            foreach (var line in body.Split('\n')) builder.AddText(line);
            if (withJoin)
            {
                builder.AddButton(new ToastButton()
                    .SetContent("Join")
                    .AddArgument("module", "calendar")
                    .AddArgument("action", "join")
                    .AddArgument("key", key));
            }
            builder.AddButton(new ToastButtonDismiss());
            builder.Show(toast =>
            {
                toast.Tag = key;
                toast.Group = "calendar";
                toast.ExpirationTime = expires;
            });
        }
        catch
        {
            // Native notification fallback; must never crash or block app
        }
    }

    public static void RemoveCalendarReminder(string key)
    {
        try { ToastNotificationManagerCompat.History.Remove(key, "calendar"); }
        catch { }
    }

    public static void NotifyPendingApproval(string project, string projectPath, string title, string promptId, int windowPid)
    {
        ShowToast("Permission Required · Pod", $"{title} ({project})", $"approval:{promptId}", project, projectPath, windowPid);
    }

    public static void NotifyQuotaReached(string project, string projectPath, string resetDetail, int windowPid = 0)
    {
        ShowToast("Quota Reached · Pod", $"Google Antigravity model quota exceeded ({project}). {resetDetail}", $"quota:{DateTime.UtcNow:yyyyMMddHH}", project, projectPath, windowPid);
    }

    public static void NotifyQuotaRefreshed(string project, string projectPath, string refreshDetail, bool isReliable, int windowPid = 0)
    {
        if (!isReliable) return;
        ShowToast("Quota Restored · Pod", $"Model quota is now available for {project}. {refreshDetail}", $"quota_restored:{DateTime.UtcNow:yyyyMMddHH}", project, projectPath, windowPid);
    }

    public static void NotifyTaskFinished(string project, string projectPath, string summary, TimeSpan duration, int windowPid = 0)
    {
        var config = PetConfig.Load();
        if (duration.TotalSeconds >= config.LongTaskToastThresholdSeconds)
        {
            ShowToast("Task Finished · Pod", $"{project}: {summary}", $"finished:{project}:{DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute}", project, projectPath, windowPid);
        }
    }

    public static void NotifyTaskFailed(string project, string projectPath, string errorDetail, int windowPid = 0)
    {
        ShowToast("Task Failed · Pod", $"{project}: {errorDetail}", $"failed:{project}:{DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute}", project, projectPath, windowPid);
    }

    public static void SendTestNotification(string project = "demo-project")
    {
        ShowToast("Test Notification · Pod", "This is a test notification from Antigravity Pod.", $"test:{Guid.NewGuid()}", project, "", 0);
    }
}
