using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Models;
using AgyPet.Native;
using AgyPet.State;
using AgyPet.Utils;

namespace AgyPet.Modules;

public interface IModule : INotifyPropertyChanged
{
    string Id { get; }
    string Name { get; }
    string Description { get; }
    bool IsEnabled { get; set; }
    bool HasSettings { get; }
    // Shared normal/expanded width preset; modules cannot supply arbitrary widths.
    NormalPodSize NormalSize => NormalPodSize.Large;
}

public class AntigravityModule : IPodCardModule, IPodModuleAccess
{
    public const string ModuleId = "antigravity";

    public string Id => ModuleId;
    public string Name => "Antigravity";
    public string Description => "Shows what your Google Antigravity agent is doing, and its requests";
    public bool HasSettings => true;
    public NormalPodSize NormalSize => NormalPodSize.Large;

    public bool IsEnabled
    {
        get => SettingsService.Instance.EnableAntigravity;
        set
        {
            if (SettingsService.Instance.EnableAntigravity != value)
            {
                SettingsService.Instance.EnableAntigravity = value;
                OnPropertyChanged();
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private EventHandler? _presentationChanged;
    private bool _stateSubscribed;

    // Subscribes to PetStateManager lazily so creating the registry never builds UI-thread state.
    public event EventHandler? PresentationChanged
    {
        add
        {
            if (!_stateSubscribed)
            {
                _stateSubscribed = true;
                PetStateManager.Instance.PropertyChanged += (s, e) => _presentationChanged?.Invoke(this, EventArgs.Empty);
            }
            _presentationChanged += value;
        }
        remove => _presentationChanged -= value;
    }

    public AntigravityModule()
    {
        SettingsService.Instance.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(SettingsService.EnableAntigravity) ||
                e.PropertyName == nameof(SettingsService.AntigravityAnimatedGradient) ||
                e.PropertyName == nameof(SettingsService.AntigravityHideWhenIdle) ||
                e.PropertyName == nameof(SettingsService.AnimationMode) ||
                e.PropertyName == nameof(SettingsService.PrivacyMode) ||
                e.PropertyName == nameof(SettingsService.PrivacyHides))
            {
                if (e.PropertyName == nameof(SettingsService.EnableAntigravity))
                    OnPropertyChanged(nameof(IsEnabled));
                _presentationChanged?.Invoke(this, EventArgs.Empty);
            }
        };
    }

    public CardPresentation Presentation
    {
        get
        {
            if (!IsEnabled) return CardPresentation.Hidden;
            var state = PetStateManager.Instance;
            var current = state.CurrentState;
            // After a task settles back to Ready, the card stays briefly then goes idle until work resumes.
            if (current == PetState.Ready && state.IsIdle && SettingsService.Instance.AntigravityHideWhenIdle) return CardPresentation.Hidden;
            bool expanded = state.IsExpanded;
            var visibility = current switch
            {
                PetState.NeedsApproval => CardVisibility.Expanded,
                PetState.Ready => expanded ? CardVisibility.Expanded : CardVisibility.Compact,
                _ => expanded ? CardVisibility.Expanded : CardVisibility.Normal
            };
            // The Ready summary is a compact 40-high row even when shown at full width.
            double minHeight = current == PetState.Ready ? PodVisualSpec.CardHeightCollapsed : PodVisualSpec.CardHeightExpandedMinimum;
            return new CardPresentation(
                visibility,
                PodVisualSpec.GetCardColor(current),
                $"{current}|{expanded}",
                minHeight,
                HoldsPointerCriticalUi: current == PetState.NeedsApproval,
                Mesh: AntigravityMeshPalettes.For(current),
                MeshMotion: SettingsService.Instance.AntigravityAnimatedGradient && PodMotion.Decorative);
        }
    }

    public FrameworkElement CreateContentView() => new PillContentView();

    public System.Windows.Media.Geometry LauncherIcon => MaterialSymbols.Antigravity;
    // Its own blue at rest; the state's colours while there is something to show.
    private static bool AtRest => PetStateManager.Instance.CurrentState == PetState.Ready;
    public System.Windows.Media.Color LauncherColor => AtRest ? PodPalette.Blue : PodVisualSpec.GetCardColor(PetStateManager.Instance.CurrentState);
    public MeshPalette? LauncherMesh => AtRest ? null : AntigravityMeshPalettes.For(PetStateManager.Instance.CurrentState);
    public CardPresentation? DrawerCard => AtRest ? null : IPodModuleAccess.LiveCard(this);
    public void ApplyDrawerCard(FrameworkElement view, bool expanded)
    {
        if (view is PillContentView pill) pill.ApplySnapshot(PetStateManager.Instance, expanded);
    }

    // The last finished task, with a way back into its project.
    public DrawerHome? Home
    {
        get
        {
            bool hidden = PodPrivacy.Hides(PodPrivacy.Antigravity);
            var last = PetStateManager.Instance.Conversations.Where(c => c.LastTaskFinishedTime.HasValue)
                .OrderByDescending(c => c.LastTaskFinishedTime).FirstOrDefault();
            if (last == null)
                return new DrawerHome("No tasks yet", null, "No tasks yet", "none", () => new FrameworkElement[]
                {
                    PodHome.Note("Start one in Antigravity and follow it from here."),
                    PodHome.Row(PodHome.Button("Open Antigravity", HomeClicked, filled: true, PodPalette.Blue))
                });
            string project = hidden ? "" : last.Project;
            string task = hidden ? "Last task" : last.ChatName.Length > 0 ? last.ChatName : project.Length > 0 ? project : "Last task";
            string finished = "Finished " + Downloads.TempFileRules.FormatAge(DateTime.UtcNow - last.LastTaskFinishedTime!.Value).ToLowerInvariant();
            return new DrawerHome(task, null, project.Length > 0 ? project : Name, $"{task}|{project}|{finished}", () => new FrameworkElement[]
            {
                PodHome.Giant(task, 28, maxLines: 3), PodHome.Note(finished),
                PodHome.Row(PodHome.Button(project.Length > 0 ? "Open project" : "Open Antigravity", HomeClicked, filled: true, PodPalette.Blue))
            });
        }
    }

    public void HomeClicked()
    {
        var last = PetStateManager.Instance.Conversations.Where(c => c.LastTaskFinishedTime.HasValue)
            .OrderByDescending(c => c.LastTaskFinishedTime).FirstOrDefault();
        AntigravityWindow.FocusProjectOrRecent(last?.Project, last?.ProjectPath);
    }

    public void ApplyContent(FrameworkElement view)
    {
        if (view is PillContentView pill) pill.ApplySnapshot(PetStateManager.Instance);
    }

    public void SetHovered(bool hovered)
    {
        var state = PetStateManager.Instance;
        if (state.IsApproval) return; // Approval pills stay expanded regardless of hover.
        if (hovered)
        {
            if (state.CurrentState == PetState.Ready && !state.HasPreviousTask) return;
            if (!state.IsExpanded) state.IsExpanded = true;
        }
        else if (state.IsExpanded)
        {
            state.IsExpanded = false;
        }
    }

    public void OnCardClicked()
    {
        var state = PetStateManager.Instance;
        int preferredPid = state.ActiveApproval?.Native?.WindowProcessId ?? 0;
        AntigravityWindow.FocusProjectOrRecent(state.CurrentProject, state.CurrentProjectPath, preferredPid);

        if (state.CurrentState is PetState.Done or PetState.Error or PetState.QuotaReached)
        {
            state.ResetToReady();
        }
    }

    protected void OnPropertyChanged([CallerMemberName] string? propName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
    }
}

public static class ModuleRegistry
{
    private static readonly Downloads.DownloadsModule Downloads = new();
    private static readonly Screenshots.ScreenshotsModule Screenshots = new();
    private static readonly Files.FilesModule Files = new(Downloads, Screenshots);

    public static ObservableCollection<IModule> Modules { get; } = new()
    {
        new AntigravityModule(),
        new Calendar.CalendarModule(),
        new Pomodoro.PomodoroModule(),
        Files,
        new Files.FilesCircleModule(Files),
        Downloads,
        new Music.MusicModule(),
        Screenshots,
        new Dictation.DictationModule(),
        new Scrobbler.ScrobblerModule(),
        new SystemMod.SystemModule(),
        new Welcome.WelcomeModule()
    };

    public static IModule? Get(string id) => Modules.FirstOrDefault(m => m.Id == id);
}
