using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Native;
using AgyPet.Utils;
using AgyPet.Views.PodSettings;

namespace AgyPet.Views.Setup;

// First run: after the pod says hello, this window introduces pod and lets you pick your mods and the
// always-on display. Choices apply as you make them, so closing early keeps whatever is chosen so far.
public sealed class SetupWindow : Window
{
    // Mods that work on this PC with no account or setup start on; the rest are opt-in.
    public static readonly string[] DefaultOnMods = { "music", "downloads", "screenshots" };

    private sealed record ModChoice(string Id, string Title, string Description, Color Color, Geometry Icon, Func<bool> IsOn, Action<bool> Set, bool Available = true);

    private readonly Border _body = new();
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _back, _next;
    private readonly List<Func<FrameworkElement>> _steps = new();
    private int _step;

    public int Step => _step;
    public int StepCount => _steps.Count;
    // Set by "Open Settings" on the last step; the owner opens it once this window closes.
    public bool OpenSettingsAfter { get; private set; }

    public SetupWindow()
    {
        Title = "Welcome to pod";
        Width = 640;
        Height = 600;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/AgyPet;component/Assets/app.ico"));
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/AgyPet;component/Views/PodSettings/PodSettingsStyles.xaml")
        });
        bool dark = ThemeHelper.IsDarkTheme();
        PodSettingsTheme.Apply(Resources, dark);
        SetResourceReference(BackgroundProperty, "Ps.Main");
        SourceInitialized += (_, _) =>
            DwmWindowTheme.Apply(this, dark, PodSettingsTheme.GetColor("Ps.Main", dark), PodSettingsTheme.GetColor("Ps.FrameBorder", dark));

        _steps.Add(WelcomeStep);
        _steps.Add(ModsStep);
        _steps.Add(AodStep);
        _steps.Add(DoneStep);

        _back = SettingsUi.Button("Back", () => Go(_step - 1), "Back");
        _next = SettingsUi.ButtonPrimary("Next", () => { if (_step == _steps.Count - 1) Close(); else Go(_step + 1); }, "Next");
        _back.Margin = new Thickness(0, 0, 8, 0);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(_back);
        buttons.Children.Add(_next);

        var footer = new Grid { Margin = new Thickness(28, 0, 28, 22) };
        footer.Children.Add(_dots);
        footer.Children.Add(buttons);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(footer, 1);
        root.Children.Add(_body);
        root.Children.Add(footer);
        Content = root;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; }
        };

        Go(0);
    }

    // Turns on the default mods and the always-on display (peek), once, at the start of first run.
    public static void ApplyDefaults()
    {
        var s = SettingsService.Instance;
        s.MusicEnabled = true;
        s.DownloadsEnabled = true;
        s.ScreenshotsEnabled = true;
        s.SystemModEnabled = true;
        s.UpdateAod(a => a.Trigger = AodTrigger.TopCentre);
        s.AodEnabled = true;
        // Antigravity starts on only for people who have it; turning it on also connects the hooks.
        s.EnableAntigravity = Utils.AntigravityProbe.IsInstalled();
    }

    public void Go(int step)
    {
        _step = Math.Clamp(step, 0, _steps.Count - 1);
        _body.Child = _steps[_step]();
        _back.Visibility = _step == 0 ? Visibility.Collapsed : Visibility.Visible;
        _next.Content = _step switch { 0 => "Set up my pod", var n when n == _steps.Count - 1 => "Done", _ => "Next" };
        AutomationProperties.SetName(_next, _next.Content as string ?? "Next");

        _dots.Children.Clear();
        for (int i = 0; i < _steps.Count; i++)
        {
            var dot = new Border
            {
                Width = i == _step ? 18 : 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 0, 5, 0),
            };
            dot.SetResourceReference(Border.BackgroundProperty, i == _step ? "Ps.Text" : "Ps.Divider");
            _dots.Children.Add(dot);
        }
    }

    private static StackPanel Page(string title, string subtitle)
    {
        var page = new StackPanel { Margin = new Thickness(28, 26, 28, 12) };
        page.Children.Add(SettingsUi.CreateTextBlock(title, 26, FontWeights.Bold, "Ps.Text"));
        var sub = SettingsUi.CreateTextBlock(subtitle, 13.5, FontWeights.Normal, "Ps.TextSecondary");
        sub.TextWrapping = TextWrapping.Wrap;
        sub.Margin = new Thickness(0, 6, 0, 18);
        page.Children.Add(sub);
        return page;
    }

    // A pod drawn at about twice its size: the black shell and a white card.
    private static FrameworkElement PodPicture(string text)
    {
        var card = new Border
        {
            Background = HelloBrush(),
            CornerRadius = new CornerRadius(40),
            Width = 300,
            Height = 80,
            Child = new TextBlock
            {
                Text = text,
                FontSize = 40,
                FontWeight = FontWeights.Black,
                Foreground = Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        ((TextBlock)card.Child).SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        var shell = new Border
        {
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(0, 0, 46, 46),
            Padding = new Thickness(6),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = card,
        };
        var desk = new Border
        {
            CornerRadius = new CornerRadius(16),
            Height = 128,
            Margin = new Thickness(0, 0, 0, 18),
            ClipToBounds = true,
            Child = shell,
        };
        desk.SetResourceReference(Border.BackgroundProperty, "Ps.Desktop");
        shell.VerticalAlignment = VerticalAlignment.Top;
        AutomationProperties.SetName(desk, "The pod at the top of your screen");
        return desk;
    }

    // The pod's hello colours: the Antigravity gradient, as a still picture.
    private static Brush HelloBrush()
    {
        var b = new RadialGradientBrush { Center = new Point(.2, .1), GradientOrigin = new Point(.2, .1), RadiusX = 1.1, RadiusY = 1.6 };
        b.GradientStops.Add(new GradientStop(Controls.AntigravityMeshPalettes.Orange, 0));
        b.GradientStops.Add(new GradientStop(Controls.AntigravityMeshPalettes.Yellow, .25));
        b.GradientStops.Add(new GradientStop(Controls.AntigravityMeshPalettes.Green, .5));
        b.GradientStops.Add(new GradientStop(Controls.AntigravityMeshPalettes.Pink, .72));
        b.GradientStops.Add(new GradientStop(Controls.AntigravityMeshPalettes.Blue, 1));
        b.Freeze();
        return b;
    }

    private FrameworkElement WelcomeStep()
    {
        var page = Page("Meet your pod.",
            "pod lives at the top of your screen and shows what's happening on your PC the moment it matters: the song " +
            "that's playing, a download finishing, a screenshot you just took. Then it gets out of the way.");
        page.Children.Insert(0, PodPicture("hi."));
        page.Children.Add(Bullet("Each thing it can show is a mod. You choose which ones are on."));
        page.Children.Add(Bullet("Everything stays on this PC. Nothing needs an account to start."));
        page.Children.Add(Bullet("This takes about a minute, and you can change any of it later."));
        return page;
    }

    private static List<ModChoice> Mods()
    {
        var s = SettingsService.Instance;
        return new()
        {
            new("music", "Music", "What's playing in Spotify, your browser and other apps, with controls.", ModColors.Music, SettingsIcons.Music,
                () => s.MusicEnabled, on => s.MusicEnabled = on),
            new("downloads", "Downloads", "Shows a download's progress, then lets you drag the file anywhere.", ModColors.Downloads, SettingsIcons.Downloads,
                () => s.DownloadsEnabled, on => s.DownloadsEnabled = on),
            new("screenshots", "Screenshots", "Every screenshot you take, ready to drag into a chat or copy its text.", ModColors.Screenshots, SettingsIcons.Screenshots,
                () => s.ScreenshotsEnabled, on => s.ScreenshotsEnabled = on),
            new("pomodoro", "Pomodoro", "A focus timer with breaks that stays in the pod while it runs.", ModColors.Pomodoro, SettingsIcons.Pomodoro,
                () => s.PomodoroEnabled, on => s.PomodoroEnabled = on),
            Modules.Dictation.Engine.SpeechNative.CanRun
                ? new("dictation", "Dictation", $"Hold Caps Lock, talk, and your words are typed. English only. Needs a {Modules.Dictation.ModelStore.Cohere.Size} download, which you start in Settings.",
                    ModColors.Dictation, SettingsIcons.Dictation, () => s.DictationEnabled, on => s.DictationEnabled = on)
                : new("dictation", "Dictation", "Types what you say, but this PC's processor is too old for it.", ModColors.Dictation, SettingsIcons.Dictation,
                    () => false, _ => { }, Available: false),
            new("system", "System", "Quick pop-ups for Caps Lock, your battery, Wi-Fi, your mic and camera, and updates.", ModColors.SystemMod, SettingsIcons.SystemMod,
                () => s.SystemModEnabled, on => s.SystemModEnabled = on),
            Utils.AntigravityProbe.IsInstalled()
                ? new("antigravity", "Antigravity", "Found on this PC: what your Antigravity agent is doing, and its requests.", ModColors.Antigravity, SettingsIcons.Antigravity,
                    () => s.EnableAntigravity, on => s.EnableAntigravity = on)
                : new("antigravity", "Antigravity", "For Google Antigravity, which isn't installed on this PC.", ModColors.Antigravity, SettingsIcons.Antigravity,
                    () => false, _ => { }, Available: false),
        };
    }

    private FrameworkElement ModsStep()
    {
        var page = Page("Pick your mods.",
            "We turned on the ones that work straight away. Switch on anything else you'd like; each mod has more options in Settings.");
        var rows = new List<UIElement>();
        foreach (var m in Mods())
        {
            var toggle = SettingsUi.Switch(m.IsOn(), m.Set, m.Title);
            toggle.IsEnabled = m.Available;
            rows.Add(SettingsUi.Row(SettingsUi.ModChip(m.Color, m.Icon), m.Title, m.Description, toggle));
        }
        page.Children.Add(SettingsUi.Card(rows.ToArray()));
        return Scroll(page);
    }

    private FrameworkElement AodStep()
    {
        var s = SettingsService.Instance;
        var page = Page("When nothing's happening.",
            "With the always-on display, the pod stays as a slim row of minis (the date and time to start with) instead of disappearing.");

        var trigger = SettingsUi.Segmented(new[]
        {
            (AodTrigger.TopCentre, "Touch the top"),
            (AodTrigger.Always, "Always"),
            (AodTrigger.TrayIcon, "Click the tray icon"),
        }, s.Aod.Trigger, v => s.UpdateAod(a => a.Trigger = v), "When the always-on display shows");
        trigger.IsEnabled = s.AodEnabled;
        var onSwitch = SettingsUi.Switch(s.AodEnabled, on => { s.AodEnabled = on; trigger.IsEnabled = on; }, "Always-on display");

        page.Children.Add(SettingsUi.Card(
            SettingsUi.Row("Always-on display", "Off hides the pod completely until a mod has something to show.", onSwitch),
            SettingsUi.Row("Show it when you", (string?)null, trigger)));
        page.Children.Add(SettingsUi.Note("\"Touch the top\" shows it while your pointer touches the top centre of the screen, so it's there when you want it and out of the way otherwise."));
        return page;
    }

    private FrameworkElement DoneStep()
    {
        var page = Page("Your pod is ready.", "A few things worth knowing:");
        page.Children.Insert(0, PodPicture("ready ✓"));
        page.Children.Add(Bullet("Right-click the pod, or its icon in the taskbar tray, for Settings and more."));
        page.Children.Add(Bullet("Hover a bottom corner of the pod to browse all your mods."));
        page.Children.Add(Bullet("Drag the pod along the top edge to move it."));
        var open = SettingsUi.Button("Open Settings", () => { OpenSettingsAfter = true; Close(); }, "Open Settings");
        open.HorizontalAlignment = HorizontalAlignment.Left;
        open.Margin = new Thickness(0, 10, 0, 0);
        page.Children.Add(open);
        return page;
    }

    private static UIElement Bullet(string text)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var dot = SettingsUi.CreateTextBlock("•", 14, FontWeights.Bold, "Ps.TextSecondary");
        var tb = SettingsUi.CreateTextBlock(text, 13.5, FontWeights.Normal, "Ps.Text");
        tb.TextWrapping = TextWrapping.Wrap;
        Grid.SetColumn(tb, 1);
        grid.Children.Add(dot);
        grid.Children.Add(tb);
        return grid;
    }

    private static ScrollViewer Scroll(UIElement content) =>
        new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
}
