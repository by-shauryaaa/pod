using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Modules.Calendar;
using AgyPet.Modules.Minis;
using AgyPet.Modules.Pomodoro;
using AgyPet.State;
using AgyPet.Utils;
using AgyPet.Views.PodSettings;

namespace AgyPet.Controls;

public static class PodMenus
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

    public static ContextMenu BuildPod(MainWindow mainWindow, IPodCardModule? module)
    {
        if (Application.Current != null)
        {
            ThemeHelper.ApplyMenuTheme(Application.Current.Resources);
        }

        var menu = new ContextMenu
        {
            MinWidth = 264
        };
        menu.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuStyle");

        // 1-3. Mod header and settings (if right-clicked on a card)
        if (module != null)
        {
            var headerItem = new MenuItem
            {
                Header = module.Name.ToUpperInvariant(),
                Tag = new SolidColorBrush(ModColors.Get(module.Id))
            };
            headerItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuHeaderStyle");
            menu.Items.Add(headerItem);

            var modSettingsItem = new MenuItem
            {
                Header = $"_{module.Name} settings",
                Icon = SettingsIcons.Tune
            };
            modSettingsItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
            modSettingsItem.Click += (_, _) => mainWindow.OpenSettingsWindow(module.Id);
            menu.Items.Add(modSettingsItem);

            var sepMod = new Separator();
            sepMod.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuSeparatorStyle");
            menu.Items.Add(sepMod);
        }

        // 4. Show always-on display
        var aodItem = new MenuItem
        {
            Header = "_Show always-on display",
            Icon = SettingsIcons.Aod
        };
        aodItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
        aodItem.IsEnabled = mainWindow.CanShowAodFromMenu;
        aodItem.Click += (_, _) => mainWindow.ShowAodFromMenu();
        menu.Items.Add(aodItem);

        // 5. All modules
        var allModsItem = new MenuItem
        {
            Header = "_All modules",
            Icon = SettingsIcons.Apps
        };
        allModsItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
        allModsItem.IsEnabled = !PodPause.IsPaused && ModuleRegistry.Modules.OfType<IPodCardModule>().Any(m => m.IsEnabled);
        allModsItem.Click += (_, _) => mainWindow.OpenModuleDrawer();
        menu.Items.Add(allModsItem);

        // 6. Privacy mode
        var privacyItem = new MenuItem
        {
            Header = "_Privacy mode",
            Icon = SettingsIcons.Shield,
            IsCheckable = true,
            IsChecked = SettingsService.Instance.PrivacyMode,
            InputGestureText = SettingsService.Instance.PrivacyHotkey ?? ""
        };
        privacyItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
        privacyItem.Click += (_, _) =>
        {
            SettingsService.Instance.PrivacyMode = !SettingsService.Instance.PrivacyMode;
        };
        menu.Items.Add(privacyItem);

        // 7. Pause / Resume the pod
        if (!PodPause.IsPaused)
        {
            var pauseItem = new MenuItem
            {
                Header = "_Pause the pod",
                Icon = SettingsIcons.PauseCircle
            };
            pauseItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");

            MenuItem CreatePauseOption(string header, Action act)
            {
                var sub = new MenuItem { Header = header };
                sub.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
                sub.Click += (_, _) => act();
                return sub;
            }

            pauseItem.Items.Add(CreatePauseOption("For 30 minutes", () => PodPause.PauseFor(TimeSpan.FromMinutes(30))));
            pauseItem.Items.Add(CreatePauseOption("For 1 hour", () => PodPause.PauseFor(TimeSpan.FromHours(1))));
            pauseItem.Items.Add(CreatePauseOption("Until tomorrow", () => PodPause.PauseUntilTomorrow()));
            pauseItem.Items.Add(CreatePauseOption("Until I turn it back on", () => PodPause.PauseIndefinitely()));
            menu.Items.Add(pauseItem);
        }
        else
        {
            var resumeItem = new MenuItem
            {
                Header = "_Resume the pod",
                Icon = SettingsIcons.PlayCircle,
                InputGestureText = PodPause.Describe()
            };
            resumeItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
            resumeItem.Click += (_, _) => PodPause.Resume();
            menu.Items.Add(resumeItem);
        }

        // 8. Separator
        var sep2 = new Separator();
        sep2.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuSeparatorStyle");
        menu.Items.Add(sep2);

        // 9. Reset position
        var resetItem = new MenuItem
        {
            Header = "_Reset position",
            Icon = SettingsIcons.RestartAlt
        };
        resetItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
        resetItem.Click += (_, _) =>
        {
            mainWindow.SnapToPreset("Top centre");
            SettingsService.Instance.PositionPreset = "Top centre";
        };
        menu.Items.Add(resetItem);

        // 10. Settings
        var settingsItem = new MenuItem
        {
            Header = "_Settings",
            Icon = SettingsIcons.Settings
        };
        settingsItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
        settingsItem.Click += (_, _) => mainWindow.OpenSettingsWindow();
        menu.Items.Add(settingsItem);

        // 11. Quit pod
        var quitItem = new MenuItem
        {
            Header = "_Quit pod",
            Icon = SettingsIcons.PowerSettingsNew
        };
        quitItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
        quitItem.Click += (_, _) => mainWindow.Close();
        menu.Items.Add(quitItem);

        return menu;
    }

    public static ContextMenu BuildTray(MainWindow mainWindow, Action openSettings, Action exitApp)
    {
        if (Application.Current != null)
        {
            ThemeHelper.ApplyMenuTheme(Application.Current.Resources);
        }

        var menu = new ContextMenu
        {
            MinWidth = 292
        };
        menu.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuStyle");

        // 1. Header block
        var headerItem = new MenuItem
        {
            Focusable = false,
            IsHitTestVisible = false
        };
        headerItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");

        var headerGrid = new Grid { Margin = new Thickness(-2, 0, 0, 0) };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var tile = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        tile.SetResourceReference(Border.BackgroundProperty, "PodMenu.Text");

        var tileTb = new TextBlock
        {
            Text = "pod",
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            FontFamily = GeistFont,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        tileTb.SetResourceReference(TextBlock.ForegroundProperty, "PodMenu.Bg");
        tile.Child = tileTb;
        Grid.SetColumn(tile, 0);
        headerGrid.Children.Add(tile);

        var headerStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleTb = new TextBlock
        {
            Text = "pod",
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            FontFamily = GeistFont
        };
        titleTb.SetResourceReference(TextBlock.ForegroundProperty, "PodMenu.Text");
        headerStack.Children.Add(titleTb);

        int modsCount = CountEnabledMods();
        string subtitleText = PodPause.IsPaused ? PodPause.Describe() : $"{modsCount} mod{(modsCount == 1 ? "" : "s")} on";
        var subTb = new TextBlock
        {
            Text = subtitleText,
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            FontFamily = GeistFont,
            Margin = new Thickness(0, 1, 0, 0)
        };
        subTb.SetResourceReference(TextBlock.ForegroundProperty, "PodMenu.TextSecondary");
        headerStack.Children.Add(subTb);
        Grid.SetColumn(headerStack, 1);
        headerGrid.Children.Add(headerStack);

        headerItem.Header = headerGrid;
        menu.Items.Add(headerItem);

        // 2. Quick actions
        var quickItem = new MenuItem
        {
            Focusable = false,
            IsHitTestVisible = true
        };
        quickItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");

        var quickGrid = new Grid { Margin = new Thickness(-6, 2, -6, 2) };
        quickGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        quickGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        quickGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        Border CreateQuickButton(string label, Color color, Geometry icon, bool enabled, string tooltip, Action action)
        {
            var btnBorder = new Border
            {
                Height = 58,
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(color),
                Cursor = enabled ? Cursors.Hand : Cursors.Arrow,
                Opacity = enabled ? 1.0 : 0.35,
                Margin = new Thickness(3, 0, 3, 0),
                ToolTip = tooltip
            };
            btnBorder.Background.Freeze();

            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var p = new Path
            {
                Data = icon,
                Width = 20,
                Height = 20,
                Fill = Brushes.Black,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 0, 4)
            };
            var tb = new TextBlock
            {
                Text = label,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                FontFamily = GeistFont,
                Foreground = Brushes.Black,
                TextAlignment = TextAlignment.Center
            };
            s.Children.Add(p);
            s.Children.Add(tb);
            btnBorder.Child = s;

            if (enabled)
            {
                btnBorder.MouseLeftButtonDown += (_, _) =>
                {
                    menu.IsOpen = false;
                    action();
                };
            }

            return btnBorder;
        }

        // Capture
        // Paused, only the menu's own items work.
        bool scEnabled = !PodPause.IsPaused && SettingsService.Instance.ScreenshotsEnabled;
        var captureBtn = CreateQuickButton(
            "Capture",
            ModColors.Screenshots,
            MaterialSymbols.ScreenshotFrame2,
            scEnabled,
            scEnabled ? "Capture screenshot" : PodPause.IsPaused ? "pod is paused" : "Turn on Screenshots in Settings",
            () => MiniRegistry.Get("screenshots.capture")?.OnMiniClicked());
        Grid.SetColumn(captureBtn, 0);
        quickGrid.Children.Add(captureBtn);

        // Focus
        bool pomoEnabled = !PodPause.IsPaused && SettingsService.Instance.PomodoroEnabled;
        var pomoMod = ModuleRegistry.Get(PomodoroModule.ModuleId) as PomodoroModule;
        string focusLabel = pomoMod?.IsSessionActive == true ? "Pause focus" : $"Focus {SettingsService.Instance.Pomodoro.FocusMinutes}";
        var focusBtn = CreateQuickButton(
            focusLabel,
            ModColors.Pomodoro,
            MaterialSymbols.Nutrition,
            pomoEnabled,
            pomoEnabled ? "Pomodoro focus timer" : PodPause.IsPaused ? "pod is paused" : "Turn on Pomodoro in Settings",
            () => MiniRegistry.Get("pomodoro.focus")?.OnMiniClicked());
        Grid.SetColumn(focusBtn, 1);
        quickGrid.Children.Add(focusBtn);

        // AOD
        bool aodEnabled = mainWindow.CanShowAodFromMenu;
        var aodBtn = CreateQuickButton(
            "AOD",
            Colors.White,
            SettingsIcons.Aod,
            aodEnabled,
            aodEnabled ? "Show always-on display" : PodPause.IsPaused ? "pod is paused" : "Nothing to show right now",
            () => mainWindow.ShowAodFromMenu());
        Grid.SetColumn(aodBtn, 2);
        quickGrid.Children.Add(aodBtn);

        quickItem.Header = quickGrid;
        menu.Items.Add(quickItem);

        // 3. Separator
        var sep1 = new Separator();
        sep1.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuSeparatorStyle");
        menu.Items.Add(sep1);

        // 4. All modules
        var allModsItem = new MenuItem
        {
            Header = "_All modules",
            Icon = SettingsIcons.Apps
        };
        allModsItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
        allModsItem.IsEnabled = !PodPause.IsPaused && ModuleRegistry.Modules.OfType<IPodCardModule>().Any(m => m.IsEnabled);
        allModsItem.Click += (_, _) => mainWindow.OpenModuleDrawer();
        menu.Items.Add(allModsItem);

        // 5. Privacy mode
        var privacyItem = new MenuItem
        {
            Header = "_Privacy mode",
            Icon = SettingsIcons.Shield,
            IsCheckable = true,
            IsChecked = SettingsService.Instance.PrivacyMode,
            InputGestureText = SettingsService.Instance.PrivacyHotkey ?? ""
        };
        privacyItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
        privacyItem.Click += (_, _) =>
        {
            SettingsService.Instance.PrivacyMode = !SettingsService.Instance.PrivacyMode;
        };
        menu.Items.Add(privacyItem);

        // 6. Edge light: on or off now, whatever Settings says, until the camera or the setting changes.
        var edgeLightItem = new MenuItem
        {
            Header = "_Edge light",
            Icon = SettingsIcons.EdgeLight,
            IsCheckable = true,
            IsChecked = mainWindow.IsEdgeLightShowing,
            IsEnabled = !PodPause.IsPaused
        };
        edgeLightItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
        edgeLightItem.Click += (_, _) => mainWindow.ToggleEdgeLight();
        menu.Items.Add(edgeLightItem);

        // 7. Pause / Resume the pod
        if (!PodPause.IsPaused)
        {
            var pauseItem = new MenuItem
            {
                Header = "_Pause the pod",
                Icon = SettingsIcons.PauseCircle
            };
            pauseItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");

            MenuItem CreatePauseOption(string header, Action act)
            {
                var sub = new MenuItem { Header = header };
                sub.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
                sub.Click += (_, _) => act();
                return sub;
            }

            pauseItem.Items.Add(CreatePauseOption("For 30 minutes", () => PodPause.PauseFor(TimeSpan.FromMinutes(30))));
            pauseItem.Items.Add(CreatePauseOption("For 1 hour", () => PodPause.PauseFor(TimeSpan.FromHours(1))));
            pauseItem.Items.Add(CreatePauseOption("Until tomorrow", () => PodPause.PauseUntilTomorrow()));
            pauseItem.Items.Add(CreatePauseOption("Until I turn it back on", () => PodPause.PauseIndefinitely()));
            menu.Items.Add(pauseItem);
        }
        else
        {
            var resumeItem = new MenuItem
            {
                Header = "_Resume the pod",
                Icon = SettingsIcons.PlayCircle,
                InputGestureText = PodPause.Describe()
            };
            resumeItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
            resumeItem.Click += (_, _) => PodPause.Resume();
            menu.Items.Add(resumeItem);
        }

        // 7. Separator
        var sep2 = new Separator();
        sep2.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuSeparatorStyle");
        menu.Items.Add(sep2);

        // 8. Settings
        var settingsItem = new MenuItem
        {
            Header = "_Settings",
            Icon = SettingsIcons.Settings,
            InputGestureText = "Double-click"
        };
        settingsItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
        settingsItem.Click += (_, _) => openSettings();
        menu.Items.Add(settingsItem);

        // 9. Quit pod
        var quitItem = new MenuItem
        {
            Header = "_Quit pod",
            Icon = SettingsIcons.PowerSettingsNew
        };
        quitItem.SetResourceReference(FrameworkElement.StyleProperty, "PodMenuItemStyle");
        quitItem.Click += (_, _) => exitApp();
        menu.Items.Add(quitItem);

        return menu;
    }

    private static int CountEnabledMods()
    {
        int count = 0;
        if (SettingsService.Instance.CalendarActive) count++;
        if (SettingsService.Instance.MusicEnabled) count++;
        if (SettingsService.Instance.PomodoroEnabled) count++;
        if (SettingsService.Instance.ScreenshotsEnabled) count++;
        if (SettingsService.Instance.DownloadsEnabled) count++;
        if (SettingsService.Instance.DictationEnabled) count++;
        if (SettingsService.Instance.CaptivePortalEnabled) count++;
                if (SettingsService.Instance.EnableAntigravity) count++;
        return count;
    }
}
