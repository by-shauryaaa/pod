using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Models;

namespace AgyPet.State;

public class ConversationTracker : INotifyPropertyChanged
{
    private readonly PetStateManager _manager;
    private ConversationModel? _selectedConversation;
    private readonly ObservableCollection<StepItem> _filteredPreviousSteps = new();

    // Anti-flicker title hold
    private DateTime _titleDisplayTime = DateTime.MinValue;
    private string _currentDisplayedTitle = "";
    private string? _pendingNextTitle;
    private DispatcherTimer? _titleHoldTimer;

    public ObservableCollection<ConversationModel> Conversations { get; } = new();
    public ObservableCollection<StepItem> FilteredPreviousSteps => _filteredPreviousSteps;

    public ConversationModel? SelectedConversation
    {
        get => _selectedConversation;
        set
        {
            if (SetField(ref _selectedConversation, value))
            {
                OnPropertyChanged(nameof(ActiveRecentSteps));
                _manager.NotifyActiveRecentStepsChanged();
            }
        }
    }

    public ObservableCollection<StepItem>? ActiveRecentSteps => SelectedConversation?.RecentSteps;

    public ConversationTracker(PetStateManager manager)
    {
        _manager = manager;
    }

    public ConversationModel GetOrCreateConversation(string id)
    {
        var conv = Conversations.FirstOrDefault(c => c.Id == id);
        if (conv == null)
        {
            conv = new ConversationModel { Id = id };
            Conversations.Add(conv);
        }
        return conv;
    }

    public void AddOrUpdateStep(string conversationId, StepItem item, bool updatePriority = true)
    {
        var conv = GetOrCreateConversation(conversationId);
        conv.LastActiveTime = DateTime.UtcNow;

        var existing = conv.RecentSteps.FirstOrDefault(s => s.StepIndex == item.StepIndex);
        if (existing != null)
        {
            existing.Status = item.Status;
            existing.Title = item.Title;
            existing.Detail = item.Detail;
            existing.ExitCode = item.ExitCode;
            existing.IsError = item.IsError;
            existing.ThinkingDurationSeconds = item.ThinkingDurationSeconds;
            existing.Shell = item.Shell;
        }
        else
        {
            conv.RecentSteps.Add(item);
            if (item.Type == "CORTEX_STEP_TYPE_RUN_COMMAND")
            {
                conv.CommandCount++;
            }
            while (conv.RecentSteps.Count > 10)
            {
                conv.RecentSteps.RemoveAt(0);
            }
        }

        // Aggregate stats
        if (!string.IsNullOrEmpty(item.Detail) && (item.Type == "CORTEX_STEP_TYPE_CODE_ACTION" || item.Type == "CORTEX_STEP_TYPE_VIEW_FILE"))
        {
            conv.EditedFiles.Add(item.Detail);
            if (item.Type == "CORTEX_STEP_TYPE_CODE_ACTION")
            {
                string fn = Path.GetFileName(item.Detail);
                var existingDiff = conv.ChangedFileItems.FirstOrDefault(f => f.FileName == fn);
                if (existingDiff == null)
                {
                    conv.ChangedFileItems.Add(new FileDiffItem
                    {
                        FileName = fn,
                        DiffStats = $"+{item.Additions} −{item.Deletions}",
                        Additions = item.Additions,
                        Deletions = item.Deletions
                    });
                }
                else
                {
                    existingDiff.Additions = item.Additions;
                    existingDiff.Deletions = item.Deletions;
                    existingDiff.DiffStats = $"+{item.Additions} −{item.Deletions}";
                }
            }
        }
        if (item.Type == "CORTEX_STEP_TYPE_RUN_COMMAND" && item.IsError)
        {
            conv.FailedCommandInfo = $"{item.Detail} · {item.Shell ?? "PowerShell"} · exit code {item.ExitCode ?? 1}";
        }
        if (item.Type == "CORTEX_STEP_TYPE_ERROR_MESSAGE")
        {
            conv.FailedErrorMessage = item.Detail;
        }
        if (!conv.TaskStartTime.HasValue)
        {
            conv.TaskStartTime = item.Timestamp;
        }

        if (updatePriority)
        {
            UpdatePriorityState();
        }
    }

    private static int GetPriorityScore(PetState state) => state switch
    {
        PetState.NeedsApproval => 6,
        PetState.QuotaReached => 5,
        PetState.Error => 4,
        PetState.Working => 3,
        PetState.Done => 2,
        _ => 1
    };

    public void UpdatePriorityState()
    {
        if (_manager.IsDemoMode) return;
        if (_manager.IsApprovalDemo) return;
        if (_manager.PendingApprovals.Count > 0) return;

        // Select top priority conversation
        var best = Conversations
            .OrderByDescending(c => GetPriorityScore(c.State))
            .ThenByDescending(c => c.LastActiveTime)
            .FirstOrDefault();

        if (best != null && best.State != PetState.Ready)
        {
            SelectedConversation = best;
            _manager.CurrentState = best.State;
            _manager.CurrentProject = best.Project;
            _manager.CurrentProjectPath = best.ProjectPath;
            _manager.CurrentChatName = !string.IsNullOrEmpty(best.ChatName) ? best.ChatName : best.Title;
            _manager.CurrentDetail = best.Detail;

            if (best.State == PetState.Working)
            {
                _manager.StopAutoResetTimer();
                var latest = best.RecentSteps.LastOrDefault();
                string title = latest != null && !string.IsNullOrWhiteSpace(latest.Title)
                    ? latest.Title
                    : (!string.IsNullOrWhiteSpace(best.Title) ? best.Title : "Working...");
                UpdateWorkingTitle(title);
            }
            else if (best.State == PetState.Done)
            {
                _manager.CurrentTitle = "Task finished";
                _manager.EnsureDoneAutoResetTimer();
                _manager.NotifyTaskSummaryPropertiesChanged();
            }
            else if (best.State == PetState.Error)
            {
                _manager.StopAutoResetTimer();
                _manager.CurrentTitle = "Task failed";
                _manager.NotifyTaskSummaryPropertiesChanged();
            }
            else if (best.State == PetState.QuotaReached)
            {
                _manager.StopAutoResetTimer();
                _manager.CurrentTitle = "Quota reached";
            }
            else
            {
                _manager.CurrentTitle = best.Title;
            }
            RefreshPreviousSteps();
        }
    }

    public void UpdateWorkingTitle(string newTitle)
    {
        if (string.IsNullOrWhiteSpace(newTitle)) return;
        if (_manager.CurrentState != PetState.Working && !_manager.IsDemoMode)
        {
            _manager.CurrentTitle = newTitle;
            _currentDisplayedTitle = newTitle;
            return;
        }

        if (string.IsNullOrEmpty(_currentDisplayedTitle) || _currentDisplayedTitle == "Working...")
        {
            _currentDisplayedTitle = newTitle;
            _manager.CurrentTitle = newTitle;
            _titleDisplayTime = DateTime.UtcNow;
            RefreshPreviousSteps();
            return;
        }

        if (newTitle == _currentDisplayedTitle) return;

        double elapsedMs = (DateTime.UtcNow - _titleDisplayTime).TotalMilliseconds;
        if (elapsedMs >= 700)
        {
            _titleHoldTimer?.Stop();
            _currentDisplayedTitle = newTitle;
            _manager.CurrentTitle = newTitle;
            _titleDisplayTime = DateTime.UtcNow;
            _pendingNextTitle = null;
            RefreshPreviousSteps();
        }
        else
        {
            _pendingNextTitle = newTitle;
            if (_titleHoldTimer == null)
            {
                _titleHoldTimer = new DispatcherTimer();
                _titleHoldTimer.Tick += (s, e) =>
                {
                    _titleHoldTimer.Stop();
                    if (!string.IsNullOrEmpty(_pendingNextTitle))
                    {
                        _currentDisplayedTitle = _pendingNextTitle;
                        _manager.CurrentTitle = _pendingNextTitle;
                        _titleDisplayTime = DateTime.UtcNow;
                        _pendingNextTitle = null;
                        RefreshPreviousSteps();
                    }
                };
            }
            _titleHoldTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(50, 700 - elapsedMs));
            _titleHoldTimer.Start();
        }
    }

    public void RefreshPreviousSteps()
    {
        _filteredPreviousSteps.Clear();
        var conv = SelectedConversation;
        if (conv == null) return;

        int maxSteps = Math.Clamp(SettingsService.Instance.MaxVisibleFeedSteps, 1, 4);

        // Reverse chronological order (newest on top)
        var candidates = conv.RecentSteps
            .OrderByDescending(s => s.StepIndex)
            .Where(s => !string.IsNullOrWhiteSpace(s.Title))
            .Where(s => s.Title != _manager.CurrentTitle) // never duplicate current title
            .Where(s => !s.Title.StartsWith("Thought for 0s", StringComparison.OrdinalIgnoreCase)) // skip < 1s thinking
            .Where(s => !(s.IsThinking && s.ThinkingDurationSeconds.HasValue && s.ThinkingDurationSeconds.Value < 1.0))
            .Take(maxSteps)
            .ToList();

        foreach (var item in candidates)
        {
            _filteredPreviousSteps.Add(item);
        }
        OnPropertyChanged(nameof(FilteredPreviousSteps));
        _manager.NotifyFilteredPreviousStepsChanged();
    }

    public void StopTimers()
    {
        _titleHoldTimer?.Stop();
        _pendingNextTitle = null;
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
