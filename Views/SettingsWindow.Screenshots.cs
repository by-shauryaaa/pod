using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Modules.Screenshots;
using AgyPet.Native;

namespace AgyPet.Views;

public partial class SettingsWindow
{
    private readonly StackPanel _screenshotsPage = new() { Visibility = Visibility.Collapsed };
    private readonly CheckBox _screenshotsModuleSwitch = new(), _screenshotsEnable = new();
    private readonly TextBlock _screenshotsFolder = new() { TextWrapping = TextWrapping.Wrap }, _screenshotsStatus = new() { TextWrapping = TextWrapping.Wrap },
        _screenshotsPrivacy = new() { TextWrapping = TextWrapping.Wrap };
    private PropertyChangedEventHandler? _screenshotsSettingsHandler;
    private EventHandler? _screenshotsStatusHandler;
    private bool _screenshotsLoading;
    private static ScreenshotsModule? ScreenshotsModule => ModuleRegistry.Get(Modules.Screenshots.ScreenshotsModule.ModuleId) as ScreenshotsModule;

    private void InitializeScreenshotsPage()
    {
        // Reuses the Downloads page helpers: same cards, labels and buttons.
        var moduleCard = DownloadsSetting("Screenshots", "New screenshots, ready to copy or drag", _screenshotsModuleSwitch,
            () => { if (!_screenshotsLoading) SettingsService.Instance.ScreenshotsEnabled = _screenshotsModuleSwitch.IsChecked == true; });
        var moduleGrid = (Grid)moduleCard.Child;
        moduleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var gear = DownloadsButton("⚙", () => NavigateTo("screenshots")); gear.Width = 32; gear.Height = 30;
        gear.ToolTip = "Screenshots module settings"; gear.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(gear, 2); moduleGrid.Children.Add(gear);
        PageModules.Children.Insert(PageModules.Children.Count - 1, moduleCard);
        ((Panel)PagePomodoroModule.Parent).Children.Add(_screenshotsPage);
        var back = DownloadsButton("← Back to Modules", () => NavigateTo("modules"));
        back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 0, 0, 12); _screenshotsPage.Children.Add(back);
        var heading = DownloadsLabel("Screenshots Module", true); heading.FontSize = 20; heading.Margin = new Thickness(0, 0, 0, 4);
        _screenshotsPage.Children.Add(heading);
        var brief = DownloadsLabel("Shows each screenshot saved by Win+PrtScn or Snipping Tool for a few seconds. Hover to copy it, drag it into a chat or email, or show it in its folder.");
        brief.Margin = new Thickness(0, 0, 0, 16); _screenshotsPage.Children.Add(brief);
        _screenshotsPage.Children.Add(DownloadsSetting("Enable Screenshots", "Show new screenshots in the pod", _screenshotsEnable,
            () => { if (!_screenshotsLoading) SettingsService.Instance.ScreenshotsEnabled = _screenshotsEnable.IsChecked == true; }));
        foreach (var text in new[] { _screenshotsFolder, _screenshotsStatus, _screenshotsPrivacy })
        { text.FontSize = 11; text.Margin = new Thickness(0, 4, 0, 6); text.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary"); }
        _screenshotsPrivacy.Text = "Screenshots stay on this device and are never uploaded. Privacy mode (Ctrl+Alt+Shift+B) hides images and file names in the pod. Snips that are only copied, not saved, aren't shown.";
        var folderContent = new StackPanel(); folderContent.Children.Add(DownloadsLabel("Watched folder", true));
        folderContent.Children.Add(_screenshotsFolder); folderContent.Children.Add(DownloadsButton("Open", () => ScreenshotsModule?.OpenFolder()));
        folderContent.Children.Add(_screenshotsStatus); folderContent.Children.Add(_screenshotsPrivacy);
        var folderCard = new Border { Child = folderContent }; folderCard.SetResourceReference(StyleProperty, "SettingCardBorderStyle");
        _screenshotsPage.Children.Add(folderCard);
        _screenshotsSettingsHandler = (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.Screenshots) or nameof(SettingsService.ScreenshotsEnabled))
                Dispatcher.BeginInvoke(LoadScreenshotsSettings);
        };
        SettingsService.Instance.PropertyChanged += _screenshotsSettingsHandler;
        if (ScreenshotsModule is { } module)
        {
            _screenshotsStatusHandler = (_, _) => { if (_screenshotsPage.Visibility == Visibility.Visible) Dispatcher.BeginInvoke(RefreshScreenshotsStatus); };
            module.StatusChanged += _screenshotsStatusHandler;
        }
        var demosTitle = DownloadsLabel("Screenshots States", true); demosTitle.Margin = new Thickness(0, 16, 0, 6); PageDemo.Children.Add(demosTitle);
        var demos = new WrapPanel { Margin = new Thickness(-3) };
        foreach (var kind in Enum.GetValues<ScreenshotsDemoKind>())
        {
            var button = DownloadsButton(kind.ToString(), () => ScreenshotsModule?.ShowDemo(kind));
            button.Width = 158; button.Margin = new Thickness(3); demos.Children.Add(button);
        }
        PageDemo.Children.Add(demos);
    }
    private void LoadScreenshotsSettings()
    {
        _screenshotsLoading = true;
        _screenshotsModuleSwitch.IsChecked = _screenshotsEnable.IsChecked = SettingsService.Instance.ScreenshotsEnabled;
        RefreshScreenshotsStatus(); _screenshotsLoading = false;
    }
    private void RefreshScreenshotsStatus()
    {
        var module = ScreenshotsModule;
        _screenshotsFolder.Text = string.IsNullOrEmpty(module?.Folder) ? KnownFolders.Screenshots : module.Folder;
        _screenshotsStatus.Text = module?.Status ?? "Unavailable";
    }
    private void DisposeScreenshotsPage()
    {
        if (_screenshotsSettingsHandler != null) SettingsService.Instance.PropertyChanged -= _screenshotsSettingsHandler;
        if (_screenshotsStatusHandler != null && ScreenshotsModule is { } module) module.StatusChanged -= _screenshotsStatusHandler;
    }
}
