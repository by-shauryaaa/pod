using System;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace AgyPet.Utils;

public static class ThemeHelper
{
    public static bool IsDarkTheme()
    {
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
            resources["MenuBorderBrush"] = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
            resources["MenuForegroundBrush"] = new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF5));
            resources["MenuDisabledForegroundBrush"] = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80));
            resources["MenuItemHoverBrush"] = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
            resources["MenuItemHoverForegroundBrush"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
            resources["MenuSeparatorBrush"] = new SolidColorBrush(Color.FromArgb(0x25, 0xFF, 0xFF, 0xFF));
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
