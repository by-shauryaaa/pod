using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using AgyPet.Models;

namespace AgyPet.State;

public class PetStateManager : INotifyPropertyChanged
{
    private static readonly Lazy<PetStateManager> _instance = new(() => new PetStateManager());
    public static PetStateManager Instance => _instance.Value;

    private PetState _currentState = PetState.Idle;
    private string _currentTitle = "Antigravity Pet";
    private string _currentProject = "";
    private string _currentProjectPath = "";
    private string _currentDetail = "";
    private ApprovalItem? _activeApproval;
    private readonly DispatcherTimer _autoResetTimer;
    private readonly DispatcherTimer _statusFadeTimer;

    public ObservableCollection<ApprovalItem> PendingApprovals { get; } = new();

    public PetState CurrentState
    {
        get => _currentState;
        set => SetField(ref _currentState, value);
    }

    public string CurrentTitle
    {
        get => _currentTitle;
        set => SetField(ref _currentTitle, value);
    }

    public string CurrentProject
    {
        get => _currentProject;
        set => SetField(ref _currentProject, value);
    }

    public string CurrentProjectPath
    {
        get => _currentProjectPath;
        set => SetField(ref _currentProjectPath, value);
    }

    public string CurrentDetail
    {
        get => _currentDetail;
        set => SetField(ref _currentDetail, value);
    }

    public ApprovalItem? ActiveApproval
    {
        get => _activeApproval;
        set => SetField(ref _activeApproval, value);
    }

    public int PendingCount => PendingApprovals.Count;

    public event PropertyChangedEventHandler? PropertyChanged;

    private PetStateManager()
    {
        _autoResetTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(6)
        };
        _autoResetTimer.Tick += (s, e) =>
        {
            _autoResetTimer.Stop();
            if (PendingApprovals.Count == 0)
            {
                CurrentState = PetState.Idle;
                CurrentTitle = "Ready";
                CurrentDetail = "";
            }
        };

        _statusFadeTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(8)
        };
        _statusFadeTimer.Tick += (s, e) =>
        {
            _statusFadeTimer.Stop();
            if (CurrentState == PetState.Working && PendingApprovals.Count == 0)
            {
                CurrentDetail = "";
            }
        };
    }

    public void OnStatusMessage(IpcMessage msg)
    {
        RunOnUi(() =>
        {
            _autoResetTimer.Stop();

            if (!string.IsNullOrWhiteSpace(msg.Project))
            {
                CurrentProject = msg.Project;
                CurrentProjectPath = msg.ProjectPath;
            }

            // Do not override active approval UI with a background status update
            if (PendingApprovals.Count > 0)
            {
                return;
            }

            CurrentState = msg.State;
            CurrentTitle = string.IsNullOrWhiteSpace(msg.Title) ? "Working..." : msg.Title;
            CurrentDetail = msg.Text;

            _statusFadeTimer.Stop();
            if (!string.IsNullOrWhiteSpace(CurrentDetail))
            {
                _statusFadeTimer.Start();
            }
        });
    }

    public void OnDoneMessage(IpcMessage msg)
    {
        RunOnUi(() =>
        {
            if (!string.IsNullOrWhiteSpace(msg.Project))
            {
                CurrentProject = msg.Project;
                CurrentProjectPath = msg.ProjectPath;
            }

            if (PendingApprovals.Count > 0)
            {
                return;
            }

            CurrentState = msg.State == PetState.Error ? PetState.Error : PetState.Done;
            CurrentTitle = msg.State == PetState.Error ? "Task Error" : "Task Finished!";
            CurrentDetail = string.IsNullOrWhiteSpace(msg.Text) ? "" : msg.Text;

            _autoResetTimer.Stop();
            _autoResetTimer.Start();
        });
    }

    public void EnqueueApproval(ApprovalItem item)
    {
        RunOnUi(() =>
        {
            _autoResetTimer.Stop();
            _statusFadeTimer.Stop();

            PendingApprovals.Add(item);
            OnPropertyChanged(nameof(PendingCount));

            if (ActiveApproval == null)
            {
                ActiveApproval = item;
                CurrentState = PetState.NeedsApproval;
                CurrentTitle = item.Title;
                CurrentProject = item.Project;
                CurrentProjectPath = item.ProjectPath;
                CurrentDetail = item.Detail;
            }
        });
    }

    public void ResolveApproval(string id, string decision, string? reason = null)
    {
        RunOnUi(() =>
        {
            ApprovalItem? target = null;
            for (int i = 0; i < PendingApprovals.Count; i++)
            {
                if (PendingApprovals[i].Id == id)
                {
                    target = PendingApprovals[i];
                    PendingApprovals.RemoveAt(i);
                    break;
                }
            }

            if (target != null)
            {
                target.CompletionSource.TrySetResult(new ApprovalDecision
                {
                    Id = id,
                    Decision = decision,
                    Reason = reason
                });
            }

            OnPropertyChanged(nameof(PendingCount));

            if (PendingApprovals.Count > 0)
            {
                var next = PendingApprovals[0];
                ActiveApproval = next;
                CurrentState = PetState.NeedsApproval;
                CurrentTitle = next.Title;
                CurrentProject = next.Project;
                CurrentProjectPath = next.ProjectPath;
                CurrentDetail = next.Detail;
            }
            else
            {
                ActiveApproval = null;
                CurrentState = PetState.Working;
                CurrentTitle = "Continuing task...";
                CurrentDetail = "";
                _autoResetTimer.Stop();
                _statusFadeTimer.Start();
            }
        });
    }

    public void ResolveActiveApproval(string decision)
    {
        if (ActiveApproval != null)
        {
            ResolveApproval(ActiveApproval.Id, decision);
        }
    }

    private void RunOnUi(Action action)
    {
        if (Application.Current?.Dispatcher != null && !Application.Current.Dispatcher.CheckAccess())
        {
            Application.Current.Dispatcher.Invoke(action);
        }
        else
        {
            action();
        }
    }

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
