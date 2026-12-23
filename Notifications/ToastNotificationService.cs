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
                    if (args.TryGetValue("module", out string? module) && !string.IsNullOrEmpty(module))
                    {
                        string action = args.TryGetValue("action", out string? act) ? act : "open";
                        string key = args.TryGetValue("key", out string? k) ? k : "";
                        Application.Current?.Dispatcher?.BeginInvoke(() => RaiseModuleActivation(module, action, key));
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
            var config = SettingsService.Instance.CurrentConfig;
            if (AgyPet.State.PodPause.IsPaused || !config.EnableToasts || config.ToastDoNotDisturb || !config.EnableAntigravity) return;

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

    public sealed record ToastAction(string Label, string Action);

    private static readonly Dictionary<string, Action<string, string>> _moduleHandlers = new();
    private static readonly List<(string Module, string Action, string Key)> _pendingActivations = new();

    // Routes toast activations for one module, raised on the UI thread with (action, key).
    // An activation that arrives before the module subscribes (app launched by the toast) is
    // delivered when it does.
    public static void SubscribeModule(string module, Action<string, string> handler)
    {
        _moduleHandlers[module] = handler;
        foreach (var pending in _pendingActivations.FindAll(p => p.Module == module))
        {
            _pendingActivations.Remove(pending);
            handler(pending.Action, pending.Key);
        }
    }

    public static void UnsubscribeModule(string module, Action<string, string> handler)
    {
        if (_moduleHandlers.TryGetValue(module, out var current) && current == handler) _moduleHandlers.Remove(module);
    }

    private static void RaiseModuleActivation(string module, string action, string key)
    {
        if (_moduleHandlers.TryGetValue(module, out var handler)) handler(action, key);
        else _pendingActivations.Add((module, action, key));
    }

    // A module notification: carries only a module, action and opaque key, never content to act on.
    // Respects the global toast switches and the module's own setting.
    public static void ShowModuleToast(string module, string key, string title, string body,
        IReadOnlyList<ToastAction> actions, DateTimeOffset expires, Func<AppConfigData, bool> moduleAllows)
    {
        try
        {
            var config = SettingsService.Instance.CurrentConfig;
            if (AgyPet.State.PodPause.IsPaused || !config.EnableToasts || config.ToastDoNotDisturb || !moduleAllows(config)) return;
            Initialize();

            var builder = new ToastContentBuilder()
                .AddArgument("module", module)
                .AddArgument("action", "open")
                .AddArgument("key", key)
                .AddText(title);
            foreach (var line in body.Split('\n')) builder.AddText(line);
            foreach (var action in actions)
            {
                builder.AddButton(new ToastButton()
                    .SetContent(action.Label)
                    .AddArgument("module", module)
                    .AddArgument("action", action.Action)
                    .AddArgument("key", key));
            }
            builder.AddButton(new ToastButtonDismiss());
            builder.Show(toast =>
            {
                toast.Tag = key;
                toast.Group = module;
                toast.ExpirationTime = expires;
            });
        }
        catch
        {
            // Native notification fallback; must never crash or block app
        }
    }

    public static void RemoveModuleToast(string module, string key)
    {
        try { ToastNotificationManagerCompat.History.Remove(key, module); }
        catch { }
    }

    // Raised on the UI thread with (action, event key) when a calendar toast is activated.
    public static event Action<string, string>? CalendarToastActivated
    {
        add { if (value != null) SubscribeModule("calendar", value); }
        remove { if (value != null) UnsubscribeModule("calendar", value); }
    }

    // Calendar reminder. Carries only the event key: the link is looked up and re-validated on activation.
    public static void ShowCalendarReminder(string key, string title, string body, bool withJoin, DateTimeOffset expires) =>
        ShowModuleToast("calendar", key, title, body,
            withJoin ? new[] { new ToastAction("Join", "join") } : Array.Empty<ToastAction>(),
            expires, c => c.Calendar.Enabled && c.DeveloperMode && c.Calendar.ToastsEnabled); // DeveloperMode = CalendarAvailable until Calendar ships

    public static void RemoveCalendarReminder(string key) => RemoveModuleToast("calendar", key);

    public static void NotifyPendingApproval(string project, string projectPath, string title, string promptId, int windowPid)
    {
        // Settings → Antigravity → "Notify when a task needs approval" (off by default: the pod shows it).
        if (!SettingsService.Instance.AntigravityApprovalToasts) return;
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
        if (duration.TotalSeconds >= SettingsService.Instance.LongTaskToastThresholdSeconds)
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
