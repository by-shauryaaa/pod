using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Modules.Dictation;
using Path = System.Windows.Shapes.Path;

namespace AgyPet.Views.PodSettings;

// Dictation's two lists: words with your spelling, and what to write instead of something else.
public sealed class WordLists
{
    private const string AboutWords = "Names and terms, spelled your way. pod also fixes them when they\u2019re heard a little wrong.";
    private const string AboutReplacements = "For what keeps coming out wrong, or to say something short and get something long.";

    private static SettingsService Settings => SettingsService.Instance;
    private static DictationSettings Now => Settings.Dictation;

    private readonly TextBlock _wordsNote = SettingsUi.CreateTextBlock(AboutWords, 12, FontWeights.Medium, "Ps.TextSecondary");
    private readonly TextBlock _replacementsNote = SettingsUi.CreateTextBlock(AboutReplacements, 12, FontWeights.Medium, "Ps.TextSecondary");
    private readonly WrapPanel _words = new() { Margin = new Thickness(16, 0, 8, 0) };
    private readonly StackPanel _replacements = new() { Margin = new Thickness(16, 0, 16, 0) };
    private readonly TextBox _word, _from, _to;
    private string _shown = "";

    public UIElement WordsRow { get; }
    public UIElement ReplacementsRow { get; }

    public WordLists()
    {
        _word = Box("Add to My words", DictationSettings.LongestWord * 5);
        _from = Box("When it hears", DictationSettings.LongestWord);
        _to = Box("Write this instead", DictationSettings.LongestReplacement);
        // A message is about what was typed before.
        _word.TextChanged += (_, _) => _wordsNote.Text = AboutWords;
        _from.TextChanged += (_, _) => _replacementsNote.Text = AboutReplacements;
        OnEnter(_word, AddWords);
        OnEnter(_from, () => _to.Focus());
        OnEnter(_to, AddReplacement);

        WordsRow = new StackPanel { Children = { SettingsUi.Row("My words", _wordsNote), _words,
            Line(("*", Hinted(_word, "Add a name or term")), ("Auto", SettingsUi.Button("Add", AddWords, "Add to My words"))) } };
        ReplacementsRow = new StackPanel { Children = { SettingsUi.Row("Always replace", _replacementsNote), _replacements,
            Line(("*", Hinted(_from, "When it hears\u2026")), ("*", Hinted(_to, "Write\u2026")), ("Auto", SettingsUi.Button("Add", AddReplacement, "Add to Always replace"))) } };
        Refresh();
    }

    // Leaves what is being typed alone.
    public void Refresh()
    {
        string shown = string.Join("\n", Now.Words.Concat(Now.Replacements.Select(r => r.From + "\t" + r.To)));
        if (shown == _shown) return;
        _shown = shown;
        _words.Children.Clear();
        foreach (string word in Now.Words)
        {
            var text = SettingsUi.CreateTextBlock(word, 13, FontWeights.SemiBold, "Ps.Text");
            text.VerticalAlignment = VerticalAlignment.Center;
            var chip = new Border
            {
                Height = 30, CornerRadius = new CornerRadius(15), Padding = new Thickness(12, 0, 2, 0), Margin = new Thickness(0, 0, 8, 8),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { text, RemoveButton($"Remove {word}", () => Settings.UpdateDictation(d => d.Words.Remove(word))) } }
            };
            chip.SetResourceReference(Border.BackgroundProperty, "Ps.IconButtonBg");
            _words.Children.Add(chip);
        }
        _replacements.Children.Clear();
        foreach (var r in Now.Replacements)
        {
            var from = Cell(r.From, "Ps.TextSecondary", FontWeights.Medium);
            var to = Cell(r.To, "Ps.Text", FontWeights.SemiBold);
            to.Margin = new Thickness(10, 0, 10, 0);
            var line = Columns(("*", from), ("*", to), ("Auto", RemoveButton($"Remove {r.From}", () => Settings.UpdateDictation(d => d.Replacements.Remove(r)))));
            line.Height = 34;
            line.Margin = new Thickness(10, 0, 0, 0);
            _replacements.Children.Add(line);
        }
        _replacements.Margin = new Thickness(16, 0, 16, Now.Replacements.Count > 0 ? 8 : 0);
    }

    // Several at once, with commas between them.
    private void AddWords()
    {
        string[] typed = _word.Text.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (typed.Length == 0) { _word.Focus(); return; }
        string[] fine = typed.Where(w => w.Length <= DictationSettings.LongestWord && TextFixes.Split(w).Length > 0).ToArray();
        string[] added = fine.Where(w => !Now.Words.Contains(w)).ToArray();
        // The same word with other capitals takes the old one's place.
        Settings.UpdateDictation(d => { d.Words.RemoveAll(w => added.Contains(w, StringComparer.OrdinalIgnoreCase)); d.Words.AddRange(added); });
        bool all = added.All(w => Now.Words.Contains(w, StringComparer.OrdinalIgnoreCase));
        if (all && fine.Length == typed.Length) _word.Clear();
        _wordsNote.Text = !all ? $"The list is full. It holds {DictationSettings.MostWords} words."
            : fine.Length < typed.Length ? $"Use letters, and at most {DictationSettings.LongestWord} characters each."
            : added.Length == 0 ? "Already in your list."
            : added.FirstOrDefault(w => string.Concat(TextFixes.Split(w)).Length < 5) is { } small ? $"\u201C{small}\u201D is short, so pod only fixes its capitals. If it\u2019s heard as another word, use Always replace."
            : AboutWords;
        _word.Focus();
    }

    private void AddReplacement()
    {
        string from = _from.Text.Trim(), to = _to.Text.Trim();
        if (from.Length == 0 || to.Length == 0) { (from.Length == 0 ? _from : _to).Focus(); return; }
        string[] heard = TextFixes.Split(from);
        if (heard.Length == 0) { _replacementsNote.Text = "\u201CWhen it hears\u201D needs letters or numbers."; _from.Focus(); return; }
        Settings.UpdateDictation(d => { d.Replacements.RemoveAll(r => TextFixes.Split(r.From).SequenceEqual(heard)); d.Replacements.Add(new(from, to)); });
        if (!Now.Replacements.Contains(new(from, to))) { _replacementsNote.Text = $"The list is full. It holds {DictationSettings.MostWords}."; return; }
        _from.Clear();
        _to.Clear();
        _from.Focus();
    }

    private static TextBlock Cell(string text, string brush, FontWeight weight)
    {
        var cell = SettingsUi.CreateTextBlock(text, 13, weight, brush);
        cell.VerticalAlignment = VerticalAlignment.Center;
        cell.TextTrimming = TextTrimming.CharacterEllipsis;
        cell.TextWrapping = TextWrapping.NoWrap;
        cell.ToolTip = text;
        return cell;
    }

    private static Button RemoveButton(string name, Action remove)
    {
        var icon = new Path { Data = SettingsIcons.Close, Width = 10, Height = 10, Stretch = Stretch.Uniform };
        icon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Ps.TextSecondary");
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var button = new Button { Content = new Border { Width = 28, Height = 28, Background = Brushes.Transparent, Child = icon }, VerticalAlignment = VerticalAlignment.Center };
        button.SetResourceReference(FrameworkElement.StyleProperty, "PsBareButton");
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => remove();
        return button;
    }

    private static TextBox Box(string name, int longest)
    {
        var box = new TextBox { MaxLength = longest };
        box.SetResourceReference(FrameworkElement.StyleProperty, "PsTextBox");
        AutomationProperties.SetName(box, name);
        return box;
    }

    // Grey words in the box until something is typed.
    private static UIElement Hinted(TextBox box, string hint)
    {
        var text = SettingsUi.CreateTextBlock(hint, 13, FontWeights.Medium, "Ps.TextSecondary");
        text.Margin = new Thickness(13, 0, 0, 0);
        text.VerticalAlignment = VerticalAlignment.Center;
        text.IsHitTestVisible = false;
        box.TextChanged += (_, _) => text.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        return new Grid { Children = { box, text } };
    }

    private static void OnEnter(TextBox box, Action action) => box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; action(); } };

    private static Grid Line(params (string Width, UIElement Child)[] cells)
    {
        var line = Columns(cells);
        line.Margin = new Thickness(16, 0, 16, 14);
        for (int i = 1; i < cells.Length; i++) ((FrameworkElement)cells[i].Child).Margin = new Thickness(10, 0, 0, 0);
        return line;
    }

    private static Grid Columns(params (string Width, UIElement Child)[] cells)
    {
        var grid = new Grid();
        foreach (var (width, child) in cells)
        {
            Grid.SetColumn(child, grid.ColumnDefinitions.Count);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width == "*" ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            grid.Children.Add(child);
        }
        return grid;
    }
}
