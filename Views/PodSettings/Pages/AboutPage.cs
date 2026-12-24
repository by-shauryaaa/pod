using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Utils;
using AgyPet.Modules.Calendar;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class AboutPage : SettingsPage
{
    public override string Id => "about";

    private static FontFamily GeistFont
    {
        get
        {
            if (Application.Current != null && Application.Current.TryFindResource("Geist") is FontFamily ff)
            {
                return ff;
            }
            return new FontFamily("Geist, Segoe UI");
        }
    }

    private readonly Action<string> _navigate;
    private readonly StackPanel _mainStack;

    // Controls
    private TextBlock _configPathTb = null!;
    private FrameworkElement? _dictationRow, _dictationModelRow, _dictationLookRow, _dictationKeepRow, _dictationMusicRow;
    private Border? _dictationModel, _dictationLook;
    private CheckBox? _dictationSwitch, _dictationKeep, _dictationMusic;
    private CheckBox _devModeSwitch = null!;
    private UIElement? _stopPreviewRow;
    private Border _advancedCard = null!;

    private PropertyChangedEventHandler? _settingsHandler;
    private bool _loading;

    public AboutPage(Action<string> navigate)
    {
        _navigate = navigate;

        _mainStack = SettingsUi.Page("About & updates", null);
        Content = _mainStack;

        BuildHeroSection();
        BuildUpdatesSection();
        BuildLinksSection();
        BuildAdvancedSection();
    }

    private void BuildHeroSection()
    {
        var heroBorder = new Border
        {
            CornerRadius = new CornerRadius(20),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18),
            Margin = new Thickness(0, 0, 0, 18)
        };
        heroBorder.SetResourceReference(BackgroundProperty, "Ps.Hero");
        heroBorder.SetResourceReference(BorderBrushProperty, "Ps.CardBorder");

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // 64 × 64 tile
        var tile = new Border
        {
            Width = 64,
            Height = 64,
            CornerRadius = new CornerRadius(20),
            Margin = new Thickness(0, 0, 18, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        tile.SetResourceReference(BackgroundProperty, "Ps.BrandTile");

        var tileTb = new TextBlock
        {
            Text = "pod",
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            FontFamily = GeistFont,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        tileTb.SetResourceReference(TextBlock.ForegroundProperty, "Ps.BrandTileText");
        tile.Child = tileTb;
        Grid.SetColumn(tile, 0);
        grid.Children.Add(tile);

        // Version & update status
        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        string version = UpdateCheck.Label;
        var versionTb = SettingsUi.CreateTextBlock($"pod {version}", 20, FontWeights.Bold, "Ps.Text");
        textStack.Children.Add(versionTb);

        var updateLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        var infoIcon = new System.Windows.Shapes.Path
        {
            Data = SettingsIcons.Info,
            Width = 18,
            Height = 18,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        };
        infoIcon.SetResourceReference(System.Windows.Shapes.Path.FillProperty, "Ps.TextSecondary");
        _updateTb = SettingsUi.CreateTextBlock("", 13, FontWeights.Medium, "Ps.TextSecondary");
        _updateTb.VerticalAlignment = VerticalAlignment.Center;
        _downloadBtn = SettingsUi.Button("Download", OpenDownload, "Download the new version", SettingsIcons.OpenInNew);
        _downloadBtn.Height = 28;
        _downloadBtn.Margin = new Thickness(10, 0, 0, 0);
        updateLine.Children.Add(infoIcon);
        updateLine.Children.Add(_updateTb);
        updateLine.Children.Add(_downloadBtn);
        textStack.Children.Add(updateLine);

        Grid.SetColumn(textStack, 1);
        grid.Children.Add(textStack);

        _checkBtn = SettingsUi.ButtonPrimary("Check now", CheckNow, "Check for updates now", SettingsIcons.Refresh);
        _checkBtn.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_checkBtn, 2);
        grid.Children.Add(_checkBtn);
        ShowUpdateStatus(null);

        heroBorder.Child = grid;
        _mainStack.Children.Add(heroBorder);
    }

    private TextBlock _updateTb = null!;
    private System.Windows.Controls.Button _downloadBtn = null!;
    private System.Windows.Controls.Button _checkBtn = null!;
    private bool _checking;

    // A fresh result, or (null) what the last check found.
    private void ShowUpdateStatus(UpdateCheck.Result? result)
    {
        var c = SettingsService.Instance.CurrentConfig;
        bool available = result?.Outcome == UpdateCheck.Outcome.Available
            || (result == null && UpdateCheck.IsNewer(c.LatestVersion));
        _downloadBtn.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        if (_checking) _updateTb.Text = "Checking…";
        else if (available) _updateTb.Text = $"pod {result?.Version ?? c.LatestVersion} is available";
        else if (result?.Outcome == UpdateCheck.Outcome.Failed) _updateTb.Text = result.Problem ?? "Couldn't check for updates.";
        else if (c.LastUpdateCheckUtc is { } last) _updateTb.Text = $"Up to date · checked {last.ToLocalTime():d MMM, t}";
        else _updateTb.Text = "Not checked yet";
    }

    private async void CheckNow()
    {
        if (_checking) return;
        _checking = true;
        _checkBtn.IsEnabled = false;
        ShowUpdateStatus(null);
        UpdateCheck.Result result;
        try { result = await UpdateCheck.CheckAsync(); }
        finally { _checking = false; _checkBtn.IsEnabled = true; }
        ShowUpdateStatus(result);
    }

    private void OpenDownload() =>
        OpenUrl(SettingsService.Instance.CurrentConfig.LatestVersionUrl ?? GoogleSetupGuide.HomepageUrl);

    private void BuildUpdatesSection()
    {
        var autoUpdateSwitch = SettingsUi.Row(
            "Check for updates automatically",
            "Once a day, from the pod website. pod never installs anything by itself.",
            SettingsUi.Switch(SettingsService.Instance.CheckForUpdates, on =>
            {
                SettingsService.Instance.CheckForUpdates = on;
                if (on) UpdateCheck.RunDailyIfDue();
            }, "Check for updates automatically"));

        var card = SettingsUi.Card(autoUpdateSwitch);
        var sec = SettingsUi.Section("UPDATES", card);
        sec.Tag = "updates";
        _mainStack.Children.Add(sec);
    }

    private void BuildLinksSection()
    {
        var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 18) };

        var webBtn = SettingsUi.Button("Website", () => OpenUrl(GoogleSetupGuide.HomepageUrl), "Visit pod website", SettingsIcons.OpenInNew);
        webBtn.Margin = new Thickness(0, 0, 10, 8);
        wrap.Children.Add(webBtn);

        var privacyBtn = SettingsUi.Button("Privacy policy", () => OpenUrl(GoogleSetupGuide.PrivacyPolicyUrl), "View privacy policy", SettingsIcons.OpenInNew);
        privacyBtn.Margin = new Thickness(0, 0, 10, 8);
        wrap.Children.Add(privacyBtn);

        var reportBtn = SettingsUi.Button("Report a problem", () => OpenUrl(GoogleSetupGuide.ReportProblemUrl), "Report a problem", SettingsIcons.OpenInNew);
        reportBtn.Margin = new Thickness(0, 0, 10, 8);
        wrap.Children.Add(reportBtn);

        string licensesPath = System.IO.Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-LICENSES");
        var licensesBtn = SettingsUi.Button("Licences", () =>
        {
            if (File.Exists(licensesPath))
            {
                OpenExternal(licensesPath);
            }
        }, "View third-party licences");
        licensesBtn.IsEnabled = File.Exists(licensesPath);
        licensesBtn.Margin = new Thickness(0, 0, 10, 8);
        wrap.Children.Add(licensesBtn);

        var sec = SettingsUi.Section("LINKS", wrap);
        sec.Tag = "links";
        _mainStack.Children.Add(sec);
    }

    private void BuildAdvancedSection()
    {
        // Settings file
        string configPath = PetConfig.GetConfigPath();
        _configPathTb = SettingsUi.CreateTextBlock(configPath, 12, FontWeights.Medium, "Ps.TextSecondary");

        var openConfigBtn = SettingsUi.Button("Open", () =>
        {
            try
            {
                string path = PetConfig.GetConfigPath();
                if (!File.Exists(path)) PetConfig.Save(SettingsService.Instance.CurrentConfig);
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                var win = Window.GetWindow(this);
                MessageBox.Show(win, $"Could not open configuration file: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }, "Open settings file");

        var showConfigBtn = SettingsUi.Button("Show in folder", () =>
        {
            try
            {
                string path = PetConfig.GetConfigPath();
                if (!File.Exists(path)) PetConfig.Save(SettingsService.Instance.CurrentConfig);
                Process.Start("explorer.exe", $"/select,\"{path}\"");
            }
            catch (Exception ex)
            {
                var win = Window.GetWindow(this);
                MessageBox.Show(win, $"Could not show folder: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }, "Show settings file in folder");

        var configRow = SettingsUi.Row("Settings file", _configPathTb, openConfigBtn, showConfigBtn);

        // Error logs
        var showLogsBtn = SettingsUi.Button("Show in folder", () =>
        {
            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string dir = System.IO.Path.Combine(appData, "agPod");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                var win = Window.GetWindow(this);
                MessageBox.Show(win, $"Could not open logs folder: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }, "Show error logs folder");

        var logsRow = SettingsUi.Row("Error logs", "Crash reports and logs", showLogsBtn);

        // Developer mode
        _devModeSwitch = (CheckBox)SettingsUi.Switch(SettingsService.Instance.DeveloperMode, on =>
        {
            if (_loading) return;
            SettingsService.Instance.DeveloperMode = on;
            UpdateDevModeRows();
        }, "Developer mode");

        var devModeRow = SettingsUi.Row(
            "Developer mode",
            "Shows \"Preview states\" on each mod's page",
            _devModeSwitch);

        // Dictation has no page of its own until it's further along.
        _dictationSwitch = (CheckBox)SettingsUi.Switch(SettingsService.Instance.DictationEnabled, on =>
        {
            if (!_loading) SettingsService.Instance.DictationEnabled = on;
        }, "Dictation (early test)");
        _dictationRow = SettingsUi.Row("Dictation (early test)",
            "Hold Caps Lock to talk, or double-tap it for hands-free. Shift + Caps Lock switches capitals",
            _dictationSwitch);
        var models = AgyPet.Modules.Dictation.ModelStore.All;
        _dictationModel = SettingsUi.Segmented(models.Select(m => (m.Id, m.Name)).ToArray(), SettingsService.Instance.Dictation.Model, id =>
        {
            if (!_loading) SettingsService.Instance.UpdateDictation(d => d.Model = id);
        }, "Dictation speech model");
        var missing = models.Where(m => AgyPet.Modules.Dictation.ModelStore.Find(m) == null).Select(m => m.Name).ToList();
        _dictationModelRow = SettingsUi.Row("Dictation speech model",
            missing.Count == 0 ? "The test window shows your last text and which model wrote it" : $"Not on this PC yet, so it can't start: {string.Join(", ", missing)}",
            _dictationModel, SettingsUi.Button("Open test window", AgyPet.Views.DictationTestWindow.Open));

        _dictationLook = SettingsUi.Segmented(new[] { (DictationLook.BigMouth, "Big mouth"), (DictationLook.Lines, "Lines") }, SettingsService.Instance.Dictation.Look, look =>
        {
            if (!_loading) SettingsService.Instance.UpdateDictation(d => d.Look = look);
        }, "Dictation look");
        _dictationLookRow = SettingsUi.Row("Dictation look", "What the card shows while you talk", _dictationLook);

        _dictationMusic = (CheckBox)SettingsUi.Switch(SettingsService.Instance.Dictation.PauseMusic, on =>
        {
            if (!_loading) SettingsService.Instance.UpdateDictation(d => d.PauseMusic = on);
        }, "Pause music while you dictate");
        _dictationMusicRow = SettingsUi.Row("Pause music while you dictate", "Plays again when your text is in. Videos too", _dictationMusic);

        _dictationKeep = (CheckBox)SettingsUi.Switch(SettingsService.Instance.Dictation.KeepRecordings, on =>
        {
            if (!_loading) SettingsService.Instance.UpdateDictation(d => d.KeepRecordings = on);
        }, "Keep recent recordings");
        _dictationKeepRow = SettingsUi.Row("Keep recent recordings",
            $"Your last {AgyPet.Modules.Dictation.Recordings.Most} dictations, only on this PC. Turning it off deletes them",
            _dictationKeep, SettingsUi.Button("Open folder", OpenRecordings));

        // Stop preview button
        var stopBtn = SettingsUi.Button("Stop", () =>
        {
            DemoControl.StopAll();
        }, "Stop preview");

        _stopPreviewRow = SettingsUi.Row("Stop preview", "Return the pod to live state", stopBtn);

        // Reset settings
        var resetBtn = SettingsUi.ButtonDanger("Reset…", OnResetSettings, "Reset settings to defaults");
        var resetRow = SettingsUi.Row("Reset settings", "Keeps your mods and accounts", resetBtn);

        _advancedCard = SettingsUi.Card(configRow, logsRow, devModeRow, _dictationRow, _dictationLookRow, _dictationMusicRow, _dictationModelRow, _dictationKeepRow, _stopPreviewRow, resetRow);
        UpdateDevModeRows();

        var sec = SettingsUi.Section("ADVANCED", _advancedCard);
        sec.Tag = "advanced";
        _mainStack.Children.Add(sec);
    }

    private static void OpenRecordings()
    {
        string folder = AgyPet.Modules.Dictation.Recordings.Folder;
        System.IO.Directory.CreateDirectory(folder);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
    }

    private void UpdateDevModeRows()
    {
        foreach (var row in new[] { _dictationRow, _dictationLookRow, _dictationMusicRow, _dictationModelRow, _dictationKeepRow })
            if (row != null) row.Visibility = SettingsService.Instance.DeveloperMode ? Visibility.Visible : Visibility.Collapsed;
        if (_stopPreviewRow != null)
        {
            _stopPreviewRow.Visibility = SettingsService.Instance.DeveloperMode ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void OnResetSettings()
    {
        var win = Window.GetWindow(this);
        var res = MessageBox.Show(win,
            "Are you sure you want to reset all settings to defaults?\n\nThis will restore default window position, opacity and options, but keeps your mods and accounts.",
            "Reset Settings",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (res == MessageBoxResult.Yes)
        {
            SettingsService.Instance.ResetToDefaults();
            OnSettingsReload();
            MessageBox.Show(win, "Settings restored to defaults.", "Reset Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private static void OpenUrl(string url) => OpenExternal(url);

    private static void OpenExternal(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
        }
    }

    public override void Load()
    {
        _settingsHandler = (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.DeveloperMode))
            {
                Dispatcher.BeginInvoke(OnSettingsReload);
            }
        };
        SettingsService.Instance.PropertyChanged += _settingsHandler;
        OnSettingsReload();
    }

    private void OnSettingsReload()
    {
        _loading = true;
        try
        {
            _configPathTb.Text = PetConfig.GetConfigPath();
            _devModeSwitch.IsChecked = SettingsService.Instance.DeveloperMode;
            if (_dictationSwitch != null) _dictationSwitch.IsChecked = SettingsService.Instance.DictationEnabled;
            if (_dictationMusic != null) _dictationMusic.IsChecked = SettingsService.Instance.Dictation.PauseMusic;
            if (_dictationKeep != null) _dictationKeep.IsChecked = SettingsService.Instance.Dictation.KeepRecordings;
            if (_dictationLook != null) SettingsUi.UpdateSegmented(_dictationLook, SettingsService.Instance.Dictation.Look);
            if (_dictationModel != null) SettingsUi.UpdateSegmented(_dictationModel, SettingsService.Instance.Dictation.Model);
            UpdateDevModeRows();
        }
        finally
        {
            _loading = false;
        }
    }

    public override void Dispose()
    {
        if (_settingsHandler != null)
        {
            SettingsService.Instance.PropertyChanged -= _settingsHandler;
            _settingsHandler = null;
        }
    }
}
