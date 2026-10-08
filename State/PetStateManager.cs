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

    private PetState _currentState = PetState.Ready;
    private bool _isExpanded = false;
    private string _currentTitle = "Ready";
    private string _currentProject = "";
    private string _currentProjectPath = "";
    private string _currentDetail = "";
    private string _currentExtraText = "";
    private int _editCount = 0;
    private ApprovalItem? _activeApproval;
    private readonly DispatcherTimer _autoResetTimer;

    public ObservableCollection<ApprovalItem> PendingApprovals { get; } = new();

    public PetState CurrentState
    {
        get => _currentState;
        set
        {
            if (SetField(ref _currentState, value))
            {
                OnPropertyChanged(nameof(IsWorkingCollapsed));
                OnPropertyChanged(nameof(IsWorkingExpanded));
                OnPropertyChanged(nameof(IsApproval));
                OnPropertyChanged(nameof(IsDone));
                OnPropertyChanged(nameof(IsError));
                OnPropertyChanged(nameof(IsReady));
                OnPropertyChanged(nameof(VisibilityReady));
                OnPropertyChanged(nameof(VisibilityWorkingCollapsed));
                OnPropertyChanged(nameof(VisibilityWorkingExpanded));
                OnPropertyChanged(nameof(VisibilityApproval));
                OnPropertyChanged(nameof(VisibilityError));
                OnPropertyChanged(nameof(VisibilityDone));
            }
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (SetField(ref _isExpanded, value))
            {
                OnPropertyChanged(nameof(IsWorkingCollapsed));
                OnPropertyChanged(nameof(IsWorkingExpanded));
                OnPropertyChanged(nameof(VisibilityWorkingCollapsed));
                OnPropertyChanged(nameof(VisibilityWorkingExpanded));
            }
        }
    }

    public bool IsReady => CurrentState == PetState.Ready;
    public bool IsWorkingCollapsed => CurrentState == PetState.Working && !IsExpanded;
    public bool IsWorkingExpanded => CurrentState == PetState.Working && IsExpanded;
    public bool IsApproval => CurrentState == PetState.NeedsApproval;
    public bool IsDone => CurrentState == PetState.Done;
    public bool IsError => CurrentState == PetState.Error;

    public Visibility VisibilityReady => IsReady ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityWorkingCollapsed => IsWorkingCollapsed ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityWorkingExpanded => IsWorkingExpanded ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityApproval => IsApproval ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityError => IsError ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityDone => IsDone ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityQueueBadge => HasQueueBadge ? Visibility.Visible : Visibility.Collapsed;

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

    public string CurrentExtraText
    {
        get => _currentExtraText;
        set => SetField(ref _currentExtraText, value);
    }

    public int EditCount
    {
        get => _editCount;
        set => SetField(ref _editCount, value);
    }

    public ApprovalItem? ActiveApproval
    {
        get => _activeApproval;
        set => SetField(ref _activeApproval, value);
    }

    public int PendingCount => PendingApprovals.Count;

    public string QueueBadgeText => PendingApprovals.Count > 1 ? $"1/{PendingApprovals.Count}" : "";
    public bool HasQueueBadge => PendingApprovals.Count > 1;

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
            if (PendingApprovals.Count == 0 && (CurrentState == PetState.Done || CurrentState == PetState.Error))
            {
                ResetToReady();
            }
        };
    }

    public void ToggleExpanded()
    {
        RunOnUi(() =>
        {
            if (CurrentState == PetState.Working)
            {
                IsExpanded = !IsExpanded;
            }
        });
    }

    public void ResetToReady()
    {
        RunOnUi(() =>
        {
            _autoResetTimer.Stop();
            CurrentState = PetState.Ready;
            CurrentTitle = "Ready";
            CurrentDetail = "";
            CurrentExtraText = "";
            IsExpanded = false;
        });
    }

    private string _lastFailedStep = "";

    public void OnPreInvocation(IpcMessage msg)
    {
        RunOnUi(() =>
        {
            EditCount = 0;
            _lastFailedStep = "";
            if (!string.IsNullOrWhiteSpace(msg.Project))
            {
                CurrentProject = msg.Project;
                CurrentProjectPath = msg.ProjectPath;
            }
        });
    }

    public void OnPostTool(IpcMessage msg)
    {
        RunOnUi(() =>
        {
            if (!string.IsNullOrWhiteSpace(msg.Text))
            {
                // Error occurred during tool execution
                _lastFailedStep = !string.IsNullOrWhiteSpace(msg.Detail) ? $"{msg.Detail} failed" : (!string.IsNullOrWhiteSpace(msg.Tool) ? $"{msg.Tool} failed" : msg.Text);
            }
            else if (!string.IsNullOrWhiteSpace(msg.Tool))
            {
                string tool = msg.Tool.ToLowerInvariant();
                if (tool.Contains("write_to_file") || tool.Contains("replace_file_content"))
                {
                    EditCount++;
                }
            }
        });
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

            if (msg.EditCount >= 0)
            {
                EditCount = msg.EditCount;
            }

            // Do not override active approval UI with a background status update
            if (PendingApprovals.Count > 0)
            {
                return;
            }

            CurrentState = PetState.Working;
            CurrentTitle = string.IsNullOrWhiteSpace(msg.Title) ? "Working..." : msg.Title;
            CurrentDetail = msg.Detail ?? msg.Text ?? "";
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

            if (msg.State == PetState.Error)
            {
                CurrentState = PetState.Error;
                CurrentTitle = "Task failed";
                CurrentDetail = !string.IsNullOrWhiteSpace(_lastFailedStep)
                    ? _lastFailedStep
                    : (string.IsNullOrWhiteSpace(msg.Detail) ? (msg.Text ?? "Error") : msg.Detail);
            }
            else if (msg.State == PetState.Done)
            {
                CurrentState = PetState.Done;
                CurrentTitle = "Task finished";
                if (EditCount > 0)
                {
                    CurrentDetail = $"Edited {EditCount} file{(EditCount == 1 ? "" : "s")}";
                }
                else
                {
                    CurrentDetail = string.IsNullOrWhiteSpace(msg.Detail) || msg.Detail == "Completed" ? "" : msg.Detail;
                }
            }
            else
            {
                // Cancellation or other -> return to Ready
                ResetToReady();
                return;
            }

            _autoResetTimer.Stop();
            _autoResetTimer.Start();
        });
    }

    public void EnqueueApproval(ApprovalItem item)
    {
        RunOnUi(() =>
        {
            _autoResetTimer.Stop();

            PendingApprovals.Add(item);
            OnPropertyChanged(nameof(PendingCount));
            OnPropertyChanged(nameof(QueueBadgeText));
            OnPropertyChanged(nameof(HasQueueBadge));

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
            OnPropertyChanged(nameof(QueueBadgeText));
            OnPropertyChanged(nameof(HasQueueBadge));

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
