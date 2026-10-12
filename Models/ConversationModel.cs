using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AgyPet.Models;

public class StepItem : INotifyPropertyChanged
{
    public int StepIndex { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    
    // Display properties for 6-step feed
    public string Title { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public string? Shell { get; set; }
    public int? ExitCode { get; set; }
    public bool IsError { get; set; }
    public bool IsThinking { get; set; }
    public double? ThinkingDurationSeconds { get; set; }
    public int Additions { get; set; }
    public int Deletions { get; set; }
    public string? CommandHash { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class FileDiffItem
{
    public string FileName { get; set; } = string.Empty;
    public string DiffStats { get; set; } = string.Empty;
    public int Additions { get; set; }
    public int Deletions { get; set; }
}

public class ConversationModel : INotifyPropertyChanged
{
    private string _title = "Ready";
    private string _chatName = "";
    private PetState _state = PetState.Ready;
    private string _detail = "";
    private DateTime _lastActiveTime = DateTime.UtcNow;

    public string Id { get; init; } = string.Empty; // cascadeId
    public string TrajectoryId { get; set; } = string.Empty;
    public string Project { get; set; } = string.Empty;
    public string ProjectPath { get; set; } = string.Empty;
    public bool IsSubagent { get; set; }
    public string? ParentConversationId { get; set; }

    public string Title
    {
        get => _title;
        set { _title = value; OnPropertyChanged(); }
    }

    public string ChatName
    {
        get => _chatName;
        set { _chatName = value; OnPropertyChanged(); }
    }

    public string Detail
    {
        get => _detail;
        set { _detail = value; OnPropertyChanged(); }
    }

    public PetState State
    {
        get => _state;
        set { _state = value; OnPropertyChanged(); }
    }

    public DateTime LastActiveTime
    {
        get => _lastActiveTime;
        set { _lastActiveTime = value; OnPropertyChanged(); }
    }

    public ObservableCollection<StepItem> RecentSteps { get; } = new();
    public ObservableCollection<FileDiffItem> ChangedFileItems { get; } = new();

    // Aggregates for completion and failure summary
    public HashSet<string> EditedFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int CommandCount { get; set; }
    public DateTime? TaskStartTime { get; set; }
    public DateTime? TaskEndTime { get; set; }
    public DateTime? LastTaskFinishedTime { get; set; }
    public int LastTaskEditedFilesCount { get; set; }
    public string FailedCommandInfo { get; set; } = "";
    public string FailedErrorMessage { get; set; } = "";

    public string FormatCompletionSummary()
    {
        int fileCount = EditedFiles.Count;
        int cmdCount = CommandCount;
        string durationStr = "";

        if (TaskStartTime.HasValue && TaskEndTime.HasValue)
        {
            var duration = TaskEndTime.Value - TaskStartTime.Value;
            if (duration.TotalMinutes >= 1)
                durationStr = $" · {(int)duration.TotalMinutes}m {duration.Seconds}s";
            else
                durationStr = $" · {Math.Max(1, (int)duration.TotalSeconds)}s";
        }

        string filesPart = fileCount == 1 ? "Edited 1 file" : $"Edited {fileCount} files";
        string cmdsPart = cmdCount == 1 ? " · 1 command" : cmdCount > 1 ? $" · {cmdCount} commands" : "";

        return $"{filesPart}{cmdsPart}{durationStr}";
    }

    public string FormatReadySummary()
    {
        if (!LastTaskFinishedTime.HasValue) return "";
        var elapsed = DateTime.UtcNow - LastTaskFinishedTime.Value;
        string timeStr;
        if (elapsed.TotalMinutes < 1) timeStr = "just now";
        else if (elapsed.TotalMinutes < 60) timeStr = $"{(int)elapsed.TotalMinutes}m ago";
        else if (elapsed.TotalHours < 24) timeStr = $"{(int)elapsed.TotalHours}h ago";
        else timeStr = $"{(int)elapsed.TotalDays}d ago";

        int files = LastTaskEditedFilesCount;
        if (files > 0)
        {
            string filesStr = files == 1 ? "Edited 1 file" : $"Edited {files} files";
            return $"Last task finished {timeStr} · {filesStr}";
        }
        return $"Last task finished {timeStr}";
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
