using System.Linq;
using System.Windows;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Modules.Dictation;

namespace AgyPet.Views;

// Shows what dictation heard while it's open, for comparing models. It forgets everything when closed.
public sealed class DictationTestWindow : Window
{
    private static DictationTestWindow? _open;
    private readonly TextBox _text = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), FontSize = 16,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(16) };

    private DictationTestWindow()
    {
        Title = "Dictation test";
        Width = 520; Height = 360;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = _text;
    }

    public static void Open()
    {
        if (_open != null) { _open.Activate(); return; }
        var module = ModuleRegistry.Modules.OfType<DictationModule>().First();
        var window = _open = new DictationTestWindow();
        window._text.Text = module.LastText ?? "What you dictate also shows up here while this window is open.";
        module.TextReady += window.Add;
        window.Closed += (_, _) => { module.TextReady -= window.Add; _open = null; };
        window.Show();
    }

    private void Add(DictationResult result)
    {
        string model = ModelStore.Get(SettingsService.Instance.Dictation.Model).Name;
        string note = $"{model}: {result.Spoken.TotalSeconds:F1} s of speech, ready {result.Waited.TotalSeconds:F2} s after you stopped, voice {result.Clarity:F0}x louder than the background" + (result.StoppedItself ? ", stopped by itself" : "");
        _text.Text = $"{result.Text}\n({note})\n\n{_text.Text}";
        _text.ScrollToHome();
    }
}
