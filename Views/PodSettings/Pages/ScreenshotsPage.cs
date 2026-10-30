using System;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Screenshots;
using AgyPet.Native;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class ScreenshotsPage : SettingsPage
{
    public override string Id => "screenshots";

    private readonly Action<string> _navigate;
    private readonly StackPanel _mainStack;
    private readonly CheckBox _enableSwitch;

    // Folder controls
    private TextBlock _folderPathTb = null!;
    private TextBlock _statusTb = null!;

    // Privacy note
    private TextBlock _privacyNote = null!;

    // Preview section
    private StackPanel? _previewSection;

    private PropertyChangedEventHandler? _settingsHandler;
    private EventHandler? _statusHandler;
    private bool _loading;

    private static ScreenshotsModule? ScreenshotsModule => ModuleRegistry.Get(ScreenshotsModule.ModuleId) as ScreenshotsModule;

    public ScreenshotsPage(Action<string> navigate)
    {
        _navigate = navigate;

        var modInfo = new ModInfo(
            "screenshots",
            "Screenshots",
            "Each new screenshot, ready to drag into a chat or open.",
            ModColors.Screenshots,
            SettingsIcons.Screenshots);

        _enableSwitch = (CheckBox)SettingsUi.Switch(SettingsService.Instance.ScreenshotsEnabled, on =>
        {
            if (_loading) return;
            SettingsService.Instance.ScreenshotsEnabled = on;
        }, "Enable Screenshots");

        var (root, body) = SettingsUi.ModPage(modInfo, _enableSwitch);
        _mainStack = body;
        Content = root;

        BuildFolderSection();
        BuildMinisSection();
        BuildPrivacySection();
        BuildPreviewStatesSection();

        RefreshScreenshotsStatus();
    }

    private void BuildFolderSection()
    {
        _folderPathTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");

        var openBtn = SettingsUi.Button("Open", () => ScreenshotsModule?.OpenFolder());

        var folderRow = SettingsUi.Row("Watched folder", _folderPathTb, openBtn);

        _statusTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");

        var statusRow = SettingsUi.Row("Status", _statusTb);

        var card = SettingsUi.Card(folderRow, statusRow);
        var locSec = SettingsUi.Section("FOLDER", card); locSec.Tag = "location"; _mainStack.Children.Add(locSec);
    }

    private void BuildMinisSection()
    {
        var row1 = SettingsUi.MiniRow("screenshots.capture");
        var row2 = SettingsUi.MiniRow("screenshots.recent");

        var rows = new[] { row1, row2 }.Where(r => r != null).Cast<UIElement>().ToArray();
        if (rows.Length > 0)
        {
            var card = SettingsUi.Card(rows);
            var scMiniSec = SettingsUi.Section("MINIS", card); scMiniSec.Tag = "mini"; _mainStack.Children.Add(scMiniSec);
        }
    }

    private void BuildPrivacySection()
    {
        _privacyNote = SettingsUi.Note(GetPrivacyText());
        var card = SettingsUi.Card(SettingsUi.Row("Privacy", _privacyNote));
        var scPrivSec = SettingsUi.Section("PRIVACY", card); scPrivSec.Tag = "privacy"; _mainStack.Children.Add(scPrivSec);
    }

    private static string GetPrivacyText()
    {
        string hotkey = string.IsNullOrEmpty(SettingsService.Instance.Calendar.PrivacyHotkey)
            ? "Privacy shortcut"
            : SettingsService.Instance.Calendar.PrivacyHotkey;

        return $"Screenshots stay on this device and are never uploaded. Privacy mode ({hotkey}) hides images and file names in the pod. Snips that are only copied, not saved, aren't shown.";
    }

    private void BuildPreviewStatesSection()
    {
        if (!SettingsService.Instance.DeveloperMode) return;

        var items = Enum.GetValues<ScreenshotsDemoKind>()
            .Select(k => (k.ToString(), (Action)(() => ScreenshotsModule?.ShowDemo(k))))
            .ToArray();

        _previewSection = SettingsUi.PreviewStates(items);
        _mainStack.Children.Add(_previewSection);
    }

    private void RefreshScreenshotsStatus()
    {
        var module = ScreenshotsModule;
        _folderPathTb.Text = string.IsNullOrEmpty(module?.Folder) ? KnownFolders.Screenshots : module.Folder;
        _statusTb.Text = module == null ? "Unavailable" : module.Status;
        _privacyNote.Text = GetPrivacyText();
    }

    public override void Load()
    {
        ScreenshotsModule?.RetryFolder();

        _settingsHandler = (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.Screenshots) or nameof(SettingsService.ScreenshotsEnabled)
                or nameof(SettingsService.Calendar) or nameof(SettingsService.DeveloperMode))
            {
                Dispatcher.BeginInvoke(OnSettingsReload);
            }
        };
        SettingsService.Instance.PropertyChanged += _settingsHandler;

        if (ScreenshotsModule is { } module)
        {
            _statusHandler = (_, _) => Dispatcher.BeginInvoke(RefreshScreenshotsStatus);
            module.StatusChanged += _statusHandler;
        }
    }

    private void OnSettingsReload()
    {
        _loading = true;
        _enableSwitch.IsChecked = SettingsService.Instance.ScreenshotsEnabled;

        if (SettingsService.Instance.DeveloperMode && _previewSection == null)
        {
            BuildPreviewStatesSection();
        }
        else if (!SettingsService.Instance.DeveloperMode && _previewSection != null)
        {
            _mainStack.Children.Remove(_previewSection);
            _previewSection = null;
        }

        RefreshScreenshotsStatus();
        _loading = false;
    }

    public override void OnSettingsChanged(string? propertyName)
    {
        if (propertyName is nameof(SettingsService.Screenshots) or nameof(SettingsService.ScreenshotsEnabled)
            or nameof(SettingsService.DeveloperMode) or null or "")
        {
            OnSettingsReload();
        }
    }

    public override void Dispose()
    {
        if (_settingsHandler != null) SettingsService.Instance.PropertyChanged -= _settingsHandler;
        if (_statusHandler != null && ScreenshotsModule is { } module) module.StatusChanged -= _statusHandler;
    }
}
