using System;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using AgyPet.Config;

namespace AgyPet.Utils;

public static class ThemeHelper
{
    public static bool IsDarkTheme()
    {
        try
        {
            var pref = SettingsService.Instance.Theme;
            if (string.Equals(pref, "Dark", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(pref, "Light", StringComparison.OrdinalIgnoreCase)) return false;
        }
        catch { }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("AppsUseLightTheme");
            if (val is int intVal)
            {
                return intVal == 0;
            }
        }
        catch { }
        return false;
    }

    public static void ApplyTheme(ResourceDictionary resources)
    {
        bool isDark = IsDarkTheme();

        if (isDark)
        {
            resources["MenuBackgroundBrush"] = new SolidColorBrush(Color.FromRgb(0x24, 0x24, 0x26));
            resources["MenuBorderBrush"] = new SolidColorBrush(Color.FromRgb(0x40, 0x40, 0x42));
            resources["MenuForegroundBrush"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
            resources["MenuDisabledForegroundBrush"] = new SolidColorBrush(Color.FromRgb(0x75, 0x75, 0x75));
            resources["MenuItemHoverBrush"] = new SolidColorBrush(Color.FromRgb(0x38, 0x38, 0x3A));
            resources["MenuItemHoverForegroundBrush"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
            resources["MenuSeparatorBrush"] = new SolidColorBrush(Color.FromRgb(0x3C, 0x3C, 0x3E));
            resources["MenuShadowColor"] = Color.FromArgb(0x80, 0x00, 0x00, 0x00);
        }
        else
        {
            resources["MenuBackgroundBrush"] = new SolidColorBrush(Color.FromRgb(0xF8, 0xF8, 0xF8));
            resources["MenuBorderBrush"] = new SolidColorBrush(Color.FromRgb(0xDC, 0xDC, 0xDC));
            resources["MenuForegroundBrush"] = new SolidColorBrush(Color.FromRgb(0x1F, 0x1F, 0x1F));
            resources["MenuDisabledForegroundBrush"] = new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C));
            resources["MenuItemHoverBrush"] = new SolidColorBrush(Color.FromRgb(0xEB, 0xEB, 0xEB));
            resources["MenuItemHoverForegroundBrush"] = new SolidColorBrush(Color.FromRgb(0x1F, 0x1F, 0x1F));
            resources["MenuSeparatorBrush"] = new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xE4));
            resources["MenuShadowColor"] = Color.FromArgb(0x30, 0x00, 0x00, 0x00);
        }
    }
}
