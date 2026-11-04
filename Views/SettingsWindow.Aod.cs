using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Minis;

namespace AgyPet.Views;

// AOD page (docs/aod-plan.md, docs/standard-mods-plan.md §1.2, §9, §10).
// Enable on top; trigger, minis and mini options inline below.
public partial class SettingsWindow
{
    public static readonly (AodTrigger Trigger, string Label)[] AodTriggerChoices =
    {
        (AodTrigger.Always, "Always show"),
        (AodTrigger.TrayIcon, "Click the tray icon"),
        (AodTrigger.TopCentre, "Touch the top centre of the screen")
    };

    private readonly StackPanel _aodPage = new() { Visibility = Visibility.Collapsed };
    private readonly StackPanel _aodOptions = new();
    private readonly StackPanel _aodMinis = new();
    private readonly CheckBox _aodEnable = new();
    private readonly ComboBox _aodTrigger = new() { Width = 230, VerticalAlignment = VerticalAlignment.Center };
    private PropertyChangedEventHandler? _aodSettingsHandler;
    private bool _aodLoading;
    private string? _expandedMiniOptionsId;

    // Exposed for the UI test.
    public CheckBox AodEnableSwitch => _aodEnable;
    public ComboBox AodTriggerBox => _aodTrigger;
    public bool AodOptionsEnabled => _aodOptions.IsEnabled;
    public IEnumerable<CheckBox> AodMiniSwitches => _aodMinis.Children.OfType<Border>()
        .Select(b => ((Grid)b.Child).Children.OfType<CheckBox>().First());
    public string? ExpandedMiniOptionsId => _expandedMiniOptionsId;
    public Button? GetMiniGearButton(string miniId) =>
        _aodMinis.Children.OfType<Border>()
            .SelectMany(b => ((Grid)b.Child).Children.OfType<Button>())
            .FirstOrDefault(b => b.ToolTip is string s && s.StartsWith(MiniRegistry.Get(miniId)?.MiniName ?? ""));
    public StackPanel? ActiveMiniOptionsPanel =>
        _aodMinis.Children.OfType<StackPanel>().FirstOrDefault();
    public MiniView? ActiveMiniOptionsPreview =>
        ActiveMiniOptionsPanel?.Children.OfType<Border>().FirstOrDefault()?.Child as MiniView;

    private void InitializeAodPage()
    {
        ((Panel)PageGeneral.Parent).Children.Add(_aodPage);

        var heading = DownloadsLabel("Always-on display", true); heading.FontSize = 20; heading.Margin = new Thickness(0, 0, 0, 4);
        _aodPage.Children.Add(heading);
        var brief = ScrobblerNote("When no module has anything to show, the pod becomes a slim row of minis instead of disappearing. "
            + "Any module card that appears takes its place.");
        brief.Margin = new Thickness(0, 0, 0, 16); _aodPage.Children.Add(brief);

        _aodPage.Children.Add(DownloadsSetting("Enable AOD", "Show minis while the pod would otherwise be hidden", _aodEnable,
            () => SettingsService.Instance.AodEnabled = _aodEnable.IsChecked == true));

        foreach (var (_, label) in AodTriggerChoices) _aodTrigger.Items.Add(new ComboBoxItem { Content = label });
        _aodTrigger.SelectionChanged += (_, _) =>
        {
            if (_aodLoading || _aodTrigger.SelectedIndex < 0) return;
            var trigger = AodTriggerChoices[_aodTrigger.SelectedIndex].Trigger;
            SettingsService.Instance.UpdateAod(a => a.Trigger = trigger);
        };
        System.Windows.Automation.AutomationProperties.SetName(_aodTrigger, "AOD trigger");
        var triggerGrid = new Grid(); triggerGrid.ColumnDefinitions.Add(new ColumnDefinition());
        triggerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var triggerCopy = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        triggerCopy.Children.Add(DownloadsLabel("Trigger", true));
        triggerCopy.Children.Add(DownloadsLabel("When the AOD shows. With the tray icon or the top centre it floats down, then goes back up a few seconds after the pointer leaves."));
        Grid.SetColumn(_aodTrigger, 1); triggerGrid.Children.Add(triggerCopy); triggerGrid.Children.Add(_aodTrigger);
        _aodOptions.Children.Add(ScrobblerCard(triggerGrid));

        var minisTitle = DownloadsLabel("Minis", true); minisTitle.Margin = new Thickness(0, 16, 0, 2); _aodOptions.Children.Add(minisTitle);
        var minisBrief = ScrobblerNote("Choose which minis the AOD shows. More modules will offer minis later.");
        minisBrief.Margin = new Thickness(0, 0, 0, 6); _aodOptions.Children.Add(minisBrief);
        _aodOptions.Children.Add(_aodMinis);
        _aodPage.Children.Add(_aodOptions);

        _aodSettingsHandler = (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.Aod) or nameof(SettingsService.AodEnabled)
                or nameof(SettingsService.ScreenshotsEnabled) or nameof(SettingsService.DownloadsEnabled)
                or null or "") Dispatcher.BeginInvoke(LoadAodSettings);
        };
        SettingsService.Instance.PropertyChanged += _aodSettingsHandler;
    }

    private void LoadAodSettings()
    {
        _aodLoading = true;
        var settings = SettingsService.Instance.Aod;
        _aodEnable.IsChecked = settings.Enabled;
        _aodTrigger.SelectedIndex = Math.Max(0, Array.FindIndex(AodTriggerChoices, c => c.Trigger == settings.Trigger));
        _aodOptions.IsEnabled = settings.Enabled;
        _aodOptions.Opacity = settings.Enabled ? 1.0 : 0.5;

        _aodMinis.Children.Clear();
        foreach (var group in MiniRegistry.ActiveGroups)
        {
            if (group.Minis.Count == 0) continue;
            var header = DownloadsLabel(group.Title, true);
            header.FontSize = 12;
            header.Margin = new Thickness(0, 10, 0, 4);
            _aodMinis.Children.Add(header);

            foreach (var provider in group.Minis)
            {
                string id = provider.MiniId;
                bool isMiniOn = settings.IsMiniEnabled(id, provider.DefaultEnabled);
                var toggle = new CheckBox { IsChecked = isMiniOn };
                var settingBorder = DownloadsSetting(provider.MiniName, provider.MiniDescription, toggle, () =>
                {
                    if (_aodLoading) return;
                    bool on = toggle.IsChecked == true;
                    SettingsService.Instance.UpdateAod(a => a.Minis[id] = on);
                });

                if (provider.MiniOptions.Count > 0)
                {
                    var grid = (Grid)settingBorder.Child;
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var gear = DownloadsButton("⚙", () =>
                    {
                        _expandedMiniOptionsId = _expandedMiniOptionsId == id ? null : id;
                        LoadAodSettings();
                    });
                    gear.Width = 32; gear.Height = 30;
                    gear.ToolTip = $"{provider.MiniName} options";
                    gear.Margin = new Thickness(12, 0, 0, 0);
                    gear.IsEnabled = settings.Enabled && isMiniOn;
                    gear.Opacity = (settings.Enabled && isMiniOn) ? 1.0 : 0.5;
                    System.Windows.Automation.AutomationProperties.SetName(gear, $"{provider.MiniName} options");
                    Grid.SetColumn(gear, 2);
                    grid.Children.Add(gear);
                }

                _aodMinis.Children.Add(settingBorder);

                if (_expandedMiniOptionsId == id && provider.MiniOptions.Count > 0)
                {
                    _aodMinis.Children.Add(CreateMiniOptionsPanel(provider, settings, isMiniOn));
                }
            }
        }
        _aodLoading = false;
    }

    private StackPanel CreateMiniOptionsPanel(IMiniProvider provider, AodSettings settings, bool isMiniOn)
    {
        string id = provider.MiniId;
        var panel = new StackPanel { Margin = new Thickness(16, 6, 0, 12) };

        // 100% Live preview on 32-high black shell (§9.3)
        var previewShell = new Border
        {
            Height = 32,
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(4, 3, 4, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10)
        };
        var preview = new MiniView(provider);
        preview.Apply(provider.MiniPresentation);
        previewShell.Child = preview;
        panel.Children.Add(previewShell);

        var validationError = new TextBlock
        {
            FontSize = 11,
            Margin = new Thickness(0, 0, 0, 6),
            Visibility = Visibility.Collapsed
        };
        validationError.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
        panel.Children.Add(validationError);

        var currentValues = new Dictionary<string, string>();
        foreach (var opt in provider.MiniOptions)
        {
            if (opt is MiniToggleOption to)
                currentValues[opt.Key] = settings.GetToggle(id, to) ? "true" : "false";
            else if (opt is MiniChoiceOption co)
                currentValues[opt.Key] = settings.GetChoice(id, co);
        }

        var controlRows = new List<(MiniOption Option, FrameworkElement Element)>();

        void UpdateDependentState()
        {
            if (id == DateTimeMini.Id)
            {
                bool showDate = currentValues.TryGetValue("showDate", out string? sd) && sd != "false";
                bool showTime = currentValues.TryGetValue("showTime", out string? st) && st != "false";

                foreach (var (opt, elem) in controlRows)
                {
                    if (opt.Key == "dateFormat")
                    {
                        elem.IsEnabled = showDate;
                        elem.Opacity = showDate ? 1.0 : 0.5;
                    }
                    else if (opt.Key == "timeFormat")
                    {
                        elem.IsEnabled = showTime;
                        elem.Opacity = showTime ? 1.0 : 0.5;
                    }
                    else if (opt.Key == "order")
                    {
                        bool both = showDate && showTime;
                        elem.IsEnabled = both;
                        elem.Opacity = both ? 1.0 : 0.5;
                    }
                }
            }
        }

        foreach (var opt in provider.MiniOptions)
        {
            if (opt is MiniToggleOption toggleOpt)
            {
                var toggle = new CheckBox { IsChecked = currentValues[opt.Key] == "true" };
                var row = DownloadsSetting(toggleOpt.Label, toggleOpt.Description ?? "", toggle, () =>
                {
                    string oldVal = currentValues[opt.Key];
                    string newVal = toggle.IsChecked == true ? "true" : "false";
                    currentValues[opt.Key] = newVal;
                    string? err = provider.ValidateMiniOptions(currentValues);
                    if (err != null)
                    {
                        currentValues[opt.Key] = oldVal;
                        toggle.IsChecked = oldVal == "true";
                        validationError.Text = err;
                        validationError.Visibility = Visibility.Visible;
                        return;
                    }
                    validationError.Visibility = Visibility.Collapsed;
                    SettingsService.Instance.UpdateAod(a =>
                    {
                        if (!a.MiniOptions.TryGetValue(id, out var map)) a.MiniOptions[id] = map = new();
                        map[opt.Key] = newVal;
                    });
                    preview.Apply(provider.MiniPresentation);
                    UpdateDependentState();
                });
                controlRows.Add((opt, row));
                panel.Children.Add(row);
            }
            else if (opt is MiniChoiceOption choiceOpt)
            {
                var combo = new ComboBox { Width = 230, VerticalAlignment = VerticalAlignment.Center };
                foreach (var (_, label) in choiceOpt.Choices)
                    combo.Items.Add(new ComboBoxItem { Content = label });
                int selected = Math.Max(0, choiceOpt.Choices.ToList().FindIndex(c => c.Value == currentValues[opt.Key]));
                combo.SelectedIndex = selected;
                combo.SelectionChanged += (_, _) =>
                {
                    if (combo.SelectedIndex < 0) return;
                    string oldVal = currentValues[opt.Key];
                    string newVal = choiceOpt.Choices[combo.SelectedIndex].Value;
                    currentValues[opt.Key] = newVal;
                    string? err = provider.ValidateMiniOptions(currentValues);
                    if (err != null)
                    {
                        currentValues[opt.Key] = oldVal;
                        combo.SelectedIndex = Math.Max(0, choiceOpt.Choices.ToList().FindIndex(c => c.Value == oldVal));
                        validationError.Text = err;
                        validationError.Visibility = Visibility.Visible;
                        return;
                    }
                    validationError.Visibility = Visibility.Collapsed;
                    SettingsService.Instance.UpdateAod(a =>
                    {
                        if (!a.MiniOptions.TryGetValue(id, out var map)) a.MiniOptions[id] = map = new();
                        map[opt.Key] = newVal;
                    });
                    preview.Apply(provider.MiniPresentation);
                    UpdateDependentState();
                };
                System.Windows.Automation.AutomationProperties.SetName(combo, choiceOpt.Label);

                var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var copy = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
                copy.Children.Add(DownloadsLabel(choiceOpt.Label, true));
                if (!string.IsNullOrEmpty(choiceOpt.Description)) copy.Children.Add(DownloadsLabel(choiceOpt.Description));
                Grid.SetColumn(combo, 1);
                grid.Children.Add(copy); grid.Children.Add(combo);
                var card = ScrobblerCard(grid);
                controlRows.Add((opt, card));
                panel.Children.Add(card);
            }
        }

        UpdateDependentState();

        panel.IsEnabled = settings.Enabled && isMiniOn;
        panel.Opacity = (settings.Enabled && isMiniOn) ? 1.0 : 0.5;

        return panel;
    }

    private void DisposeAodPage()
    {
        if (_aodSettingsHandler != null) SettingsService.Instance.PropertyChanged -= _aodSettingsHandler;
    }
}
