using System.Windows;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Modules.Downloads;
using AgyPet.Modules.Files;
using AgyPet.Modules.Screenshots;
using AgyPet.Native;

namespace AgyPet.Views.PodSettings.Pages;

// Downloads and Screenshots, each with its own switch, folder and always-on pills.
public sealed class FilesPage : SettingsPage
{
    public override string Id => FilesModule.ModuleId;

    private static SettingsService Settings => SettingsService.Instance;
    private static DownloadsModule? Downloads => ModuleRegistry.Get(DownloadsModule.ModuleId) as DownloadsModule;
    private static ScreenshotsModule? Screenshots => ModuleRegistry.Get(ScreenshotsModule.ModuleId) as ScreenshotsModule;

    private readonly StackPanel _mainStack;
    private readonly List<(CheckBox Switch, Func<bool> IsOn)> _switches = new();
    private readonly TextBlock _toastNote = Small(), _downloadsFolder = Small(), _downloadsStatus = Small(), _screenshotsFolder = Small(), _screenshotsStatus = Small(), _privacy = Small();
    private StackPanel? _previews;
    private EventHandler? _statusHandler;
    private bool _loading;

    public FilesPage()
    {
        var (root, body) = SettingsUi.ModPage(new ModInfo(FilesModule.ModuleId, "Files", "Downloads and screenshots, ready to drag anywhere.",
            ModColors.Files, SettingsIcons.Files), Toggle("Enable Files", () => Settings.FilesEnabled, on => Settings.FilesEnabled = on));
        _mainStack = body;
        Content = root;

        Add("DOWNLOADS", "downloads", [
            SettingsUi.Row("Show downloads", "What\u2019s coming in, and what just finished", Toggle("Enable Downloads", () => Settings.DownloadsEnabled, on => Settings.DownloadsEnabled = on)),
            SettingsUi.Row("Show when a download finishes", "A lime card for four seconds; click it to show the file",
                Toggle("Show when a download finishes", () => Settings.Downloads.ShowFinished, on => Settings.UpdateDownloads(d => d.ShowFinished = on))),
            SettingsUi.Row("Notify when a download finishes", _toastNote,
                Toggle("Notify when a download finishes", () => Settings.Downloads.NotificationsEnabled, on => Settings.UpdateDownloads(d => d.NotificationsEnabled = on))),
            SettingsUi.Row("Watched folder", _downloadsFolder, SettingsUi.Button("Open", () => Downloads?.OpenFolder(), "Open Downloads folder")),
            SettingsUi.Row("Status", _downloadsStatus),
            SettingsUi.MiniRow("downloads.recent")]);
        Add("SCREENSHOTS", "screenshots", [
            SettingsUi.Row("Show screenshots", "Each new one, ready to drag into a chat or copy its text", Toggle("Enable Screenshots", () => Settings.ScreenshotsEnabled, on => Settings.ScreenshotsEnabled = on)),
            SettingsUi.Row("Watched folder", _screenshotsFolder, SettingsUi.Button("Open", () => Screenshots?.OpenFolder(), "Open Screenshots folder")),
            SettingsUi.Row("Status", _screenshotsStatus),
            SettingsUi.MiniRow("screenshots.capture"), SettingsUi.MiniRow("screenshots.recent")]);
        var privacy = SettingsUi.Section("PRIVACY", SettingsUi.Card(SettingsUi.Row("Privacy", _privacy)));
        privacy.Tag = "privacy";
        _mainStack.Children.Add(privacy);

        Reload();
    }

    private static TextBlock Small() => SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");

    private void Add(string header, string anchor, UIElement?[] rows)
    {
        var section = SettingsUi.Section(header, SettingsUi.Card(rows.OfType<UIElement>().ToArray()));
        section.Tag = anchor;
        _mainStack.Children.Add(section);
    }

    private CheckBox Toggle(string name, Func<bool> isOn, Action<bool> set)
    {
        var toggle = SettingsUi.Switch(isOn(), on => { if (!_loading) set(on); }, name);
        _switches.Add((toggle, isOn));
        return toggle;
    }

    private void Reload()
    {
        _loading = true;
        foreach (var (toggle, isOn) in _switches) toggle.IsChecked = isOn();
        if (Settings.DeveloperMode && _previews == null) _mainStack.Children.Add(_previews = SettingsUi.PreviewStates(Previews()));
        else if (!Settings.DeveloperMode && _previews != null)
        {
            _mainStack.Children.Remove(_previews);
            _previews = null;
        }
        _loading = false;
        ShowStatus();
    }

    private static (string, Action)[] Previews() =>
        Enum.GetValues<DownloadsDemoKind>().Select(k => ("Downloads: " + k, (Action)(() => Downloads?.ShowDemo(k))))
            .Concat(Enum.GetValues<ScreenshotsDemoKind>().Select(k => ("Screenshots: " + k, (Action)(() => Screenshots?.ShowDemo(k)))))
            .Append(("Stop", () => { Downloads?.StopDemo(); Screenshots?.StopDemo(); })).ToArray();

    private void ShowStatus()
    {
        _downloadsFolder.Text = string.IsNullOrEmpty(Downloads?.Folder) ? KnownFolders.Downloads : Downloads.Folder;
        _downloadsStatus.Text = Downloads == null ? "Unavailable" : $"{Downloads.Status} · {Downloads.Snapshot.LiveCount} active";
        _screenshotsFolder.Text = string.IsNullOrEmpty(Screenshots?.Folder) ? KnownFolders.Screenshots : Screenshots.Folder;
        _screenshotsStatus.Text = Screenshots?.Status ?? "Unavailable";
        _toastNote.Text = !Settings.EnableToasts || Settings.ToastDoNotDisturb
            ? "Notifications are disabled in General settings or Do not disturb."
            : "A Windows notification with the file\u2019s name";
        string shortcut = string.IsNullOrEmpty(Settings.PrivacyHotkey) ? "" : $" ({Settings.PrivacyHotkey})";
        _privacy.Text = $"Your files and screenshots stay on this PC and are never uploaded. Privacy mode{shortcut} hides names and pictures in the pod and in notifications. "
            + "Snips that are only copied, not saved, aren\u2019t shown.";
    }

    public override void Load()
    {
        Downloads?.RetryFolder();
        Screenshots?.RetryFolder();
        _statusHandler = (_, _) => Dispatcher.BeginInvoke(ShowStatus);
        if (Downloads is { } downloads) downloads.StatusChanged += _statusHandler;
        if (Screenshots is { } screenshots) screenshots.StatusChanged += _statusHandler;
    }

    public override void OnSettingsChanged(string? propertyName)
    {
        if (propertyName is nameof(SettingsService.Downloads) or nameof(SettingsService.DownloadsEnabled) or nameof(SettingsService.Screenshots)
            or nameof(SettingsService.ScreenshotsEnabled) or nameof(SettingsService.EnableToasts) or nameof(SettingsService.ToastDoNotDisturb)
            or nameof(SettingsService.PrivacyHotkey) or nameof(SettingsService.DeveloperMode) or null or "") Reload();
    }

    public override void Dispose()
    {
        if (_statusHandler == null) return;
        if (Downloads is { } downloads) downloads.StatusChanged -= _statusHandler;
        if (Screenshots is { } screenshots) screenshots.StatusChanged -= _statusHandler;
    }
}
