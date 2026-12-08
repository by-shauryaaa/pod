using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Models;
using AgyPet.Native;
using AgyPet.Notifications;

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
    private bool _isApprovalDemo;
    private bool _isDemoMode;
    private bool _wasQuotaReached;

    public bool IsDemoMode
    {
        get => _isDemoMode;
        set => SetField(ref _isDemoMode, value);
    }

    public bool IsApprovalDemo
    {
        get => _isApprovalDemo;
        private set
        {
            if (!SetField(ref _isApprovalDemo, value)) return;
            NotifyApprovalPropertiesChanged();
        }
    }

    public ApprovalCoordinator ApprovalCoordinator { get; }
    public ObservableCollection<ApprovalItem> PendingApprovals => ApprovalCoordinator.PendingApprovals;
    public ApprovalItem? ActiveApproval
    {
        get => ApprovalCoordinator.ActiveApproval;
        set => ApprovalCoordinator.ActiveApproval = value;
    }
    public bool IsSubmittingApproval
    {
        get => ApprovalCoordinator.IsSubmittingApproval;
        set => ApprovalCoordinator.IsSubmittingApproval = value;
    }
    public int PendingCount => ApprovalCoordinator.PendingCount;
    public string QueueBadgeText => ApprovalCoordinator.QueueBadgeText;
    public bool HasQueueBadge => ApprovalCoordinator.HasQueueBadge;
    public bool CanAnswerApproval => ApprovalCoordinator.CanAnswerApproval;
    public Visibility VisibilityApprovalButtons => ApprovalCoordinator.VisibilityApprovalButtons;
    public Visibility VisibilityApprovalNotice => ApprovalCoordinator.VisibilityApprovalNotice;
    public string ApprovalNoticeText => ApprovalCoordinator.ApprovalNoticeText;

    private readonly DispatcherTimer _autoResetTimer;
    // Ready with no activity for this long makes the Antigravity card go idle (hidden).
    internal static readonly TimeSpan IdleAfter = TimeSpan.FromMinutes(2);
    private readonly DispatcherTimer _idleTimer;
    private bool _isIdle = true; // Nothing has happened yet at startup.

    public ConversationTracker ConversationTracker { get; }
    public ObservableCollection<ConversationModel> Conversations => ConversationTracker.Conversations;

    public ConversationModel? SelectedConversation
    {
        get => ConversationTracker.SelectedConversation;
        set => ConversationTracker.SelectedConversation = value;
    }

    public ObservableCollection<StepItem>? ActiveRecentSteps => ConversationTracker.ActiveRecentSteps;

    public PetState CurrentState
    {
        get => _currentState;
        set
        {
            if (SetField(ref _currentState, value))
            {
                ArmIdleTimer();
                OnPropertyChanged(nameof(IsWorkingCollapsed));
                OnPropertyChanged(nameof(IsWorkingExpanded));
                OnPropertyChanged(nameof(IsApproval));
                OnPropertyChanged(nameof(IsDone));
                OnPropertyChanged(nameof(IsError));
                OnPropertyChanged(nameof(IsQuotaReached));
                OnPropertyChanged(nameof(IsReady));
                OnPropertyChanged(nameof(VisibilityReady));
                OnPropertyChanged(nameof(VisibilityWorkingCollapsed));
                OnPropertyChanged(nameof(VisibilityWorkingExpanded));
                OnPropertyChanged(nameof(VisibilityApproval));
                OnPropertyChanged(nameof(VisibilityError));
                OnPropertyChanged(nameof(VisibilityDone));
                OnPropertyChanged(nameof(VisibilityQuota));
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

    // True once the pod has sat at Ready for IdleAfter; any new activity clears it.
    public bool IsIdle
    {
        get => _isIdle;
        private set => SetField(ref _isIdle, value);
    }

    public bool IsReady => CurrentState == PetState.Ready;
    public bool IsWorkingCollapsed => CurrentState == PetState.Working && !IsExpanded;
    public bool IsWorkingExpanded => CurrentState == PetState.Working && IsExpanded;
    public bool IsApproval => CurrentState == PetState.NeedsApproval;
    public bool IsDone => CurrentState == PetState.Done;
    public bool IsError => CurrentState == PetState.Error;
    public bool IsQuotaReached => CurrentState == PetState.QuotaReached;

    public Visibility VisibilityReady => IsReady ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityWorkingCollapsed => IsWorkingCollapsed ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityWorkingExpanded => IsWorkingExpanded ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityApproval => IsApproval ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityError => IsError ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityDone => IsDone ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityQuota => IsQuotaReached ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityQueueBadge => HasQueueBadge ? Visibility.Visible : Visibility.Collapsed;

    public string CurrentTitle
    {
        get => _currentTitle;
        set => SetField(ref _currentTitle, value);
    }

    private string _currentChatName = "";
    public string CurrentChatName
    {
        get => _currentChatName;
        set => SetField(ref _currentChatName, value);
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


    public DemoPresetProvider DemoPresets { get; }

    public ObservableCollection<StepItem> FilteredPreviousSteps => ConversationTracker.FilteredPreviousSteps;
    public bool HasPreviousTask => Conversations.Any(c => c.LastTaskFinishedTime.HasValue) || DemoPresets.HasCompletedDemoTask;

    public string ReadySummary
    {
        get
        {
            var conv = SelectedConversation ?? Conversations.OrderByDescending(c => c.LastTaskFinishedTime).FirstOrDefault();
            if (conv != null && conv.LastTaskFinishedTime.HasValue)
            {
                return conv.FormatReadySummary();
            }
            return DemoPresets.DemoReadySummary ?? "Last task finished 2m ago · Edited 4 files";
        }
    }

    public string ResumeSummary => "Last active 12 min ago";

    public string DoneSummary
    {
        get
        {
            var conv = SelectedConversation;
            if (conv != null)
            {
                string sum = conv.FormatCompletionSummary();
                if (!string.IsNullOrEmpty(sum)) return sum;
            }
            return DemoPresets.DemoDoneSummary ?? "Edited 4 files · 3 commands · 2m 14s";
        }
    }

    public ObservableCollection<FileDiffItem> DoneChangedFiles =>
        SelectedConversation?.ChangedFileItems.Count > 0 
            ? SelectedConversation.ChangedFileItems 
            : DemoPresets.DemoChangedFiles;

    public string DoneMoreFilesText
    {
        get
        {
            int total = (SelectedConversation?.ChangedFileItems.Count > 0 ? SelectedConversation.ChangedFileItems.Count : DemoPresets.DemoChangedFiles.Count);
            return total > 4 ? $"+{total - 4} more" : "";
        }
    }

    public string ErrorCommandInfo =>
        !string.IsNullOrEmpty(SelectedConversation?.FailedCommandInfo)
            ? SelectedConversation.FailedCommandInfo
            : (DemoPresets.DemoErrorCommandInfo ?? "git push · PowerShell · exit code 1 · 2.1s");

    public string ErrorMessageLines =>
        !string.IsNullOrEmpty(SelectedConversation?.FailedErrorMessage)
            ? SelectedConversation.FailedErrorMessage
            : (!string.IsNullOrEmpty(CurrentDetail) ? CurrentDetail : (DemoPresets.DemoErrorMessage ?? "error: failed to push some refs to 'origin'\nUpdates were rejected because the remote contains work that you do not have locally."));

    public string QuotaSubtitle => "Baseline model quota reached";
    public string QuotaRefreshText => "Refreshes at 3:48 PM · in 1h 12m";
    public string QuotaActionText => "Click to open Antigravity";

    public void UpdateWorkingTitle(string newTitle) => ConversationTracker.UpdateWorkingTitle(newTitle);
    public void RefreshPreviousSteps() => ConversationTracker.RefreshPreviousSteps();

    public event PropertyChangedEventHandler? PropertyChanged;

    private PetStateManager()
    {
        ApprovalCoordinator = new ApprovalCoordinator(this);
        ConversationTracker = new ConversationTracker(this);
        DemoPresets = new DemoPresetProvider(this);
        _autoResetTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(6)
        };
        _autoResetTimer.Tick += (s, e) =>
        {
            _autoResetTimer.Stop();
            // Task failed and Quota reached must stay visible until hover, click, or a new task starts (no timeout to Ready)
            if (PendingApprovals.Count == 0 && CurrentState == PetState.Done)
            {
                ResetToReady();
            }
        };
        _idleTimer = new DispatcherTimer { Interval = IdleAfter };
        _idleTimer.Tick += (s, e) =>
        {
            _idleTimer.Stop();
            if (CurrentState != PetState.Ready || PendingApprovals.Count > 0 || IsDemoMode) return;
            // Never pull the card away from under the pointer; check again later.
            if (IsExpanded) { _idleTimer.Start(); return; }
            IsIdle = true;
        };
    }

    // Leaves idle and, while Ready, restarts the countdown back to idle.
    internal void ArmIdleTimer()
    {
        RunOnUi(() =>
        {
            IsIdle = false;
            _idleTimer.Stop();
            if (CurrentState == PetState.Ready) _idleTimer.Start();
        });
    }

    // Test hook: skips the idle countdown.
    public void GoIdleNow()
    {
        _idleTimer.Stop();
        if (CurrentState == PetState.Ready) IsIdle = true;
    }

    internal void RunOnUiAction(Action action) => RunOnUi(action);
    internal void StopAutoResetTimer() => _autoResetTimer.Stop();
    internal void EnsureDoneAutoResetTimer()
    {
        if (!_autoResetTimer.IsEnabled) _autoResetTimer.Start();
    }
    internal void NotifyTaskSummaryPropertiesChanged()
    {
        OnPropertyChanged(nameof(HasPreviousTask));
        OnPropertyChanged(nameof(ReadySummary));
        OnPropertyChanged(nameof(DoneSummary));
        OnPropertyChanged(nameof(DoneChangedFiles));
        OnPropertyChanged(nameof(DoneMoreFilesText));
        OnPropertyChanged(nameof(ErrorCommandInfo));
        OnPropertyChanged(nameof(ErrorMessageLines));
    }

    internal void StopTimersForDemo()
    {
        _autoResetTimer.Stop();
        ApprovalCoordinator.StopGuardTimer();
        ConversationTracker.StopTimers();
    }

    internal void SetApprovalDemoState(bool val)
    {
        IsApprovalDemo = val;
    }

    internal void NotifyHasPreviousTaskChanged() => OnPropertyChanged(nameof(HasPreviousTask));
    internal void NotifyFilteredPreviousStepsChanged() => OnPropertyChanged(nameof(FilteredPreviousSteps));
    internal void NotifyActiveRecentStepsChanged() => OnPropertyChanged(nameof(ActiveRecentSteps));

    internal void NotifyApprovalPropertiesChanged()
    {
        OnPropertyChanged(nameof(CanAnswerApproval));
        OnPropertyChanged(nameof(VisibilityApprovalButtons));
        OnPropertyChanged(nameof(VisibilityApprovalNotice));
        OnPropertyChanged(nameof(ApprovalNoticeText));
        OnPropertyChanged(nameof(ActiveApproval));
        OnPropertyChanged(nameof(PendingCount));
        OnPropertyChanged(nameof(QueueBadgeText));
        OnPropertyChanged(nameof(HasQueueBadge));
        OnPropertyChanged(nameof(VisibilityQueueBadge));
    }

    public ConversationModel GetOrCreateConversation(string id) => ConversationTracker.GetOrCreateConversation(id);
    public void AddOrUpdateStep(string conversationId, StepItem item) => ConversationTracker.AddOrUpdateStep(conversationId, item);
    public void UpdatePriorityState() => ConversationTracker.UpdatePriorityState();

    public void ToggleExpanded()
    {
        RunOnUi(() =>
        {
            if (CurrentState == PetState.NeedsApproval) return;
            if (CurrentState == PetState.Ready && !HasPreviousTask) return;
            IsExpanded = !IsExpanded;
        });
    }

    public void ResetToReady()
    {
        RunOnUi(() =>
        {
            _autoResetTimer.Stop();
            ApprovalCoordinator.StopGuardTimer();
            ConversationTracker.StopTimers();
            IsDemoMode = false;
            IsApprovalDemo = false;
            CurrentState = PetState.Ready;
            CurrentTitle = "Ready";
            CurrentDetail = "";
            CurrentExtraText = "";
            IsExpanded = false;
            FilteredPreviousSteps.Clear();
            foreach (var conv in Conversations)
            {
                if (conv.State is PetState.Done or PetState.Error or PetState.QuotaReached)
                {
                    conv.State = PetState.Ready;
                }
            }
            ArmIdleTimer();
        });
    }

    private string _lastFailedStep = "";
    public DateTime? LastHookEventTime { get; set; }

    public void OnPreInvocation(IpcMessage msg)
    {
        LastHookEventTime = DateTime.UtcNow;
        RunOnUi(() =>
        {
            IsDemoMode = false;
            EditCount = 0;
            _lastFailedStep = "";
            if (PendingApprovals.Count == 0 && !string.IsNullOrWhiteSpace(msg.Project))
            {
                CurrentProject = msg.Project;
                CurrentProjectPath = msg.ProjectPath;
            }
            if (!string.IsNullOrWhiteSpace(msg.ChatName))
            {
                CurrentChatName = msg.ChatName;
            }
            OnStatusMessage(new IpcMessage { Type = "status", Project = msg.Project, ProjectPath = msg.ProjectPath, ChatName = msg.ChatName, Title = "Working..." });
        });
    }

    public void OnPostTool(IpcMessage msg)
    {
        LastHookEventTime = DateTime.UtcNow;
        RunOnUi(() =>
        {
            if (!string.IsNullOrWhiteSpace(msg.Text))
            {
                _lastFailedStep = !string.IsNullOrWhiteSpace(msg.Detail) ? $"{msg.Detail} failed" : (!string.IsNullOrWhiteSpace(msg.Tool) ? $"{msg.Tool} failed" : msg.Text);
            }
            else if (!string.IsNullOrWhiteSpace(msg.Tool))
            {
                string tool = msg.Tool.ToLowerInvariant();
                if (tool.Contains("write_to_file") || tool.Contains("replace_file_content") || tool is "write_file" or "edit_file")
                {
                    EditCount++;
                }
            }
        });
    }

    public void OnStatusMessage(IpcMessage msg)
    {
        LastHookEventTime = DateTime.UtcNow;
        RunOnUi(() =>
        {
            IsApprovalDemo = false;
            if (PendingApprovals.Count > 0) { ApprovalCoordinator.CheckResumeOnStatusOrDone(msg, out _); return; }
            _autoResetTimer.Stop();

            if (!string.IsNullOrWhiteSpace(msg.Project))
            {
                CurrentProject = msg.Project;
                CurrentProjectPath = msg.ProjectPath;
            }
            if (!string.IsNullOrWhiteSpace(msg.ChatName))
            {
                CurrentChatName = msg.ChatName;
            }

            if (msg.EditCount >= 0)
            {
                EditCount = msg.EditCount;
            }

            if (PendingApprovals.Count > 0)
            {
                ApprovalCoordinator.CheckResumeOnStatusOrDone(msg, out _);
                return;
            }

            CurrentState = PetState.Working;
            if (_wasQuotaReached)
            {
                _wasQuotaReached = false;
                ToastNotificationService.NotifyQuotaRefreshed(CurrentProject, CurrentProjectPath, "Model quota has been restored.", isReliable: true);
            }
            string title = string.IsNullOrWhiteSpace(msg.Title) ? "Working..." : msg.Title;
            UpdateWorkingTitle(title);
            CurrentDetail = msg.Detail ?? msg.Text ?? "";
            RefreshPreviousSteps();
        });
    }

    public void OnDoneMessage(IpcMessage msg)
    {
        LastHookEventTime = DateTime.UtcNow;
        RunOnUi(() =>
        {
            IsApprovalDemo = false;
            if (PendingApprovals.Count > 0) { ApprovalCoordinator.CheckResumeOnStatusOrDone(msg, out _); return; }
            if (!string.IsNullOrWhiteSpace(msg.Project))
            {
                CurrentProject = msg.Project;
                CurrentProjectPath = msg.ProjectPath;
            }
            if (!string.IsNullOrWhiteSpace(msg.ChatName))
            {
                CurrentChatName = msg.ChatName;
            }

            if (PendingApprovals.Count > 0)
            {
                ApprovalCoordinator.CheckResumeOnStatusOrDone(msg, out _);
                return;
            }

            if (msg.State == PetState.Error)
            {
                CurrentState = PetState.Error;
                CurrentTitle = "Task failed";
                CurrentDetail = !string.IsNullOrWhiteSpace(_lastFailedStep)
                    ? _lastFailedStep
                    : (string.IsNullOrWhiteSpace(msg.Detail) ? (msg.Text ?? "Error") : msg.Detail);
                _autoResetTimer.Stop(); // Error does NOT auto-timeout to Ready
                ToastNotificationService.NotifyTaskFailed(CurrentProject, CurrentProjectPath, CurrentDetail);
                return;
            }
            else if (msg.State == PetState.QuotaReached)
            {
                _wasQuotaReached = true;
                CurrentState = PetState.QuotaReached;
                CurrentTitle = "Quota reached";
                CurrentDetail = string.IsNullOrWhiteSpace(msg.Detail) ? "Refreshes at 3:48 PM" : msg.Detail;
                _autoResetTimer.Stop(); // Quota reached does NOT auto-timeout to Ready
                ToastNotificationService.NotifyQuotaReached(CurrentProject, CurrentProjectPath, CurrentDetail);
                return;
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
                DemoPresets.HasCompletedDemoTask = true;
                _autoResetTimer.Stop();
                _autoResetTimer.Start();

                var conv = !string.IsNullOrEmpty(msg.ConversationId) ? Conversations.FirstOrDefault(c => c.Id == msg.ConversationId) : SelectedConversation;
                var duration = (conv?.TaskStartTime.HasValue == true && conv?.TaskEndTime.HasValue == true)
                    ? (conv.TaskEndTime.Value - conv.TaskStartTime.Value)
                    : TimeSpan.Zero;
                ToastNotificationService.NotifyTaskFinished(CurrentProject, CurrentProjectPath, CurrentDetail, duration);
            }
            else
            {
                ResetToReady();
                return;
            }
        });
    }

    public void SyncNativeApprovals(IReadOnlyList<NativeApproval> approvals) => ApprovalCoordinator.SyncNativeApprovals(approvals);

    // Demo states
    public void ShowReadyDemo(bool expanded = false) => DemoPresets.ShowReadyDemo(expanded);
    public void ShowWorkingCollapsedDemo() => DemoPresets.ShowWorkingCollapsedDemo();
    public void ShowWorkingExpandedDemo() => DemoPresets.ShowWorkingExpandedDemo();
    public void ShowApprovalDemo() => DemoPresets.ShowApprovalDemo();
    public void ShowApprovalTruncatedDemo() => DemoPresets.ShowApprovalTruncatedDemo();
    public void ShowQuotaReachedDemo(bool expanded = false) => DemoPresets.ShowQuotaReachedDemo(expanded);
    public void ShowDoneDemo(bool expanded = false) => DemoPresets.ShowDoneDemo(expanded);
    public void ShowErrorDemo(bool expanded = false) => DemoPresets.ShowErrorDemo(expanded);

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
