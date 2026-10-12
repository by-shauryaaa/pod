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
