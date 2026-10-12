using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using AgyPet.Models;
using AgyPet.Native;
using AgyPet.Notifications;

namespace AgyPet.State;

public class ApprovalCoordinator : INotifyPropertyChanged
{
    private readonly PetStateManager _manager;
    private ApprovalItem? _activeApproval;
    private bool _isSubmittingApproval;
    private DispatcherTimer? _guardTimer;
    private IpcMessage? _resumeMessage;

    public ObservableCollection<ApprovalItem> PendingApprovals { get; } = new();

    public ApprovalItem? ActiveApproval
    {
        get => _activeApproval;
        set
        {
            if (SetField(ref _activeApproval, value))
            {
                OnPropertyChanged(nameof(CanAnswerApproval));
                OnPropertyChanged(nameof(VisibilityApprovalButtons));
                OnPropertyChanged(nameof(VisibilityApprovalNotice));
                OnPropertyChanged(nameof(ApprovalNoticeText));
                _manager.NotifyApprovalPropertiesChanged();

                if (value != null && !_manager.IsApprovalDemo)
                {
                    // 500 ms guard timer before buttons become clickable
                    _guardTimer?.Stop();
                    _guardTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                    _guardTimer.Tick += (s, e) =>
                    {
                        _guardTimer?.Stop();
                        OnPropertyChanged(nameof(CanAnswerApproval));
                        _manager.NotifyApprovalPropertiesChanged();
                    };
                    _guardTimer.Start();
                }
            }
        }
    }

    public bool IsSubmittingApproval
    {
        get => _isSubmittingApproval;
        set
        {
            if (SetField(ref _isSubmittingApproval, value))
            {
                OnPropertyChanged(nameof(CanAnswerApproval));
                _manager.NotifyApprovalPropertiesChanged();
            }
        }
    }

    public int PendingCount => PendingApprovals.Count;
    public string QueueBadgeText => PendingApprovals.Count > 1 ? $"1/{PendingApprovals.Count}" : "";
    public bool HasQueueBadge => PendingApprovals.Count > 1;

    public bool CanAnswerApproval => (_manager.IsApprovalDemo || (ActiveApproval?.Native?.CanRespond == true && ActiveApproval?.IsGuardActive == false)) && !IsSubmittingApproval;
    public Visibility VisibilityApprovalButtons => _manager.IsApprovalDemo || ActiveApproval?.Native?.CanRespond == true ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityApprovalNotice => _manager.IsApprovalDemo || ActiveApproval?.Native?.CanRespond == true ? Visibility.Collapsed : Visibility.Visible;
    public string ApprovalNoticeText => ActiveApproval?.FallbackNoticeText ?? "Waiting for approval in Antigravity";

    public ApprovalCoordinator(PetStateManager manager)
    {
        _manager = manager;
    }

    public void StopGuardTimer()
    {
        _guardTimer?.Stop();
    }

    public void SyncNativeApprovals(IReadOnlyList<NativeApproval> approvals)
    {
        _manager.RunOnUiAction(() =>
        {
            if (approvals.Count == 0 && (_manager.IsApprovalDemo || _manager.IsDemoMode)) return;
            if (approvals.Count > 0)
            {
                _manager.IsDemoMode = false;
                if (_manager.IsApprovalDemo) _manager.ResetToReady();
            }
            if (approvals.Count == 0 && PendingApprovals.Count == 0) return;
            if (PendingApprovals.Count == 0 && approvals.Count > 0)
                _resumeMessage = new IpcMessage
                {
                    Type = _manager.CurrentState is PetState.Done or PetState.Error or PetState.Ready ? "done" : "status",
                    State = _manager.CurrentState,
                    Title = _manager.CurrentTitle,
                    Detail = _manager.CurrentDetail,
                    Project = _manager.CurrentProject,
                    ProjectPath = _manager.CurrentProjectPath,
                    ChatName = _manager.CurrentChatName
                };

            foreach (var native in approvals)
            {
                if (!PendingApprovals.Any(p => p.Id == native.Id))
                {
                    ToastNotificationService.NotifyPendingApproval(native.Project, native.ProjectPath, native.Title, native.Id, native.WindowProcessId);
                }
            }

            string? activeId = ActiveApproval?.Id;
            PendingApprovals.Clear();
            foreach (var native in approvals)
            {
                PendingApprovals.Add(new ApprovalItem
                {
                    Native = native,
                    Id = native.Id,
                    ConversationId = native.CascadeId,
                    Project = native.Project,
                    ProjectPath = native.ProjectPath,
                    Title = native.Title,
                    Detail = native.Detail,
                    Tool = native.Variant,
                    TargetHash = native.TargetHash
                });
            }

            ActiveApproval = PendingApprovals.FirstOrDefault(a => a.Id == activeId) ?? PendingApprovals.FirstOrDefault();
            OnPropertyChanged(nameof(PendingCount));
            OnPropertyChanged(nameof(QueueBadgeText));
            OnPropertyChanged(nameof(HasQueueBadge));
            _manager.NotifyApprovalPropertiesChanged();

            if (ActiveApproval is { } item)
            {
                _manager.StopAutoResetTimer();
                _manager.CurrentTitle = item.Title;
                _manager.CurrentProject = item.Project;
                _manager.CurrentProjectPath = item.ProjectPath;
                _manager.CurrentDetail = item.Detail;
                _manager.CurrentState = PetState.NeedsApproval;
            }
            else
            {
                var resume = _resumeMessage;
                _resumeMessage = null;
                if (resume?.Type == "status") _manager.OnStatusMessage(resume);
                else if (resume != null) _manager.OnDoneMessage(resume);
                else _manager.ResetToReady();
            }
        });
    }

    public void CheckResumeOnStatusOrDone(IpcMessage msg, out bool shouldResumeLater)
    {
        if (PendingApprovals.Count > 0)
        {
            _resumeMessage = msg;
            shouldResumeLater = true;
        }
        else
        {
            shouldResumeLater = false;
        }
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
