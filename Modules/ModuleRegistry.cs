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

public class AntigravityModule : IPodCardModule
{
    public const string ModuleId = "antigravity";

    public string Id => ModuleId;
    public string Name => "Antigravity";
    public string Description => "Desktop companion for Google Antigravity code agent";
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
            if (e.PropertyName == nameof(SettingsService.EnableAntigravity))
            {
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
            bool expanded = state.IsExpanded;
            var visibility = current switch
            {
                PetState.NeedsApproval => CardVisibility.Expanded,
                PetState.Ready => expanded ? CardVisibility.Expanded : CardVisibility.Mini,
                _ => expanded ? CardVisibility.Expanded : CardVisibility.Normal
            };
            // The Ready summary is a compact 40-high row even when shown at full width.
            double minHeight = current == PetState.Ready ? PodVisualSpec.CardHeightCollapsed : PodVisualSpec.CardHeightExpandedMinimum;
            return new CardPresentation(
                visibility,
                PodVisualSpec.GetCardColor(current),
                $"{current}|{expanded}",
                minHeight,
                HoldsPointerCriticalUi: current == PetState.NeedsApproval);
        }
    }

    public FrameworkElement CreateContentView() => new PillContentView();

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
    public static ObservableCollection<IModule> Modules { get; } = new()
    {
        new AntigravityModule(),
        new Calendar.CalendarModule()
    };

    public static IModule? Get(string id) => Modules.FirstOrDefault(m => m.Id == id);
}
