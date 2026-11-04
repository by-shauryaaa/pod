using System;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Downloads;
using AgyPet.Native;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class DownloadsPage : SettingsPage
{
    public override string Id => "downloads";

    private readonly Action<string> _navigate;
    private readonly StackPanel _mainStack;
    private readonly CheckBox _enableSwitch;

    // Card settings
    private TextBlock _toastNoteTb = null!;

    // Folder settings
    private TextBlock _folderPathTb = null!;
    private TextBlock _statusTb = null!;

    // Preview section
    private StackPanel? _previewSection;

    private PropertyChangedEventHandler? _settingsHandler;
    private EventHandler? _statusHandler;
    private bool _loading;

    private static DownloadsModule? DownloadsModule => ModuleRegistry.Get(DownloadsModule.ModuleId) as DownloadsModule;

    public DownloadsPage(Action<string> navigate)
    {
        _navigate = navigate;

        var modInfo = new ModInfo(
            "downloads",
            "Downloads",
            "Downloads in progress and just finished.",
            ModColors.Downloads,
            SettingsIcons.Downloads);

        _enableSwitch = (CheckBox)SettingsUi.Switch(SettingsService.Instance.DownloadsEnabled, on =>
        {
            if (_loading) return;
            SettingsService.Instance.DownloadsEnabled = on;
        }, "Enable Downloads");

        var (root, body) = SettingsUi.ModPage(modInfo, _enableSwitch);
        _mainStack = body;
        Content = root;

        BuildCardSection();
        BuildFolderSection();
        BuildMiniSection();
        BuildPreviewStatesSection();

        RefreshDownloadsStatus();
    }

    private void BuildCardSection()
    {
        var d = SettingsService.Instance.Downloads;

        var showFinishedRow = SettingsUi.Row(
            "Show when a download finishes",
            "A chartreuse card for four seconds; click it to show the file",
            SettingsUi.Switch(d.ShowFinished, on =>
            {
                if (_loading) return;
                SettingsService.Instance.UpdateDownloads(cfg => cfg.ShowFinished = on);
            }, "Show when a download finishes"));

        var s = SettingsService.Instance;
        _toastNoteTb = SettingsUi.CreateTextBlock(
            !s.EnableToasts || s.ToastDoNotDisturb
                ? "Notifications are disabled in General settings or Do not disturb."
                : "File names stay on this device. Privacy mode hides names in the pod and notifications.",
            12,
            FontWeights.Medium,
            "Ps.TextSecondary");

        var toastsRow = SettingsUi.Row(
            "Notify when a download finishes",
            _toastNoteTb,
            SettingsUi.Switch(d.NotificationsEnabled, on =>
            {
                if (_loading) return;
                SettingsService.Instance.UpdateDownloads(cfg => cfg.NotificationsEnabled = on);
            }, "Notify when a download finishes"));

        var card = SettingsUi.Card(showFinishedRow, toastsRow);
        var rSec = SettingsUi.Section("CARD", card); rSec.Tag = "rules"; _mainStack.Children.Add(rSec);
    }

    private void BuildFolderSection()
    {
        _folderPathTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");

        var openBtn = SettingsUi.Button("Open", () => DownloadsModule?.OpenFolder());

        var folderRow = SettingsUi.Row("Watched folder", _folderPathTb, openBtn);

        _statusTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");

        var statusRow = SettingsUi.Row("Status", _statusTb);

        var card = SettingsUi.Card(folderRow, statusRow);
        var fSec = SettingsUi.Section("FOLDER", card); fSec.Tag = "folder"; _mainStack.Children.Add(fSec);
    }

    private void BuildMiniSection()
    {
        var miniRow = SettingsUi.MiniRow("downloads.recent");
        if (miniRow != null)
        {
            var card = SettingsUi.Card(miniRow);
            var dMiniSec = SettingsUi.Section("MINI", card); dMiniSec.Tag = "mini"; _mainStack.Children.Add(dMiniSec);
        }
    }

    private void BuildPreviewStatesSection()
    {
        if (!SettingsService.Instance.DeveloperMode) return;

        var items = Enum.GetValues<DownloadsDemoKind>()
            .Select(k => (k.ToString(), (Action)(() => DownloadsModule?.ShowDemo(k))))
            .ToArray();

        _previewSection = SettingsUi.PreviewStates(items);
        _mainStack.Children.Add(_previewSection);
    }

    private void RefreshDownloadsStatus()
    {
        var module = DownloadsModule;
        _folderPathTb.Text = string.IsNullOrEmpty(module?.Folder) ? KnownFolders.Downloads : module.Folder;
        _statusTb.Text = module == null ? "Unavailable" : $"{module.Status} · {module.Snapshot.LiveCount} active";

        var s = SettingsService.Instance;
        _toastNoteTb.Text = !s.EnableToasts || s.ToastDoNotDisturb
            ? "Notifications are disabled in General settings or Do not disturb."
            : "File names stay on this device. Privacy mode hides names in the pod and notifications.";
    }

    public override void Load()
    {
        DownloadsModule?.RetryFolder();

        _settingsHandler = (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.Downloads) or nameof(SettingsService.DownloadsEnabled)
                or nameof(SettingsService.EnableToasts) or nameof(SettingsService.ToastDoNotDisturb)
                or nameof(SettingsService.DeveloperMode))
            {
                Dispatcher.BeginInvoke(OnSettingsReload);
            }
        };
        SettingsService.Instance.PropertyChanged += _settingsHandler;

        if (DownloadsModule is { } module)
        {
            _statusHandler = (_, _) => Dispatcher.BeginInvoke(RefreshDownloadsStatus);
            module.StatusChanged += _statusHandler;
        }
    }

    private void OnSettingsReload()
    {
        _loading = true;
        _enableSwitch.IsChecked = SettingsService.Instance.DownloadsEnabled;

        if (SettingsService.Instance.DeveloperMode && _previewSection == null)
        {
            BuildPreviewStatesSection();
        }
        else if (!SettingsService.Instance.DeveloperMode && _previewSection != null)
        {
            _mainStack.Children.Remove(_previewSection);
            _previewSection = null;
        }

        RefreshDownloadsStatus();
        _loading = false;
    }

    public override void OnSettingsChanged(string? propertyName)
    {
        if (propertyName is nameof(SettingsService.Downloads) or nameof(SettingsService.DownloadsEnabled)
            or nameof(SettingsService.DeveloperMode) or null or "")
        {
            OnSettingsReload();
        }
    }

    public override void Dispose()
    {
        if (_settingsHandler != null) SettingsService.Instance.PropertyChanged -= _settingsHandler;
        if (_statusHandler != null && DownloadsModule is { } module) module.StatusChanged -= _statusHandler;
    }
}
