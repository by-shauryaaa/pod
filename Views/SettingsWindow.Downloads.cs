using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Modules.Downloads;
using AgyPet.Native;

namespace AgyPet.Views;

public partial class SettingsWindow
{
    private readonly StackPanel _downloadsPage = new() { Visibility = Visibility.Collapsed };
    private readonly CheckBox _downloadsModuleSwitch = new(), _downloadsEnable = new(), _downloadsFinished = new(), _downloadsToasts = new();
    private readonly TextBlock _downloadsFolder = new() { TextWrapping = TextWrapping.Wrap }, _downloadsStatus = new() { TextWrapping = TextWrapping.Wrap },
        _downloadsToastNote = new() { TextWrapping = TextWrapping.Wrap };
    private PropertyChangedEventHandler? _downloadsSettingsHandler;
    private EventHandler? _downloadsStatusHandler;
    private bool _downloadsLoading;
    private static DownloadsModule? DownloadsModule => ModuleRegistry.Get(Modules.Downloads.DownloadsModule.ModuleId) as DownloadsModule;

    private static TextBlock DownloadsLabel(string text, bool bold = false)
    {
        var label = new TextBlock { Text = text, FontSize = 11, TextWrapping = TextWrapping.Wrap,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
        label.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextPrimary"); return label;
    }
    private Border DownloadsSetting(string title, string description, CheckBox toggle, Action clicked)
    {
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var copy = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        copy.Children.Add(DownloadsLabel(title, true)); copy.Children.Add(DownloadsLabel(description));
        toggle.SetResourceReference(StyleProperty, "ToggleSwitchStyle"); toggle.VerticalAlignment = VerticalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(toggle, title);
        toggle.Click += (_, _) => { if (!_downloadsLoading) clicked(); };
        Grid.SetColumn(toggle, 1); grid.Children.Add(copy); grid.Children.Add(toggle);
        var border = new Border { Child = grid }; border.SetResourceReference(StyleProperty, "SettingCardBorderStyle"); return border;
    }
    private Button DownloadsButton(string text, Action action)
    {
        var button = new Button { Content = text }; button.SetResourceReference(StyleProperty, "SettingsActionBtnStyle");
        button.Click += (_, _) => action(); return button;
    }
    private void InitializeDownloadsPage()
    {
        var moduleCard = DownloadsSetting("Downloads", "Downloads folder activity and completion", _downloadsModuleSwitch,
            () => SettingsService.Instance.DownloadsEnabled = _downloadsModuleSwitch.IsChecked == true);
        var moduleGrid = (Grid)moduleCard.Child;
        moduleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var gear = DownloadsButton("⚙", () => NavigateTo("downloads")); gear.Width = 32; gear.Height = 30;
        gear.ToolTip = "Downloads module settings"; gear.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(gear, 2); moduleGrid.Children.Add(gear);
        PageModules.Children.Insert(PageModules.Children.Count - 1, moduleCard);
        ((Panel)PagePomodoroModule.Parent).Children.Add(_downloadsPage);
        var back = DownloadsButton("← Back to Modules", () => NavigateTo("modules"));
        back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 0, 0, 12); _downloadsPage.Children.Add(back);
        var heading = DownloadsLabel("Downloads Module", true); heading.FontSize = 20; heading.Margin = new Thickness(0, 0, 0, 4);
        _downloadsPage.Children.Add(heading);
        var brief = DownloadsLabel("Watches browser temporary files in your Downloads folder. Size so far and speed are estimates; the ring shows activity, not a percentage.");
        brief.Margin = new Thickness(0, 0, 0, 16); _downloadsPage.Children.Add(brief);
        _downloadsPage.Children.Add(DownloadsSetting("Enable Downloads", "Show downloading and paused files in the pod", _downloadsEnable,
            () => SettingsService.Instance.DownloadsEnabled = _downloadsEnable.IsChecked == true));
        _downloadsPage.Children.Add(DownloadsSetting("Show when a download finishes", "A green card for four seconds; click to show the file in Explorer", _downloadsFinished,
            () => SettingsService.Instance.UpdateDownloads(d => d.ShowFinished = _downloadsFinished.IsChecked == true)));
        _downloadsPage.Children.Add(DownloadsSetting("Notify when a download finishes", "Optional Windows notification, off by default", _downloadsToasts,
            () => SettingsService.Instance.UpdateDownloads(d => d.NotificationsEnabled = _downloadsToasts.IsChecked == true)));
        foreach (var text in new[] { _downloadsFolder, _downloadsStatus, _downloadsToastNote })
        { text.FontSize = 11; text.Margin = new Thickness(0, 4, 0, 6); text.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary"); }
        var folderContent = new StackPanel(); folderContent.Children.Add(DownloadsLabel("Watched folder", true));
        folderContent.Children.Add(_downloadsFolder); folderContent.Children.Add(DownloadsButton("Open", () => DownloadsModule?.OpenFolder()));
        folderContent.Children.Add(_downloadsStatus); folderContent.Children.Add(_downloadsToastNote);
        var folderCard = new Border { Child = folderContent }; folderCard.SetResourceReference(StyleProperty, "SettingCardBorderStyle");
        _downloadsPage.Children.Add(folderCard);
        _downloadsSettingsHandler = (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.Downloads) or nameof(SettingsService.DownloadsEnabled)
                or nameof(SettingsService.EnableToasts) or nameof(SettingsService.ToastDoNotDisturb)) Dispatcher.BeginInvoke(LoadDownloadsSettings);
        };
        SettingsService.Instance.PropertyChanged += _downloadsSettingsHandler;
        if (DownloadsModule is { } module)
        {
            _downloadsStatusHandler = (_, _) => { if (_downloadsPage.Visibility == Visibility.Visible) Dispatcher.BeginInvoke(RefreshDownloadsStatus); };
            module.StatusChanged += _downloadsStatusHandler;
        }
        var demosTitle = DownloadsLabel("Downloads States", true); demosTitle.Margin = new Thickness(0, 16, 0, 6); PageDemo.Children.Add(demosTitle);
        var demos = new WrapPanel { Margin = new Thickness(-3) };
        foreach (var kind in Enum.GetValues<DownloadsDemoKind>())
        {
            var button = DownloadsButton(kind.ToString(), () => DownloadsModule?.ShowDemo(kind));
            button.Width = 158; button.Margin = new Thickness(3); demos.Children.Add(button);
        }
        PageDemo.Children.Add(demos);
    }
    private void LoadDownloadsSettings()
    {
        _downloadsLoading = true;
        var s = SettingsService.Instance;
        _downloadsModuleSwitch.IsChecked = _downloadsEnable.IsChecked = s.DownloadsEnabled;
        _downloadsFinished.IsChecked = s.Downloads.ShowFinished; _downloadsToasts.IsChecked = s.Downloads.NotificationsEnabled;
        _downloadsToastNote.Text = !s.EnableToasts || s.ToastDoNotDisturb ? "Notifications are disabled in General settings or Do not disturb." : "File names stay on this device. Privacy mode hides names in the pod and notifications.";
        RefreshDownloadsStatus(); _downloadsLoading = false;
    }
    private void RefreshDownloadsStatus()
    {
        var module = DownloadsModule;
        _downloadsFolder.Text = string.IsNullOrEmpty(module?.Folder) ? KnownFolders.Downloads : module.Folder;
        _downloadsStatus.Text = module == null ? "Unavailable" : $"{module.Status} · {module.Snapshot.LiveCount} active";
    }
    private void DisposeDownloadsPage()
    {
        if (_downloadsSettingsHandler != null) SettingsService.Instance.PropertyChanged -= _downloadsSettingsHandler;
        if (_downloadsStatusHandler != null && DownloadsModule is { } module) module.StatusChanged -= _downloadsStatusHandler;
    }
}
