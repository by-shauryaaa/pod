using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using AgyPet.Models;
using AgyPet.State;

namespace AgyPet.Controls;

public class PillViewState : INotifyPropertyChanged
{
    private Visibility _visibilityReady = Visibility.Visible;
    private Visibility _visibilityWorkingCollapsed = Visibility.Collapsed;
    private Visibility _visibilityWorkingExpanded = Visibility.Collapsed;
    private Visibility _visibilityApproval = Visibility.Collapsed;
    private Visibility _visibilityError = Visibility.Collapsed;
    private Visibility _visibilityDone = Visibility.Collapsed;
    private Visibility _visibilityQueueBadge = Visibility.Collapsed;

    private string _title = "Ready";
    private string _project = "";
    private string _detail = "";
    private string _queueBadgeText = "";

    public Visibility VisibilityReady
    {
        get => _visibilityReady;
        set => SetField(ref _visibilityReady, value);
    }

    public Visibility VisibilityWorkingCollapsed
    {
        get => _visibilityWorkingCollapsed;
        set => SetField(ref _visibilityWorkingCollapsed, value);
    }

    public Visibility VisibilityWorkingExpanded
    {
        get => _visibilityWorkingExpanded;
        set => SetField(ref _visibilityWorkingExpanded, value);
    }

    public Visibility VisibilityApproval
    {
        get => _visibilityApproval;
        set => SetField(ref _visibilityApproval, value);
    }

    public Visibility VisibilityError
    {
        get => _visibilityError;
        set => SetField(ref _visibilityError, value);
    }

    public Visibility VisibilityDone
    {
        get => _visibilityDone;
        set => SetField(ref _visibilityDone, value);
    }

    public Visibility VisibilityQueueBadge
    {
        get => _visibilityQueueBadge;
        set => SetField(ref _visibilityQueueBadge, value);
    }

    public string Title
    {
        get => _title;
        set => SetField(ref _title, value);
    }

    public string Project
    {
        get => _project;
        set => SetField(ref _project, value);
    }

    public string Detail
    {
        get => _detail;
        set => SetField(ref _detail, value);
    }

    public string QueueBadgeText
    {
        get => _queueBadgeText;
        set => SetField(ref _queueBadgeText, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}

public partial class PillContentView : UserControl
{
    public PillViewState ViewModel { get; } = new();

    public PillContentView()
    {
        InitializeComponent();
        DataContext = ViewModel;
    }

    public void ApplySnapshot(PetStateManager state)
    {
        ViewModel.Title = state.CurrentTitle;
        ViewModel.Project = state.CurrentProject;
        ViewModel.Detail = state.CurrentDetail;
        ViewModel.QueueBadgeText = state.QueueBadgeText;

        ViewModel.VisibilityReady = state.VisibilityReady;
        ViewModel.VisibilityWorkingCollapsed = state.VisibilityWorkingCollapsed;
        ViewModel.VisibilityWorkingExpanded = state.VisibilityWorkingExpanded;
        ViewModel.VisibilityApproval = state.VisibilityApproval;
        ViewModel.VisibilityError = state.VisibilityError;
        ViewModel.VisibilityDone = state.VisibilityDone;
        ViewModel.VisibilityQueueBadge = state.VisibilityQueueBadge;
    }

    private void BtnDeny_Click(object sender, RoutedEventArgs e)
    {
        PetStateManager.Instance.ResolveActiveApproval("deny");
    }

    private void BtnAllow_Click(object sender, RoutedEventArgs e)
    {
        PetStateManager.Instance.ResolveActiveApproval("allow");
    }
}
