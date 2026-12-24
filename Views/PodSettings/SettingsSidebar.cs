using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using AgyPet.Config;

namespace AgyPet.Views.PodSettings;

public sealed class SettingsSidebar : Border
{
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

    public event Action<string>? Navigated;
    public event Action<string, string?>? NavigatedWithAnchor;

    private readonly Popup _searchPopup;
    private readonly StackPanel _searchResultStack;

    private readonly Dictionary<string, (RadioButton Button, Border? TagBorder, TextBlock? TagText, Action<bool> UpdateEnabledState)> _items = new();
    private string _activePageId = "overview";
    private readonly TextBox _searchBox;

    public TextBox SearchBox => _searchBox;

    public SettingsSidebar()
    {
        Width = 232;
        Padding = new Thickness(14, 10, 12, 10);
        SetResourceReference(BackgroundProperty, "Ps.Frame");

        var mainGrid = new Grid();
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Brand
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Search
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Navigation
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

        // 1. Brand Row
        var brandRow = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        brandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        brandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var brandTile = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        brandTile.SetResourceReference(BackgroundProperty, "Ps.BrandTile");

        var brandText = new TextBlock
        {
            Text = "pod",
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            FontFamily = GeistFont,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        brandText.SetResourceReference(TextBlock.ForegroundProperty, "Ps.BrandTileText");
        brandTile.Child = brandText;
        Grid.SetColumn(brandTile, 0);
        brandRow.Children.Add(brandTile);

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var agPodTb = new TextBlock
        {
            Text = "pod",
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            FontFamily = GeistFont
        };
        agPodTb.SetResourceReference(TextBlock.ForegroundProperty, "Ps.SidebarText");

        var settingsTb = new TextBlock
        {
            Text = "Settings",
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            FontFamily = GeistFont
        };
        settingsTb.SetResourceReference(TextBlock.ForegroundProperty, "Ps.SidebarTextSecondary");

        titleStack.Children.Add(agPodTb);
        titleStack.Children.Add(settingsTb);
        Grid.SetColumn(titleStack, 1);
        brandRow.Children.Add(titleStack);

        Grid.SetRow(brandRow, 0);
        mainGrid.Children.Add(brandRow);

        // 2. Search Box
        var searchBorder = new Border
        {
            Height = 34,
            CornerRadius = new CornerRadius(17),
            Margin = new Thickness(0, 0, 0, 14),
            Padding = new Thickness(10, 0, 10, 0)
        };
        searchBorder.SetResourceReference(BackgroundProperty, "Ps.SearchBg");

        var searchGrid = new Grid();
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // icon
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // textbox
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // ctrl f hint

        var searchIcon = new Path
        {
            Data = SettingsIcons.Search,
            Width = 18,
            Height = 18,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        searchIcon.SetResourceReference(Path.FillProperty, "Ps.SidebarTextSecondary");
        Grid.SetColumn(searchIcon, 0);
        searchGrid.Children.Add(searchIcon);

        _searchBox = new TextBox
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            FontFamily = GeistFont,
            FontSize = 13,
            FontWeight = FontWeights.Medium
        };
        _searchBox.SetResourceReference(TextBox.ForegroundProperty, "Ps.SidebarText");
        AutomationProperties.SetName(_searchBox, "Search settings");
        Grid.SetColumn(_searchBox, 1);
        searchGrid.Children.Add(_searchBox);

        var hintTb = new TextBlock
        {
            Text = "Ctrl F",
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            FontFamily = GeistFont,
            VerticalAlignment = VerticalAlignment.Center
        };
        hintTb.SetResourceReference(TextBlock.ForegroundProperty, "Ps.SidebarTextSecondary");
        Grid.SetColumn(hintTb, 2);
        searchGrid.Children.Add(hintTb);

        searchBorder.Child = searchGrid;
        Grid.SetRow(searchBorder, 1);
        mainGrid.Children.Add(searchBorder);

        _searchPopup = new Popup
        {
            PlacementTarget = searchBorder,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            VerticalOffset = 4
        };

        var popupBorder = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            Width = 206,
            Effect = new DropShadowEffect
            {
                BlurRadius = 16,
                ShadowDepth = 4,
                Opacity = 0.25,
                Color = Colors.Black
            }
        };
        popupBorder.SetResourceReference(BackgroundProperty, "Ps.Card");
        popupBorder.SetResourceReference(BorderBrushProperty, "Ps.CardBorder");

        _searchResultStack = new StackPanel();
        popupBorder.Child = _searchResultStack;
        _searchPopup.Child = popupBorder;

        _searchBox.TextChanged += OnSearchTextChanged;
        _searchBox.PreviewKeyDown += OnSearchPreviewKeyDown;

        // 3. Navigation Groups in ScrollViewer
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false
        };

        var navStack = new StackPanel();

        // Group General
        navStack.Children.Add(CreateGroupLabel("GENERAL"));
        navStack.Children.Add(CreateNavItem("overview", "Overview", SettingsIcons.Overview));
        navStack.Children.Add(CreateNavItem("aod", "Always-on display", SettingsIcons.Aod));
        navStack.Children.Add(CreateNavItem("pod", "Pod & tray", SettingsIcons.PodTray));
        navStack.Children.Add(CreateNavItem("edgelight", "Edge light", SettingsIcons.EdgeLight));
        navStack.Children.Add(CreateNavItem("festive", "Festive", SettingsIcons.Festive));

        // Group Mods
        var modsLabel = CreateGroupLabel("MODS");
        modsLabel.Margin = new Thickness(10, 10, 10, 4);
        navStack.Children.Add(modsLabel);
        navStack.Children.Add(CreateModNavItem("calendar", "Calendar", SettingsIcons.Calendar, ModColors.Calendar, () => SettingsService.Instance.CalendarActive, () => !SettingsService.Instance.CalendarAvailable));
        navStack.Children.Add(CreateModNavItem("music", "Music", SettingsIcons.Music, ModColors.Music, () => SettingsService.Instance.MusicEnabled));
        navStack.Children.Add(CreateModNavItem("pomodoro", "Pomodoro", SettingsIcons.Pomodoro, ModColors.Pomodoro, () => SettingsService.Instance.PomodoroEnabled));
        navStack.Children.Add(CreateModNavItem("screenshots", "Screenshots", SettingsIcons.Screenshots, ModColors.Screenshots, () => SettingsService.Instance.ScreenshotsEnabled));
        navStack.Children.Add(CreateModNavItem("downloads", "Downloads", SettingsIcons.Downloads, ModColors.Downloads, () => SettingsService.Instance.DownloadsEnabled));
        navStack.Children.Add(CreateModNavItem("dictation", "Dictation", SettingsIcons.Dictation, ModColors.Dictation, () => SettingsService.Instance.DictationActive));
        navStack.Children.Add(CreateModNavItem("captiveportal", "Wi-Fi sign-in", SettingsIcons.Wifi, ModColors.Wifi, () => SettingsService.Instance.CaptivePortalEnabled));
        navStack.Children.Add(CreateModNavItem("weather", "Weather", SettingsIcons.Weather, ModColors.Weather, () => false, () => true));
        navStack.Children.Add(CreateModNavItem("antigravity", "Antigravity", SettingsIcons.Antigravity, ModColors.Antigravity, () => SettingsService.Instance.EnableAntigravity));

        // Group System
        var systemLabel = CreateGroupLabel("SYSTEM");
        systemLabel.Margin = new Thickness(10, 10, 10, 4);
        navStack.Children.Add(systemLabel);
        navStack.Children.Add(CreateNavItem("privacy", "Privacy & data", SettingsIcons.Privacy));
        navStack.Children.Add(CreateNavItem("about", "About & updates", SettingsIcons.About));

        scroll.Content = navStack;
        Grid.SetRow(scroll, 2);
        mainGrid.Children.Add(scroll);

        // 4. Footer
        var version = AgyPet.Utils.UpdateCheck.Label;
        var footerTb = new TextBlock
        {
            Text = $"Version {version}",
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            FontFamily = GeistFont,
            Margin = new Thickness(10, 10, 0, 0)
        };
        footerTb.SetResourceReference(TextBlock.ForegroundProperty, "Ps.SidebarTextSecondary");
        Grid.SetRow(footerTb, 3);
        mainGrid.Children.Add(footerTb);

        Child = mainGrid;

        UpdateModStates();
    }

    private static TextBlock CreateGroupLabel(string text)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            FontFamily = GeistFont,
            Padding = new Thickness(10, 6, 10, 4)
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "Ps.SidebarTextSecondary");
        return tb;
    }

    private RadioButton CreateNavItem(string pageId, string title, Geometry icon)
    {
        var rb = new ClickableChoice
        {

            Style = null,
            GroupName = "SidebarNav",
            Tag = pageId,
            Margin = new Thickness(0, 1, 0, 1)
        };
        AutomationProperties.SetName(rb, title);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var iconPath = new Path
        {
            Data = icon,
            Width = 17,
            Height = 17,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        // The row's own colour, which turns over when the row is selected.
        iconPath.SetBinding(Path.FillProperty, new System.Windows.Data.Binding(nameof(rb.Foreground)) { Source = rb });
        Grid.SetColumn(iconPath, 0);
        grid.Children.Add(iconPath);

        var titleTb = new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            FontFamily = GeistFont,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0)
        };
        Grid.SetColumn(titleTb, 1);
        grid.Children.Add(titleTb);

        rb.SetResourceReference(RadioButton.StyleProperty, "PsNavItem");
        rb.Content = grid;
        rb.Click += (_, _) =>
        {
            if (rb.IsChecked == true)
            {
                _activePageId = pageId;
                Navigated?.Invoke(pageId);
            }
        };

        _items[pageId] = (rb, null, null, _ => { });
        return rb;
    }

    private RadioButton CreateModNavItem(string pageId, string title, Geometry icon, Color color, Func<bool> isEnabled, Func<bool>? isSoon = null)
    {
        var rb = new ClickableChoice
        {

            Style = null,
            GroupName = "SidebarNav",
            Tag = pageId,
            Margin = new Thickness(0, 1, 0, 1)
        };
        AutomationProperties.SetName(rb, title);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var chip = SettingsUi.ModChip(color, icon, 26);
        Grid.SetColumn(chip, 0);
        grid.Children.Add(chip);

        var titleTb = new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            FontFamily = GeistFont,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 4, 0)
        };
        Grid.SetColumn(titleTb, 1);
        grid.Children.Add(titleTb);

        // Tag: Off or Soon
        var tagBorder = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(5, 1, 5, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0),
            Visibility = Visibility.Collapsed
        };
        tagBorder.SetResourceReference(Border.BackgroundProperty, "Ps.TagBg");

        var tagTb = new TextBlock
        {
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            FontFamily = GeistFont
        };
        tagTb.SetResourceReference(TextBlock.ForegroundProperty, "Ps.TagText");
        tagBorder.Child = tagTb;
        Grid.SetColumn(tagBorder, 2);
        grid.Children.Add(tagBorder);

        rb.SetResourceReference(RadioButton.StyleProperty, "PsNavItem");
        rb.Content = grid;
        rb.Click += (_, _) =>
        {
            if (rb.IsChecked == true)
            {
                _activePageId = pageId;
                Navigated?.Invoke(pageId);
            }
        };

        void UpdateState(bool isSelected)
        {
            if (isSoon?.Invoke() == true)
            {
                tagTb.Text = "Soon";
                tagBorder.Visibility = Visibility.Visible;
                rb.Opacity = isSelected ? 1.0 : 0.55;
            }
            else
            {
                bool on = isEnabled();
                if (!on)
                {
                    tagTb.Text = "Off";
                    tagBorder.Visibility = Visibility.Visible;
                    rb.Opacity = isSelected ? 1.0 : 0.55;
                }
                else
                {
                    tagBorder.Visibility = Visibility.Collapsed;
                    rb.Opacity = 1.0;
                }
            }
        }

        _items[pageId] = (rb, tagBorder, tagTb, UpdateState);
        return rb;
    }

    public void SelectPage(string pageId)
    {
        _activePageId = pageId;
        if (_items.TryGetValue(pageId, out var item))
        {
            item.Button.IsChecked = true;
        }
        UpdateModStates();
    }

    public void UpdateModStates()
    {
        if (_items.TryGetValue("dictation", out var dictation))
            dictation.Button.Visibility = SettingsService.Instance.DictationAvailable ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (pageId, item) in _items)
        {
            bool isSelected = string.Equals(pageId, _activePageId, StringComparison.OrdinalIgnoreCase);
            item.UpdateEnabledState(isSelected);
        }
    }
    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        string q = _searchBox.Text.Trim();
        if (string.IsNullOrEmpty(q))
        {
            _searchPopup.IsOpen = false;
            return;
        }

        var matches = SettingsSearchIndex.Available
            .Where(entry =>
            {
                string pageName = GetPageName(entry.PageId);
                return entry.Text.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || pageName.Contains(q, StringComparison.OrdinalIgnoreCase);
            })
            .Take(8)
            .ToList();

        _searchResultStack.Children.Clear();

        if (matches.Count == 0)
        {
            var noMatch = new Border
            {
                Padding = new Thickness(10, 8, 10, 8),
                IsEnabled = false
            };
            var tb = new TextBlock
            {
                Text = "No settings match",
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                FontFamily = GeistFont
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "Ps.TextSecondary");
            noMatch.Child = tb;
            _searchResultStack.Children.Add(noMatch);
        }
        else
        {
            foreach (var match in matches)
            {
                var item = CreateSearchResultItem(match.PageId, match.Anchor, match.Text);
                _searchResultStack.Children.Add(item);
            }
        }

        _searchPopup.IsOpen = true;
    }

    private FrameworkElement CreateSearchResultItem(string pageId, string? anchor, string text)
    {
        var itemBorder = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 6, 10, 6),
            Cursor = Cursors.Hand,
            Background = Brushes.Transparent
        };

        var stack = new StackPanel();
        var rowTb = new TextBlock
        {
            Text = text,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            FontFamily = GeistFont
        };
        rowTb.SetResourceReference(TextBlock.ForegroundProperty, "Ps.Text");

        var pageTb = new TextBlock
        {
            Text = GetPageName(pageId),
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            FontFamily = GeistFont,
            Margin = new Thickness(0, 1, 0, 0)
        };
        pageTb.SetResourceReference(TextBlock.ForegroundProperty, "Ps.TextSecondary");

        stack.Children.Add(rowTb);
        stack.Children.Add(pageTb);
        itemBorder.Child = stack;

        itemBorder.MouseEnter += (_, _) => itemBorder.SetResourceReference(BackgroundProperty, "Ps.NavHover");
        itemBorder.MouseLeave += (_, _) => itemBorder.Background = Brushes.Transparent;

        itemBorder.MouseLeftButtonDown += (_, _) =>
        {
            _searchPopup.IsOpen = false;
            _searchBox.Text = "";
            NavigatedWithAnchor?.Invoke(pageId, anchor);
        };

        return itemBorder;
    }

    private void OnSearchPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _searchBox.Text = "";
            _searchPopup.IsOpen = false;
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            if (_searchPopup.IsOpen && _searchResultStack.Children.Count > 0)
            {
                var firstMatch = _searchResultStack.Children.OfType<Border>().FirstOrDefault(b => b.IsEnabled && b.Cursor == Cursors.Hand);
                if (firstMatch != null)
                {
                    firstMatch.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                    {
                        RoutedEvent = UIElement.MouseLeftButtonDownEvent
                    });
                    e.Handled = true;
                }
            }
        }
    }

    private static string GetPageName(string pageId) => pageId switch
    {
        "overview" => "Overview",
        "aod" => "Always-on display",
        "pod" => "Pod & tray",
        "edgelight" => "Edge light",
        "festive" => "Festive",
        "calendar" => "Calendar",
        "music" => "Music",
        "pomodoro" => "Pomodoro",
        "screenshots" => "Screenshots",
        "downloads" => "Downloads",
        "dictation" => "Dictation",
        "captiveportal" => "Wi-Fi sign-in",
        "weather" => "Weather",
        "antigravity" => "Antigravity",
        "privacy" => "Privacy & data",
        "about" => "About & updates",
        _ => pageId
    };
}
