using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AgyPet.Controls;
using AgyPet.Modules.Dictation;
using AgyPet.Native;

namespace AgyPet.Views.PodSettings;

// Shows a dictation shortcut. Click it and press another: it's offered when the first key is let go, and Esc leaves it as it was.
public sealed class ShortcutBox : Border
{
    private static readonly Brush Recording = new SolidColorBrush(PodPalette.Pink);
    private readonly Button _button;
    private readonly TextBlock _text = SettingsUi.CreateTextBlock("", 13, FontWeights.SemiBold, "Ps.Text");
    private readonly Func<string> _current;
    private readonly Action<DictationShortcut> _chosen;
    private readonly string _name;
    private KeyRecorder? _keys;
    private ShortcutRecorder? _pressed;
    private Window? _window;

    // Recording started, or ended without a new shortcut.
    public event Action<bool>? RecordingChanged;
    public bool IsRecording => _keys != null;

    public ShortcutBox(string name, Func<string> current, Action<DictationShortcut> chosen)
    {
        (_name, _current, _chosen) = (name, current, chosen);
        CornerRadius = new CornerRadius(10);
        _text.HorizontalAlignment = HorizontalAlignment.Center;
        _text.VerticalAlignment = VerticalAlignment.Center;
        _text.Margin = new Thickness(12, 0, 12, 0);
        BorderThickness = new Thickness(2);
        Height = 32;
        MinWidth = 112;
        SetResourceReference(BorderBrushProperty, "Ps.ButtonBorder");
        // The whole box takes the click, not just the letters.
        _button = new Button { Content = new Border { Background = Brushes.Transparent, Child = _text } };
        _button.SetResourceReference(StyleProperty, "PsBareButton");
        _button.Click += (_, _) => { if (IsRecording) End(); else Begin(); };
        // A click anywhere else, or on another window, leaves the old one.
        _button.LostKeyboardFocus += (_, _) => End();
        Child = _button;
        Unloaded += (_, _) => End();
        Refresh();
    }

    public void Refresh()
    {
        if (IsRecording) return;
        bool set = DictationShortcut.TryParse(_current(), out var shortcut, out _);
        Show(set ? shortcut.Display : "Click to set", set ? "Ps.Text" : "Ps.TextSecondary");
        SetResourceReference(BackgroundProperty, "Ps.InputBg");
    }

    private void Show(string text, string? brush)
    {
        _text.Text = text;
        if (brush != null) _text.SetResourceReference(TextBlock.ForegroundProperty, brush);
        else _text.Foreground = Brushes.Black;
        AutomationProperties.SetName(_button, $"{_name}: {text}");
    }

    public void Begin()
    {
        if (IsRecording) return;
        Keyboard.Focus(_button);
        _pressed = new ShortcutRecorder();
        _keys = new KeyRecorder(OnKey);
        _window = Window.GetWindow(this);
        if (_window != null) _window.Deactivated += OnDeactivated;
        Background = Recording;
        Show("Press keys", null);
        RecordingChanged?.Invoke(true);
    }

    // Runs inside the keyboard hook, so everything that takes time waits until it has returned.
    private bool OnKey(int vk, bool down)
    {
        if (_pressed is not { } pressed) return false;
        bool ours = pressed.Handle(vk, down);
        Dispatcher.BeginInvoke(() =>
        {
            if (_pressed != pressed) return;
            if (pressed.IsOver) End();
            else if (!pressed.IsCancelled && pressed.Pressed is var so && (so.Mods != KeyMods.None || so.Key != 0)) Show(so.Display, null);
        });
        return ours;
    }

    private void OnDeactivated(object? sender, EventArgs e) => End();

    private void End()
    {
        if (_keys == null) return;
        var pressed = _pressed!;
        _keys.Dispose();
        (_keys, _pressed) = (null, null);
        if (_window != null) _window.Deactivated -= OnDeactivated;
        _window = null;
        Refresh();
        RecordingChanged?.Invoke(false);
        if (pressed.IsChosen && pressed.IsOver) _chosen(pressed.Pressed);
    }
}
