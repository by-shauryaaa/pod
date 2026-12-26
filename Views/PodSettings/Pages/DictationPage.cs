using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Dictation;
using AgyPet.Native;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class DictationPage : SettingsPage
{
    public override string Id => "dictation";

    private static SettingsService Settings => SettingsService.Instance;
    private static DictationModule? Module => ModuleRegistry.Get(DictationModule.ModuleId) as DictationModule;

    private readonly StackPanel _mainStack;
    private readonly CheckBox _enableSwitch, _doubleTap, _pauseMusic, _offInFullScreen, _keepReady, _keepRecordings, _tidyUp, _copyUnpasted, _keepRecent;
    private readonly WordLists _lists = new();
    private readonly ShortcutBox _shortcut, _handsFree;
    private readonly TextBlock _shortcutNote, _handsFreeNote, _microphoneNote;
    private readonly Button _reset, _clear;
    private readonly ComboBox _microphone;
    private readonly Dictionary<DictationLook, RadioButton> _looks = new();
    private readonly Border _speechModel;

    // The model row is only rebuilt when it says something else, so its button survives every percent.
    private readonly Border _model = new();
    private readonly ScaleTransform _filled = new(0, 1);
    private TextBlock? _modelDetail;
    private string _modelShown = "";
    private ModelDownload? _download;
    private bool _loading;

    public DictationPage()
    {
        var settings = Settings.Dictation;
        _enableSwitch = SettingsUi.Switch(Settings.DictationEnabled, on => { if (!_loading) Settings.DictationEnabled = on; }, "Enable Dictation");
        var (root, body) = SettingsUi.ModPage(new ModInfo("dictation", "Dictation", "Hold a key, talk, and your words are typed for you.",
            ModColors.Dictation, SettingsIcons.Dictation), _enableSwitch);
        _mainStack = body;
        Content = root;

        Add("SPEECH MODEL", "model", SettingsUi.Card(_model));

        _shortcutNote = Note();
        _shortcut = new ShortcutBox("Dictation shortcut", () => Settings.Dictation.Shortcut, s => Choose(s, handsFree: false));
        _shortcut.RecordingChanged += on => { if (on) _shortcutNote.Text = "Press the keys you want. Esc leaves it as it was."; else RefreshShortcuts(); };
        _reset = SettingsUi.Button("Reset", () => Choose(new(KeyMods.None, DictationShortcut.CapsLockKey), handsFree: false), "Reset the dictation shortcut to Caps Lock");
        _doubleTap = Toggle(settings.DoubleTap, (d, on) => d.DoubleTap = on, "Double-tap for hands-free");
        _handsFreeNote = Note();
        _handsFree = new ShortcutBox("Hands-free shortcut", () => Settings.Dictation.HandsFreeShortcut, s => Choose(s, handsFree: true));
        _handsFree.RecordingChanged += on => { if (on) _handsFreeNote.Text = "Press the keys you want. Esc leaves it as it was."; else RefreshShortcuts(); };
        _clear = SettingsUi.Button("Clear", () => Settings.UpdateDictation(d => d.HandsFreeShortcut = ""), "Clear the hands-free shortcut");
        Add("SHORTCUT", "shortcut", SettingsUi.Card(
            SettingsUi.Row("Shortcut", _shortcutNote, _shortcut, _reset),
            SettingsUi.Row("Double-tap for hands-free", "Talk without holding. Press once more to finish.", _doubleTap),
            SettingsUi.Row("Hands-free shortcut", _handsFreeNote, _handsFree, _clear)),
            SettingsUi.Note("Your shortcut does its normal job while an app that runs as administrator is in front. If Wispr Flow or Handy uses the same keys, close it or pick others here."));

        Add("LOOK", "look", SettingsUi.Card(LookCards()));

        _microphoneNote = Note("Uses the one Windows uses.");
        _microphone = SettingsUi.Select(new[] { ("", "Windows default") }, "", id => { if (!_loading) Settings.UpdateDictation(d => d.Microphone = id); }, "Microphone");
        _microphone.MaxWidth = 260;
        _pauseMusic = Toggle(settings.PauseMusic, (d, on) => d.PauseMusic = on, "Pause music and videos");
        _offInFullScreen = Toggle(settings.OffInFullScreen, (d, on) => d.OffInFullScreen = on, "Off in full-screen apps");
        _keepReady = Toggle(settings.KeepReady, (d, on) => d.KeepReady = on, "Keep ready");
        Add("WHILE YOU TALK", "talk", SettingsUi.Card(
            SettingsUi.Row("Microphone", _microphoneNote, _microphone),
            SettingsUi.Row("Pause music and videos", "They play again when your text is in.", _pauseMusic),
            SettingsUi.Row("Off in full-screen apps", "The shortcut is always off in full-screen games.", _offInFullScreen),
            SettingsUi.Row("Keep ready", "Starts faster, but uses about 0.6 GB of memory all the time. Otherwise that\u2019s freed after 15 minutes.", _keepReady)));

        _tidyUp = Toggle(settings.TidyUp, (d, on) => d.TidyUp = on, "Tidy up");
        Add("YOUR WORDS", "words", SettingsUi.Card(_lists.WordsRow, _lists.ReplacementsRow,
            SettingsUi.Row("Tidy up", "Leaves out \u201Cuh\u201D, \u201Cum\u201D and words you said twice by accident.", _tidyUp)));

        if (SettingsUi.MiniRow("dictation.talk") is { } mini) Add("MINIS", "mini", SettingsUi.Card(mini));

        _copyUnpasted = Toggle(settings.CopyUnpasted, (d, on) => d.CopyUnpasted = on, "Copy text that couldn\u2019t be typed");
        _keepRecent = Toggle(settings.KeepRecent, (d, on) => d.KeepRecent = on, "Remember recent dictations");
        Add("YOUR TEXT", "text", SettingsUi.Card(
            SettingsUi.Row("Copy text that couldn\u2019t be typed", "It replaces what you copied before. Off, pod waits with a copy button instead.", _copyUnpasted),
            SettingsUi.Row("Remember recent dictations", $"Your last {DictationModule.MostRecent} are in pod\u2019s drawer until pod closes. Off keeps only the last one.", _keepRecent)));

        Add("PRIVACY", "privacy", SettingsUi.Card(SettingsUi.Row("Your voice stays on this PC",
            "Downloading the model is the only time Dictation uses the internet. pod never saves what you say: your recent dictations are only in memory, and gone when it closes.")));

        // For testing only, so these stay behind Developer mode for good.
        _speechModel = SettingsUi.Segmented(ModelStore.All.Select(m => (m.Id, m.Name)).ToArray(), settings.Model,
            id => { if (!_loading) Settings.UpdateDictation(d => d.Model = id); }, "Speech model to test with");
        _keepRecordings = Toggle(settings.KeepRecordings, (d, on) => d.KeepRecordings = on, "Keep recent recordings");
        if (Settings.DeveloperMode)
            Add("TESTING", "testing", SettingsUi.Card(
                SettingsUi.Row("Speech model to test with", "The test window shows your last text and which model wrote it", _speechModel,
                    SettingsUi.Button("Open test window", AgyPet.Views.DictationTestWindow.Open)),
                SettingsUi.Row("Keep recent recordings", $"Your last {Recordings.Most} dictations, only on this PC. Turning it off deletes them",
                    _keepRecordings, SettingsUi.Button("Open folder", OpenRecordings))));

        Refresh();
        AttachDownload();
        // The model can also go without a download: another app may delete its copy.
        if (Module is { } module) module.StatusChanged += StatusChanged;
    }

    private void StatusChanged(object? sender, EventArgs e) => RefreshModel();

    private static TextBlock Note(string text = "") => SettingsUi.CreateTextBlock(text, 12, FontWeights.Medium, "Ps.TextSecondary");

    private CheckBox Toggle(bool on, Action<DictationSettings, bool> set, string name) =>
        SettingsUi.Switch(on, value => { if (!_loading) Settings.UpdateDictation(d => set(d, value)); }, name);

    private void Add(string header, string anchor, params UIElement[] content)
    {
        var section = SettingsUi.Section(header, content);
        section.Tag = anchor;
        _mainStack.Children.Add(section);
    }

    // The two faces, moving to a pretend voice.
    private UIElement LookCards()
    {
        var row = new Grid { Margin = new Thickness(12) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var (look, name, column) in new[] { (DictationLook.BigMouth, "Big mouth", 0), (DictationLook.Lines, "Lines", 2) })
        {
            var clock = Stopwatch.StartNew();
            var face = new DictationCardView(() =>
            {
                double now = PodMotion.Decorative ? clock.Elapsed.TotalSeconds + 1 : 1.31; // mid-word when nothing may move
                return new DictationFace(DictationPhase.Listening, 9, now, ago => PretendVoice(now - ago));
            }, () => { }) { IsHitTestVisible = false };
            face.Apply(look, null, handsFree: false);
            var pod = new Border
            {
                Width = PodVisualSpec.GetNormalCardWidth(NormalPodSize.Small) + 6, Height = 46, CornerRadius = new CornerRadius(23), BorderThickness = new Thickness(3), BorderBrush = Brushes.Black,
                Background = new SolidColorBrush(ModColors.Dictation), Child = face, HorizontalAlignment = HorizontalAlignment.Center
            };
            var label = SettingsUi.CreateTextBlock(name, 13, FontWeights.SemiBold, "Ps.Text");
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.Margin = new Thickness(0, 9, 0, 0);
            var choice = new ClickableChoice
            {
                GroupName = "DictationLook", IsChecked = Settings.Dictation.Look == look,
                Content = new StackPanel { Children = { pod, label } }
            };
            choice.SetResourceReference(StyleProperty, "PsPictureChoice");
            AutomationProperties.SetName(choice, $"Look: {name}");
            choice.Click += (_, _) => { if (!_loading && choice.IsChecked == true) Settings.UpdateDictation(d => d.Look = look); };
            Grid.SetColumn(choice, column);
            row.Children.Add(choice);
            _looks[look] = choice;
        }
        return row;
    }

    // Words of different lengths and loudness with pauses between, in seconds.
    private static readonly (double Length, double Level)[] Words =
        [(.3, .7), (.16, .45), (.14, .4), (.26, .8), (.34, 1), (.34, 0), (.42, .75), (.14, .4), (.36, .9), (.4, 0), (.62, .85), (.2, .5), (.3, .95), (.3, 0), (.4, .7), (.5, 1)];

    private static double PretendVoice(double at)
    {
        at = Math.Max(0, at) % 6.2;
        double start = 0;
        foreach (var (length, level) in Words)
        {
            if (at < start) return 0;
            if (at < start + length) return level * Math.Pow(Math.Sin(Math.PI * (at - start) / length), .6);
            start += length + .07;
        }
        return 0;
    }

    private void AttachDownload()
    {
        if (_download == Module?.Download) return;
        if (_download != null) _download.Changed -= RefreshModel;
        _download = Module?.Download;
        if (_download != null) _download.Changed += RefreshModel;
        RefreshModel();
    }

    private void RefreshModel()
    {
        if (_download is not { } d) return;
        var (title, detail) = DictationModule.Describe(d);
        _filled.ScaleX = d.Percent / 100.0;
        string shown = $"{title}|{d.State}|{d.IsOwn}|{DictationModule.DownloadLabel(d)}";
        if (shown == _modelShown) { _modelDetail!.Text = detail; return; }
        _modelShown = shown;
        _modelDetail = Note(detail);
        var buttons = new List<UIElement>();
        if (d.State is ModelState.Downloading or ModelState.Checking) buttons.Add(SettingsUi.Button("Cancel", d.Stop, "Cancel the download"));
        else if (d.State == ModelState.Missing)
        {
            // What was saved takes up space too.
            if (d.Saved > 0) buttons.Add(SettingsUi.Button("Delete", () => _ = DeleteAsync(ask: false), "Delete the unfinished download"));
            if (d.Problem != DownloadProblem.OldProcessor) buttons.Add(SettingsUi.ButtonPrimary(DictationModule.DownloadLabel(d), d.Start));
        }
        else if (d.IsOwn) buttons.Add(SettingsUi.ButtonDanger("Delete\u2026", () => _ = DeleteAsync(ask: true), $"Delete the speech model, {d.Model.Size}"));
        var row = SettingsUi.Row(title, _modelDetail, buttons.ToArray());
        if (d.State is ModelState.Downloading or ModelState.Checking)
        {
            var bar = (Border)DownloadProgressView.Bar(_filled, Brushes.Black, Brushes.Transparent, new Thickness(16, 0, 16, 14));
            bar.SetResourceReference(Border.BackgroundProperty, "Ps.Divider");
            ((Border)bar.Child).SetResourceReference(Border.BackgroundProperty, "Ps.Text");
            _model.Child = new StackPanel { Children = { row, bar } };
        }
        else _model.Child = row;
    }

    private async Task DeleteAsync(bool ask)
    {
        if (Module is not { } module || Window.GetWindow(this) is not { } owner) return;
        if (ask && MessageBox.Show(owner, $"Delete the speech model?\n\nThat frees {module.Download.Model.Size}. Dictation stops working until you download it again.",
                "Delete speech model", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (!await module.DeleteModelAsync() && _modelDetail != null) _modelDetail.Text = "Another program is using the file. Try again in a moment.";
    }

    private void Choose(DictationShortcut shortcut, bool handsFree)
    {
        var note = handsFree ? _handsFreeNote : _shortcutNote;
        string text = shortcut.ToString();
        var now = Settings.Dictation;
        string? refusal = !DictationShortcut.TryParse(text, out _, out string? error) ? error
            : DictationShortcut.Clash(text, handsFree ? now.Shortcut : now.HandsFreeShortcut) ? "Too close to your other dictation shortcut"
            : DictationShortcut.TryParse(Settings.PrivacyHotkey, out var privacy, out _) && privacy == shortcut ? "That\u2019s pod\u2019s Privacy mode shortcut" : null;
        if (refusal != null) { note.Text = $"{refusal}. Nothing changed."; return; }
        Settings.UpdateDictation(d => { if (handsFree) d.HandsFreeShortcut = text; else d.Shortcut = text; });
        RefreshShortcuts();
        if (KeyRecorder.IsTaken(shortcut)) note.Text = "Another app uses this one too. While Dictation is on, it only starts dictating.";
    }

    private void RefreshShortcuts()
    {
        var d = Settings.Dictation;
        _shortcut.Refresh();
        _handsFree.Refresh();
        DictationShortcut.TryParse(d.Shortcut, out var main, out _);
        _shortcutNote.Text = main.IsCapsLock ? "Hold it to talk. Shift + Caps Lock switches capitals." : "Hold it to talk.";
        _handsFreeNote.Text = "Optional. One press starts, one press stops.";
        _reset.Visibility = main.IsCapsLock ? Visibility.Collapsed : Visibility.Visible;
        _clear.Visibility = d.HandsFreeShortcut.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public override void Load() => Task.Run(() =>
    {
        var found = MicCapture.Microphones();
        Dispatcher.BeginInvoke(() => ShowMicrophones(found));
    });

    private void ShowMicrophones(IReadOnlyList<(string Id, string Name)> found)
    {
        string wanted = Settings.Dictation.Microphone;
        _loading = true;
        _microphone.Items.Clear();
        _microphone.Items.Add(new ComboBoxItem { Content = "Windows default", Tag = "" });
        foreach (var (id, name) in found) _microphone.Items.Add(new ComboBoxItem { Content = name, Tag = id });
        bool missing = wanted.Length > 0 && found.All(m => m.Id != wanted);
        if (missing) _microphone.Items.Add(new ComboBoxItem { Content = "Not connected", Tag = wanted });
        SettingsUi.UpdateSelect(_microphone, wanted);
        _loading = false;
        _microphoneNote.Text = missing ? "Yours isn\u2019t connected, so pod uses the one Windows uses." : wanted.Length > 0 ? "If it\u2019s unplugged, pod uses the one Windows uses." : "Uses the one Windows uses.";
    }

    private static void OpenRecordings()
    {
        Directory.CreateDirectory(Recordings.Folder);
        Process.Start(new ProcessStartInfo(Recordings.Folder) { UseShellExecute = true })?.Dispose();
    }

    private void Refresh()
    {
        _loading = true;
        var d = Settings.Dictation;
        _enableSwitch.IsChecked = Settings.DictationEnabled;
        _doubleTap.IsChecked = d.DoubleTap;
        _pauseMusic.IsChecked = d.PauseMusic;
        _offInFullScreen.IsChecked = d.OffInFullScreen;
        _keepReady.IsChecked = d.KeepReady;
        _copyUnpasted.IsChecked = d.CopyUnpasted;
        _keepRecent.IsChecked = d.KeepRecent;
        _keepRecordings.IsChecked = d.KeepRecordings;
        _tidyUp.IsChecked = d.TidyUp;
        _lists.Refresh();
        foreach (var (look, choice) in _looks) choice.IsChecked = d.Look == look;
        SettingsUi.UpdateSegmented(_speechModel, d.Model);
        SettingsUi.UpdateSelect(_microphone, d.Microphone);
        RefreshShortcuts();
        _loading = false;
    }

    public override void OnSettingsChanged(string? propertyName)
    {
        if (propertyName is not (nameof(SettingsService.Dictation) or nameof(SettingsService.DictationEnabled) or null or "")) return;
        Refresh();
        AttachDownload();
    }

    public override void Dispose()
    {
        if (_download != null) _download.Changed -= RefreshModel;
        if (Module is { } module) module.StatusChanged -= StatusChanged;
    }
}
