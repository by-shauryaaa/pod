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

        ApplyMenuTheme(resources);
    }

    public static void ApplyMenuTheme(ResourceDictionary r)
    {
        bool dark = IsDarkTheme();

        r["PodMenu.Bg"] = new SolidColorBrush(dark ? Color.FromRgb(0x00, 0x00, 0x00) : Color.FromRgb(0xFF, 0xFF, 0xFF));
        r["PodMenu.Border"] = new SolidColorBrush(dark ? Color.FromRgb(0x2E, 0x2E, 0x2E) : Color.FromRgb(0xDA, 0xDA, 0xDF));
        r["PodMenu.Text"] = new SolidColorBrush(dark ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x00, 0x00, 0x00));
        r["PodMenu.TextSecondary"] = new SolidColorBrush(dark ? Color.FromRgb(0x8A, 0x8A, 0x8A) : Color.FromRgb(0x6B, 0x6B, 0x70));
        r["PodMenu.HoverBg"] = new SolidColorBrush(dark ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x00, 0x00, 0x00));
        r["PodMenu.HoverText"] = new SolidColorBrush(dark ? Color.FromRgb(0x00, 0x00, 0x00) : Color.FromRgb(0xFF, 0xFF, 0xFF));
        r["PodMenu.HoverTextSecondary"] = new SolidColorBrush(dark ? Color.FromRgb(0x55, 0x55, 0x55) : Color.FromRgb(0xB0, 0xB0, 0xB5));
        r["PodMenu.Separator"] = new SolidColorBrush(dark ? Color.FromRgb(0x2A, 0x2A, 0x2A) : Color.FromRgb(0xE6, 0xE6, 0xEA));
        r["PodMenu.Disabled"] = new SolidColorBrush(dark ? Color.FromRgb(0x5A, 0x5A, 0x5E) : Color.FromRgb(0xA8, 0xA8, 0xAE));
        r["PodMenu.SwitchOffTrack"] = new SolidColorBrush(dark ? Color.FromRgb(0x3A, 0x3A, 0x3C) : Color.FromRgb(0xD1, 0xD1, 0xD6));
        r["PodMenu.SwitchOnTrack"] = new SolidColorBrush(dark ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x00, 0x00, 0x00));
        r["PodMenu.SwitchOnKnob"] = new SolidColorBrush(dark ? Color.FromRgb(0x00, 0x00, 0x00) : Color.FromRgb(0xFF, 0xFF, 0xFF));
        r["PodMenu.ShadowOpacity"] = dark ? 0.35 : 0.18;

        foreach (var key in new[]
        {
            "PodMenu.Bg", "PodMenu.Border", "PodMenu.Text", "PodMenu.TextSecondary",
            "PodMenu.HoverBg", "PodMenu.HoverText", "PodMenu.HoverTextSecondary",
            "PodMenu.Separator", "PodMenu.Disabled", "PodMenu.SwitchOffTrack",
            "PodMenu.SwitchOnTrack", "PodMenu.SwitchOnKnob"
        })
        {
            if (r[key] is Freezable f && f.CanFreeze) f.Freeze();
        }
    }
}
