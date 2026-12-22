using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Models;
using AgyPet.Native;
using AgyPet.State;
using AgyPet.Utils;

namespace AgyPet.Controls;

public class PillViewState : INotifyPropertyChanged
{
    private Visibility _visibilityReadyCollapsed = Visibility.Visible;
    private Visibility _visibilityReadyExpanded = Visibility.Collapsed;
    private Visibility _visibilityWorkingCollapsed = Visibility.Collapsed;
    private Visibility _visibilityWorkingExpanded = Visibility.Collapsed;
    private Visibility _visibilityApproval = Visibility.Collapsed;
    private Visibility _visibilityErrorCollapsed = Visibility.Collapsed;
    private Visibility _visibilityErrorExpanded = Visibility.Collapsed;
    private Visibility _visibilityDoneCollapsed = Visibility.Collapsed;
    private Visibility _visibilityDoneExpanded = Visibility.Collapsed;
    private Visibility _visibilityQuotaCollapsed = Visibility.Collapsed;
    private Visibility _visibilityQuotaExpanded = Visibility.Collapsed;
    private Visibility _visibilityQueueBadge = Visibility.Collapsed;
    private Visibility _visibilityTruncationBadge = Visibility.Collapsed;
    private Visibility _visibilityWarningChip = Visibility.Collapsed;
    private Visibility _visibilityChatName = Visibility.Collapsed;
    private Visibility _visibilityProjectLine = Visibility.Visible;
    private Visibility _visibilityDoneMoreFiles = Visibility.Collapsed;

    private string _title = "Ready";
    private string _project = "";
    private string _chatName = "";
    private string _detail = "";
    private string _displayDetail = "";
    private string _queueBadgeText = "";
    private string _hiddenLinesText = "";
    private string _warningChipText = "";
    private string _readySummary = "";
    private string _doneSummary = "";
    private string _doneMoreFilesText = "";
    private string _errorCommandInfo = "";
    private string _errorMessageLines = "";
    private string _quotaSubtitle = "Baseline model quota reached";
    private string _quotaRefreshText = "Refreshes at 3:48 PM · in 1h 12m";
    private string _quotaActionText = "Click to open Antigravity";

    public Visibility VisibilityReadyCollapsed { get => _visibilityReadyCollapsed; set { if (SetField(ref _visibilityReadyCollapsed, value)) OnPropertyChanged(nameof(VisibilityReady)); } }
    public Visibility VisibilityReadyExpanded { get => _visibilityReadyExpanded; set { if (SetField(ref _visibilityReadyExpanded, value)) OnPropertyChanged(nameof(VisibilityReady)); } }
    public Visibility VisibilityReady => (VisibilityReadyCollapsed == Visibility.Visible || VisibilityReadyExpanded == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;

    public Visibility VisibilityWorkingCollapsed { get => _visibilityWorkingCollapsed; set => SetField(ref _visibilityWorkingCollapsed, value); }
    public Visibility VisibilityWorkingExpanded { get => _visibilityWorkingExpanded; set => SetField(ref _visibilityWorkingExpanded, value); }
    public Visibility VisibilityApproval { get => _visibilityApproval; set => SetField(ref _visibilityApproval, value); }

    public Visibility VisibilityErrorCollapsed { get => _visibilityErrorCollapsed; set { if (SetField(ref _visibilityErrorCollapsed, value)) OnPropertyChanged(nameof(VisibilityError)); } }
    public Visibility VisibilityErrorExpanded { get => _visibilityErrorExpanded; set { if (SetField(ref _visibilityErrorExpanded, value)) OnPropertyChanged(nameof(VisibilityError)); } }
    public Visibility VisibilityError => (VisibilityErrorCollapsed == Visibility.Visible || VisibilityErrorExpanded == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;

    public Visibility VisibilityDoneCollapsed { get => _visibilityDoneCollapsed; set { if (SetField(ref _visibilityDoneCollapsed, value)) OnPropertyChanged(nameof(VisibilityDone)); } }
    public Visibility VisibilityDoneExpanded { get => _visibilityDoneExpanded; set { if (SetField(ref _visibilityDoneExpanded, value)) OnPropertyChanged(nameof(VisibilityDone)); } }
    public Visibility VisibilityDone => (VisibilityDoneCollapsed == Visibility.Visible || VisibilityDoneExpanded == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;

    public Visibility VisibilityQuotaCollapsed { get => _visibilityQuotaCollapsed; set { if (SetField(ref _visibilityQuotaCollapsed, value)) OnPropertyChanged(nameof(VisibilityQuota)); } }
    public Visibility VisibilityQuotaExpanded { get => _visibilityQuotaExpanded; set { if (SetField(ref _visibilityQuotaExpanded, value)) OnPropertyChanged(nameof(VisibilityQuota)); } }
    public Visibility VisibilityQuota => (VisibilityQuotaCollapsed == Visibility.Visible || VisibilityQuotaExpanded == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;

    public Visibility VisibilityQueueBadge
    {
        get => _visibilityQueueBadge;
        set { if (SetField(ref _visibilityQueueBadge, value)) OnPropertyChanged(nameof(VisibilityApprovalContext)); }
    }
    public Visibility VisibilityApprovalContext =>
        VisibilityQueueBadge == Visibility.Visible || VisibilityTruncationBadge == Visibility.Visible
            ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VisibilityTruncationBadge 
    { 
        get => _visibilityTruncationBadge; 
        set 
        { 
            if (SetField(ref _visibilityTruncationBadge, value)) 
            {
                OnPropertyChanged(nameof(VisibilityApprovalNotTruncated)); 
                OnPropertyChanged(nameof(VisibilityApprovalContext));
            }
        } 
    }
    public Visibility VisibilityApprovalNotTruncated => VisibilityTruncationBadge == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    public Visibility VisibilityWarningChip { get => _visibilityWarningChip; set => SetField(ref _visibilityWarningChip, value); }
    public Visibility VisibilityChatName { get => _visibilityChatName; set => SetField(ref _visibilityChatName, value); }
    public Visibility VisibilityProjectLine { get => _visibilityProjectLine; set => SetField(ref _visibilityProjectLine, value); }
    public Visibility VisibilityDoneMoreFiles { get => _visibilityDoneMoreFiles; set => SetField(ref _visibilityDoneMoreFiles, value); }
    public Visibility VisibilityEmptySteps => RecentSteps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public void NotifyEmptyStepsChanged() => OnPropertyChanged(nameof(VisibilityEmptySteps));

    public string Title { get => _title; set => SetField(ref _title, value); }
    public string Project 
    { 
        get => _project; 
        set 
        { 
            if (SetField(ref _project, value)) 
            {
                OnPropertyChanged(nameof(ProjectOrFallback)); 
            }
        } 
    }
    public string ProjectOrFallback => !string.IsNullOrEmpty(Project) ? Project : "project";
    public string ChatName { get => _chatName; set => SetField(ref _chatName, value); }
    public string Detail { get => _detail; set => SetField(ref _detail, value); }
    public string DisplayDetail { get => _displayDetail; set => SetField(ref _displayDetail, value); }
    public string QueueBadgeText { get => _queueBadgeText; set => SetField(ref _queueBadgeText, value); }
    public string HiddenLinesText { get => _hiddenLinesText; set => SetField(ref _hiddenLinesText, value); }
    public string WarningChipText { get => _warningChipText; set => SetField(ref _warningChipText, value); }
    public string ReadySummary { get => _readySummary; set => SetField(ref _readySummary, value); }
    public string DoneSummary { get => _doneSummary; set => SetField(ref _doneSummary, value); }
    public string DoneMoreFilesText { get => _doneMoreFilesText; set => SetField(ref _doneMoreFilesText, value); }
    public string ErrorCommandInfo { get => _errorCommandInfo; set => SetField(ref _errorCommandInfo, value); }
    public string ErrorMessageLines { get => _errorMessageLines; set => SetField(ref _errorMessageLines, value); }
    public string QuotaSubtitle { get => _quotaSubtitle; set => SetField(ref _quotaSubtitle, value); }
    public string QuotaRefreshText { get => _quotaRefreshText; set => SetField(ref _quotaRefreshText, value); }
    public string QuotaActionText { get => _quotaActionText; set => SetField(ref _quotaActionText, value); }

    public ObservableCollection<StepItem> RecentSteps { get; } = new();
    public ObservableCollection<FileDiffItem> ChangedFiles { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;
    public NativeApproval? Approval { get; set; }
    public bool IsApprovalDemo { get; set; }
    private Visibility _visibilityApprovalButtons = Visibility.Collapsed;
    private Visibility _visibilityApprovalNotice = Visibility.Visible;
    private string _approvalNoticeText = "Waiting for approval in Antigravity";
    private bool _canAnswerApproval;
    public Visibility VisibilityApprovalButtons { get => _visibilityApprovalButtons; set => SetField(ref _visibilityApprovalButtons, value); }
    public Visibility VisibilityApprovalNotice { get => _visibilityApprovalNotice; set => SetField(ref _visibilityApprovalNotice, value); }
    public string ApprovalNoticeText { get => _approvalNoticeText; set => SetField(ref _approvalNoticeText, value); }
    public bool CanAnswerApproval { get => _canAnswerApproval; set => SetField(ref _canAnswerApproval, value); }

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

    private static readonly (string pattern, string label)[] DangerousPatterns = new[]
    {
        (@"\brm\s+-rf\b", "rm -rf"),
        (@"\bRemove-Item\b.*-Recurse", "Remove-Item -Recurse"),
        (@"\bInvoke-Expression\b|\biex\b", "Invoke-Expression"),
        (@"\bdel\s+/[sS]\b", "del /s"),
        (@"\bformat\s+[a-zA-Z]:", "format"),
        (@"\breg\s+delete\b", "reg delete")
    };

    public PillContentView()
    {
        InitializeComponent();
        DataContext = ViewModel;
    }

    // expanded: null follows the automatic card; the drawer asks for its own form.
    public void ApplySnapshot(PetStateManager state, bool? expanded = null)
    {
        ViewModel.Title = state.CurrentTitle;
        ViewModel.Project = state.CurrentProject;
        ViewModel.ChatName = state.CurrentChatName;
        ViewModel.VisibilityChatName = string.IsNullOrEmpty(state.CurrentChatName) ? Visibility.Collapsed : Visibility.Visible;
        ViewModel.VisibilityProjectLine = string.IsNullOrEmpty(state.CurrentProject) ? Visibility.Collapsed : Visibility.Visible;
        ViewModel.Detail = state.CurrentDetail;
        ViewModel.QueueBadgeText = state.QueueBadgeText;

        bool exp = expanded ?? state.IsExpanded;
        var s = state.CurrentState;

        ViewModel.VisibilityReadyCollapsed = (s == PetState.Ready && (!exp || !state.HasPreviousTask)) ? Visibility.Visible : Visibility.Collapsed;
        ViewModel.VisibilityReadyExpanded = (s == PetState.Ready && exp && state.HasPreviousTask) ? Visibility.Visible : Visibility.Collapsed;
        ViewModel.VisibilityWorkingCollapsed = (s == PetState.Working && !exp) ? Visibility.Visible : Visibility.Collapsed;
        ViewModel.VisibilityWorkingExpanded = (s == PetState.Working && exp) ? Visibility.Visible : Visibility.Collapsed;
        ViewModel.VisibilityApproval = (s == PetState.NeedsApproval) ? Visibility.Visible : Visibility.Collapsed;
        ViewModel.VisibilityDoneCollapsed = (s == PetState.Done && !exp) ? Visibility.Visible : Visibility.Collapsed;
        ViewModel.VisibilityDoneExpanded = (s == PetState.Done && exp) ? Visibility.Visible : Visibility.Collapsed;
        ViewModel.VisibilityErrorCollapsed = (s == PetState.Error && !exp) ? Visibility.Visible : Visibility.Collapsed;
        ViewModel.VisibilityErrorExpanded = (s == PetState.Error && exp) ? Visibility.Visible : Visibility.Collapsed;
        ViewModel.VisibilityQuotaCollapsed = (s == PetState.QuotaReached && !exp) ? Visibility.Visible : Visibility.Collapsed;
        ViewModel.VisibilityQuotaExpanded = (s == PetState.QuotaReached && exp) ? Visibility.Visible : Visibility.Collapsed;
        ViewModel.VisibilityQueueBadge = state.VisibilityQueueBadge;

        ViewModel.Approval = state.ActiveApproval?.Native;
        ViewModel.IsApprovalDemo = state.IsApprovalDemo;
        ViewModel.VisibilityApprovalButtons = state.VisibilityApprovalButtons;
        ViewModel.VisibilityApprovalNotice = state.VisibilityApprovalNotice;
        ViewModel.ApprovalNoticeText = state.ApprovalNoticeText;
        ViewModel.CanAnswerApproval = state.CanAnswerApproval;

        ViewModel.ReadySummary = state.ReadySummary;
        ViewModel.DoneSummary = state.DoneSummary;
        ViewModel.DoneMoreFilesText = state.DoneMoreFilesText;
        ViewModel.VisibilityDoneMoreFiles = string.IsNullOrEmpty(state.DoneMoreFilesText) ? Visibility.Collapsed : Visibility.Visible;
        ViewModel.ErrorCommandInfo = state.ErrorCommandInfo;
        ViewModel.ErrorMessageLines = state.ErrorMessageLines;
        ViewModel.QuotaSubtitle = state.QuotaSubtitle;
        ViewModel.QuotaRefreshText = state.QuotaRefreshText;
        ViewModel.QuotaActionText = state.QuotaActionText;

        // Truncate detail for approval if necessary
        if (state.IsApproval)
        {
            ApplyApprovalDetailTruncation(state.CurrentDetail);
        }
        else
        {
            ViewModel.DisplayDetail = state.CurrentDetail;
            ViewModel.VisibilityTruncationBadge = Visibility.Collapsed;
            ViewModel.VisibilityWarningChip = Visibility.Collapsed;
        }

        // Sync steps: newest on top, excluding current title
        ViewModel.RecentSteps.Clear();
        foreach (var step in state.FilteredPreviousSteps)
        {
            ViewModel.RecentSteps.Add(step);
        }
        ViewModel.NotifyEmptyStepsChanged();

        // Sync changed files (up to 4)
        ViewModel.ChangedFiles.Clear();
        foreach (var f in state.DoneChangedFiles.Take(4))
        {
            ViewModel.ChangedFiles.Add(f);
        }

        if (PodPrivacy.Hides(PodPrivacy.Antigravity) && !state.IsDemoMode) ApplyPrivacy(s);
    }

    // Privacy mode (screen sharing): only the state shows; no task, project, steps, files or commands.
    // An approval can't be answered unseen, so its buttons give way to a notice.
    private void ApplyPrivacy(PetState s)
    {
        ViewModel.Title = s switch
        {
            PetState.Working => "Working",
            PetState.NeedsApproval => "Needs your approval",
            PetState.Done => "Task finished",
            PetState.Error => "Task failed",
            PetState.QuotaReached => "Quota reached",
            _ => "Ready"
        };
        ViewModel.Project = "";
        ViewModel.ChatName = "";
        ViewModel.VisibilityProjectLine = Visibility.Collapsed;
        ViewModel.VisibilityChatName = Visibility.Collapsed;
        ViewModel.Detail = ViewModel.DisplayDetail = "";
        ViewModel.VisibilityTruncationBadge = Visibility.Collapsed;
        ViewModel.VisibilityWarningChip = Visibility.Collapsed;
        ViewModel.ReadySummary = ViewModel.DoneSummary = ViewModel.DoneMoreFilesText = "";
        ViewModel.VisibilityDoneMoreFiles = Visibility.Collapsed;
        ViewModel.ErrorCommandInfo = ViewModel.ErrorMessageLines = "";
        ViewModel.RecentSteps.Clear();
        ViewModel.NotifyEmptyStepsChanged();
        ViewModel.ChangedFiles.Clear();
        if (s == PetState.NeedsApproval)
        {
            ViewModel.VisibilityApprovalButtons = Visibility.Collapsed;
            ViewModel.VisibilityApprovalNotice = Visibility.Visible;
            ViewModel.ApprovalNoticeText = "Hidden by privacy mode. Turn it off to review.";
        }
    }

    private void ApplyApprovalDetailTruncation(string rawDetail)
    {
        if (string.IsNullOrEmpty(rawDetail))
        {
            ViewModel.DisplayDetail = "";
            ViewModel.VisibilityTruncationBadge = Visibility.Collapsed;
            ViewModel.VisibilityWarningChip = Visibility.Collapsed;
            return;
        }

        // Normalize newlines to LF for display
        string normalized = rawDetail.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = normalized.Split('\n');

        // Estimate wrapped visual lines (deterministic wrapping heuristic based on character width)
        // Geist Mono at 8 DIP is approximately 4.8 DIP per character. Keep preview
        // wrapping aligned with the module preset instead of the former 240px card.
        var moduleSize = AgyPet.Modules.ModuleRegistry.Get(AgyPet.Modules.AntigravityModule.ModuleId)?.NormalSize ?? NormalPodSize.Large;
        double textWidth = PodVisualSpec.GetNormalCardWidth(moduleSize) - 16 - 8;
        int maxCharsPerLine = Math.Max(1, (int)(textWidth / 4.8));
        var visualLines = new List<string>();
        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                visualLines.Add("");
                continue;
            }
            for (int i = 0; i < line.Length; i += maxCharsPerLine)
            {
                visualLines.Add(line.Substring(i, Math.Min(maxCharsPerLine, line.Length - i)));
            }
        }

        int totalWrappedLines = visualLines.Count;
        if (totalWrappedLines <= 4)
        {
            ViewModel.DisplayDetail = normalized;
            ViewModel.VisibilityTruncationBadge = Visibility.Collapsed;
            ViewModel.VisibilityWarningChip = Visibility.Collapsed;
            return;
        }

        // Take at most 4 lines with ellipsis on the 4th line
        int hiddenLines = totalWrappedLines - 4;
        var firstThree = string.Join("\n", visualLines.Take(3));
        string fourthLine = visualLines[3];
        int previewLength = Math.Max(0, maxCharsPerLine - 3);
        if (fourthLine.Length > previewLength) fourthLine = fourthLine[..previewLength];
        string truncatedDisplay = $"{firstThree}\n{fourthLine}...";

        ViewModel.DisplayDetail = truncatedDisplay;
        ViewModel.HiddenLinesText = $"+{hiddenLines} lines";
        ViewModel.VisibilityTruncationBadge = Visibility.Visible;

        // Scan omitted text for dangerous patterns
        var omittedText = string.Join("\n", visualLines.Skip(3));
        string detectedWarning = "";
        if (SettingsService.Instance.EnableDangerousCommandWarnings)
        {
            foreach (var (pattern, label) in DangerousPatterns)
            {
                if (Regex.IsMatch(omittedText, pattern, RegexOptions.IgnoreCase))
                {
                    detectedWarning = $"Hidden lines include: {label}";
                    break;
                }
            }
        }

        if (!string.IsNullOrEmpty(detectedWarning))
        {
            ViewModel.WarningChipText = detectedWarning;
            ViewModel.VisibilityWarningChip = Visibility.Visible;
        }
        else
        {
            ViewModel.VisibilityWarningChip = Visibility.Collapsed;
        }
    }

    private void BtnShowFull_Click(object sender, RoutedEventArgs e)
    {
        // "Show full" foregrounds Antigravity window without taking any approval action
        if (ViewModel.Approval is { } app)
        {
            AntigravityWindow.Focus(app.WindowProcessId);
        }
    }

    private async void BtnDeny_Click(object sender, RoutedEventArgs e)
    {
        await RespondAsync(false);
    }

    private async void BtnAllow_Click(object sender, RoutedEventArgs e)
    {
        await RespondAsync(true);
    }

    private async System.Threading.Tasks.Task RespondAsync(bool allow)
    {
        if (ViewModel.IsApprovalDemo)
        {
            PetStateManager.Instance.ResetToReady();
            return;
        }

        if (ViewModel.Approval is not { } target || !ViewModel.CanAnswerApproval) return;
        var mainWindow = Window.GetWindow(this) as MainWindow;
        if (mainWindow == null) return;

        PetStateManager.Instance.IsSubmittingApproval = true;
        try
        {
            bool ok = await mainWindow.AnswerNativeApprovalAsync(target, allow);
            if (!ok)
            {
                // Visible failure feedback: focus Antigravity
                AntigravityWindow.Focus(target.WindowProcessId);
            }
        }
        finally
        {
            PetStateManager.Instance.IsSubmittingApproval = false;
        }
    }
}
