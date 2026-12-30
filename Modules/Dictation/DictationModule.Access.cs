using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Minis;
using AgyPet.Utils;

namespace AgyPet.Modules.Dictation;

// The ways to dictation other than its shortcut: the model download, the drawer card and the Dictate mini.
public sealed partial class DictationModule
{
    // Starting with a click puts the mouth right under the pointer, so a double click would stop it at once.
    internal static readonly TimeSpan ClickGuard = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan CopiedFor = TimeSpan.FromSeconds(1.5);

    private ModelDownload? _download;
    private TimeSpan _clicksCountFrom;
    private string _status = "";
    private RecentText? _copied;

    // Replaced by tests.
    internal Func<SpeechModel, Action<Action>, ModelDownload> CreateDownload { get; set; } = (model, post) => new ModelDownload(model, post);
    internal Action MakeRoom { get; set; } = () =>
    {
        MainWindow.Instance?.CloseModuleDrawer();
        MainWindow.Instance?.Aod.EndPeek();
    };

    public ModelDownload Download
    {
        get
        {
            if (_download != null) return _download;
            var dispatcher = Dispatcher.CurrentDispatcher;
            _download = CreateDownload(ModelStore.Get(SettingsService.Instance.Dictation.Model), action => dispatcher.BeginInvoke(action));
            _download.Changed += DownloadChanged;
            return _download;
        }
    }

    // Raised when Status changes, such as every percent of a download.
    public event EventHandler? StatusChanged;

    // For the Overview tile.
    public string Status => Download.State switch
    {
        ModelState.Ready => DictationShortcut.TryParse(SettingsService.Instance.Dictation.Shortcut, out var key, out _) ? key.Display : "On",
        ModelState.Downloading => $"Downloading {Download.Percent}%",
        ModelState.Checking => "Checking",
        _ => Download.Problem == DownloadProblem.OldProcessor ? "Can\u2019t run here" : Download.Problem != DownloadProblem.None ? "Download stopped" : "Needs a download"
    };

    private void DownloadChanged()
    {
        // Ready to dictate with, or no longer.
        if (_started && IsEnabled && (Download.State == ModelState.Ready) != (_session != null)) Apply();
        AnnounceStatus();
    }

    private void AnnounceStatus()
    {
        string status = $"{Status}|{Download.Problem}|{IsEnabled}";
        if (status == _status) return;
        _status = status;
        StatusChanged?.Invoke(this, EventArgs.Empty);
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    // The engine has the model open, so it stops first.
    public async Task<bool> DeleteModelAsync()
    {
        _deleting = true;
        try
        {
            Apply();
            return await Download.DeleteAsync();
        }
        finally
        {
            _deleting = false;
            Apply();
        }
    }

    // Hands-free, from the drawer or the always-on display. The text goes where you were typing: clicking pod doesn't move that.
    public void Talk()
    {
        if (_session is not { IsBusy: false } session || session.Phase == DictationPhase.Working) return;
        MakeRoom();
        _clicksCountFrom = Monotonic.Elapsed + ClickGuard;
        session.ToggleHandsFree(Monotonic.Elapsed);
        OnSessionChanged();
    }

    // What to say about the model, in Settings and in the drawer.
    public static (string Title, string Detail) Describe(ModelDownload d)
    {
        static string Mb(long bytes) => bytes >= 10_000_000_000 ? $"{bytes / 1e9:0} GB" : $"{Math.Max(0, bytes) / 1e6:0} MB";
        string kept = d.Saved > 0 ? $"{d.Percent}% is saved. It carries on from there." : "";
        string drive = System.IO.Path.GetPathRoot(ModelStore.Folder)?.TrimEnd('\\') ?? "This drive";
        return (d.State, d.Problem) switch
        {
            (ModelState.Ready, _) => ("Ready", d.IsOwn ? $"{d.Model.Size} on this PC. Runs without internet." : "Uses the copy another app downloaded. Runs without internet."),
            (ModelState.Checking, _) => ("Checking the download", "Making sure nothing got damaged on the way."),
            (ModelState.Downloading, _) => ("Downloading", $"{Mb(d.Saved)[..^3]} of {d.Model.Size}" + TimeLeft(d)),
            (_, DownloadProblem.NoInternet) => ("No internet", kept.Length > 0 ? kept : "Check your connection and try again."),
            (_, DownloadProblem.NotEnoughSpace) => ("Not enough space", $"It needs {Mb(ModelDownload.SpaceNeeded(d.Model.FileSize - d.Saved))}, and {drive} has {Mb(d.FreeBytes)} free."),
            (_, DownloadProblem.Damaged) => ("The download was damaged", "pod deleted it, so nothing broken is left. Please download it again."),
            (_, DownloadProblem.Unavailable) => ("Can\u2019t download it right now", "The website that has it isn\u2019t answering properly. Try again later."),
            (_, DownloadProblem.CannotSave) => ("Couldn\u2019t save it", "Windows didn\u2019t let pod write the file."),
            (_, DownloadProblem.OldProcessor) => ("Can\u2019t run on this PC", "Dictation needs a newer processor than this one."),
            _ => d.Saved > 0 ? ("Download paused", kept) : ("Download the speech model", $"{d.Model.Size}, once. After that Dictation works without internet.")
        };
    }

    private static string TimeLeft(ModelDownload d)
    {
        if (d.Speed <= 0) return "";
        double minutes = (d.Model.FileSize - d.Saved) / d.Speed / 60;
        return minutes < 1 ? ", less than a minute left" : minutes < 90 ? $", about {Math.Ceiling(minutes):0} min left" : $", about {minutes / 60:0} hours left";
    }

    // What the button that starts or restarts the download says.
    public static string DownloadLabel(ModelDownload d) => d.Problem is DownloadProblem.None or DownloadProblem.Damaged
        ? d.Saved > 0 ? "Carry on" : $"Download {d.Model.Size}" : "Try again";

    public Geometry LauncherIcon => WaveLips.Still;
    public bool MovingTitle => true;
    public Color LauncherColor => PodPalette.Pink;
    // The automatic card is a face that follows your voice, which says nothing in a drawer.
    public CardPresentation? DrawerCard => null;

    public DrawerHome? Home
    {
        get
        {
            var d = Download;
            if (d.State is ModelState.Downloading or ModelState.Checking)
                return new("Getting ready", d.State == ModelState.Checking ? null : $"{d.Percent}%", "Getting ready", "downloading", () => new FrameworkElement[]
                    { new DownloadProgressView(d), PodHome.Row(Button("Cancel", d.Stop, filled: false)) });

            string key = DictationShortcut.TryParse(SettingsService.Instance.Dictation.Shortcut, out var shortcut, out _) ? shortcut.Display : "your shortcut";
            if (d.State != ModelState.Ready)
            {
                var (title, detail) = d.Problem != DownloadProblem.None || d.Saved > 0 ? Describe(d)
                    : ("Talk to type", $"Hold {key} and talk. Your words land where you\u2019re typing.");
                string open = d.Problem switch { DownloadProblem.Damaged => "Damaged file", DownloadProblem.Unavailable => "Can\u2019t download", DownloadProblem.OldProcessor => "Can\u2019t run here", _ => title };
                if (d.Problem == DownloadProblem.OldProcessor) return new(open, null, open, open, () => new FrameworkElement[] { PodHome.Note(detail, "Allo") });
                return new(open, null, open, $"{open}|{detail}", () => new FrameworkElement[]
                    { PodHome.Note(detail, "Allo"), PodHome.Row(Button(DownloadLabel(d), d.Start, filled: true)) });
            }

            System.Windows.Controls.Button TalkButton() => Button("Talk", Talk, filled: true);
            if (_recent.Count == 0)
                return new("Say something", null, "Say something", "ready|" + key, () => new FrameworkElement[]
                    { PodHome.Note($"Hold {key}, or press Talk and don\u2019t hold anything.", "Allo"), PodHome.Row(TalkButton()) });

            bool hidden = PodPrivacy.Hides(PodPrivacy.Dictation);
            return new("Last words", null, "Last words", $"{hidden}|{(_copied is { } c ? _recent.IndexOf(c) : -1)}|{_recentVersion}", () => RecentParts(hidden, TalkButton()));
        }
    }

    private static System.Windows.Controls.Button Button(string label, Action action, bool filled) => PodHome.Button(label, action, filled, PodPalette.Pink, "Allo", moves: true);

    private IEnumerable<FrameworkElement> RecentParts(bool hidden, System.Windows.Controls.Button talk)
    {
        var last = _recent[0];
        yield return PodHome.Quote(hidden ? "Hidden by Privacy mode" : last.Text);
        if (last.Unsure && !hidden) yield return PodHome.Small("Hard to hear, so check it");
        yield return PodHome.Row(PodHome.Round(_copied == last ? SystemShapes.Check : SystemShapes.Copy, _copied == last ? "Copied" : "Copy", () => _ = CopyRecentAsync(last)), talk);
        if (hidden) yield break;
        if (_recent.Count > 1) yield return PodHome.Small("Earlier");
        foreach (var one in _recent.Skip(1))
            yield return PodHome.CopyRow(one.Text, one.At.ToString("t"), _copied == one ? SystemShapes.Check : one.Unsure ? SystemShapes.Hearing : SystemShapes.Copy,
                $"{(_copied == one ? "Copied" : "Copy")}: {one.Text}", one.Text + (one.Unsure ? "\n\nHard to hear, so check it" : ""), () => _ = CopyRecentAsync(one));
        yield return PodHome.Row(Button("Clear", ForgetRecent, filled: false));
    }

    public const int MostRecent = 10;

    // Newest first, and only in memory. Never what went into a password box, as far as the app says it is one.
    private sealed class RecentText(string text, DateTime at, bool unsure)
    {
        public string Text => text;
        public DateTime At => at;
        public bool Unsure => unsure;
    }

    private readonly List<RecentText> _recent = new();
    private int _recentVersion;

    public string? LastText => _recent.FirstOrDefault()?.Text;

    internal void Remember(string text, bool unsure = false)
    {
        _recent.Insert(0, new(text, DateTime.Now, unsure));
        _recentVersion++;
        TrimRecent();
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    private void TrimRecent()
    {
        int most = SettingsService.Instance.Dictation.KeepRecent ? MostRecent : 1;
        if (_recent.Count <= most) return;
        _recent.RemoveRange(most, _recent.Count - most);
        _recentVersion++;
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ForgetRecent()
    {
        if (_recent.Count == 0) return;
        _recent.Clear();
        _recentVersion++;
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task CopyRecentAsync(RecentText one)
    {
        if (!await CopyAsync(one.Text)) return;
        _copied = one;
        PresentationChanged?.Invoke(this, EventArgs.Empty);
        await Task.Delay(CopiedFor);
        if (_copied != one) return; // another was copied since
        _copied = null;
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    private TalkMini? _mini;
    public IReadOnlyList<IMiniProvider> Minis => new[] { _mini ??= new TalkMini(this) };

    // A pink pill on the always-on display that starts hands-free. Hidden while there's nothing to dictate with.
    private sealed class TalkMini : IMiniProvider
    {
        private readonly DictationModule _module;
        private bool _shown;

        public TalkMini(DictationModule module)
        {
            _module = module;
            _shown = MiniPresentation.Visible;
            module.StatusChanged += (_, _) =>
            {
                if (_shown == MiniPresentation.Visible) return;
                _shown = !_shown;
                MiniPresentationChanged?.Invoke(this, EventArgs.Empty);
            };
        }

        public string MiniId => "dictation.talk";
        public string MiniName => "Dictate";
        public string MiniDescription => "Start talking from the always-on display";
        public Geometry MiniIcon => WaveLips.Still;
        public bool MovingMini => true;
        public bool DefaultEnabled => false;
        public MiniPresentation MiniPresentation => _module.IsEnabled && _module.Download.State == ModelState.Ready
            ? new(true, WaveLips.Still, "Dictate", PodPalette.Pink) : MiniPresentation.Hidden;
        public event EventHandler? MiniPresentationChanged;
        public void OnMiniClicked() => _module.Talk();
    }
}
