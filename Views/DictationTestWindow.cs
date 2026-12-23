using System;
using System.Windows;
using System.Windows.Controls;
using AgyPet.Modules.Dictation;

namespace AgyPet.Views;

// Shows what dictation heard until pasting is built. It never takes focus and forgets everything when closed.
public sealed class DictationTestWindow : Window
{
    private static DictationTestWindow? _open;
    private readonly TextBox _text = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), FontSize = 16,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(16) };

    private DictationTestWindow()
    {
        Title = "Dictation test";
        Width = 520; Height = 360;
        ShowActivated = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = _text;
        Closed += (_, _) => _open = null;
    }

    public static void Show(DictationResult result, string model)
    {
        if (_open == null) { _open = new DictationTestWindow(); _open.Show(); }
        string note = $"{model}: {result.Spoken.TotalSeconds:F1} s of speech, ready {result.Waited.TotalSeconds:F2} s after you stopped, voice {result.Clarity:F0}x louder than the background" + (result.StoppedItself ? ", stopped by itself" : "");
        _open._text.Text = $"{result.Text}\n({note})\n\n{_open._text.Text}";
        _open._text.ScrollToHome();
    }
}
