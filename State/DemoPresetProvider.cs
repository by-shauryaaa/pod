using System;
using System.Collections.ObjectModel;
using AgyPet.Models;

namespace AgyPet.State;

public class DemoPresetProvider
{
    private readonly PetStateManager _manager;

    public bool HasCompletedDemoTask { get; set; }
    public string? DemoReadySummary { get; set; }
    public string? DemoDoneSummary { get; set; }
    public string? DemoErrorCommandInfo { get; set; }
    public string? DemoErrorMessage { get; set; }

    public ObservableCollection<FileDiffItem> DemoChangedFiles { get; } = new()
    {
        new FileDiffItem { FileName = "App.xaml", DiffStats = "+18 −4", Additions = 18, Deletions = 4 },
        new FileDiffItem { FileName = "PillContentView.xaml", DiffStats = "+42 −12", Additions = 42, Deletions = 12 },
        new FileDiffItem { FileName = "PetStateManager.cs", DiffStats = "+35 −8", Additions = 35, Deletions = 8 },
        new FileDiffItem { FileName = "MainWindow.xaml.cs", DiffStats = "+24 −6", Additions = 24, Deletions = 6 },
        new FileDiffItem { FileName = "AgyPet.csproj", DiffStats = "+1 −0", Additions = 1, Deletions = 0 }
    };

    public DemoPresetProvider(PetStateManager manager)
    {
        _manager = manager;
    }

    public void ShowReadyDemo(bool expanded = false)
    {
        _manager.RunOnUiAction(() =>
        {
            if (_manager.PendingApprovals.Count > 0) return;
            _manager.StopTimersForDemo();
            _manager.IsDemoMode = true;
            _manager.SetApprovalDemoState(false);
            _manager.CurrentState = PetState.Ready;
            _manager.ArmIdleTimer();
            _manager.CurrentTitle = "Ready";
            _manager.CurrentProject = "pod";
            _manager.CurrentChatName = "UI Redesign";
            _manager.CurrentDetail = "";
            _manager.CurrentExtraText = "";
            HasCompletedDemoTask = true;
            DemoReadySummary = "Last task finished 2m ago · Edited 4 files";
            _manager.NotifyHasPreviousTaskChanged();
            _manager.IsExpanded = expanded;
            _manager.FilteredPreviousSteps.Clear();
        });
    }

    public void ShowWorkingCollapsedDemo()
    {
        _manager.RunOnUiAction(() =>
        {
            if (_manager.PendingApprovals.Count > 0) return;
            _manager.StopTimersForDemo();
            _manager.IsDemoMode = true;
            _manager.SetApprovalDemoState(false);
            _manager.CurrentState = PetState.Working;
            _manager.CurrentTitle = "Analyzing App.xaml.cs #L40–75";
            _manager.CurrentProject = "pod";
            _manager.CurrentChatName = "UI Redesign";
            _manager.CurrentDetail = "Reading 35 lines";
            _manager.IsExpanded = false;
        });
    }

    public void ShowWorkingExpandedDemo()
    {
        _manager.RunOnUiAction(() =>
        {
            if (_manager.PendingApprovals.Count > 0) return;
            _manager.StopTimersForDemo();
            _manager.IsDemoMode = true;
            _manager.SetApprovalDemoState(false);
            _manager.CurrentState = PetState.Working;
            _manager.CurrentTitle = "Compiling project";
            _manager.CurrentProject = "pod";
            _manager.CurrentChatName = "UI Redesign";
            _manager.CurrentDetail = "dotnet build --configuration Release";
            _manager.FilteredPreviousSteps.Clear();
            _manager.FilteredPreviousSteps.Add(new StepItem { StepIndex = 3, Title = "Edited PillContentView.xaml +42 −12", Detail = "PillContentView.xaml" });
            _manager.FilteredPreviousSteps.Add(new StepItem { StepIndex = 2, Title = "Analyzed App.xaml.cs", Detail = "App.xaml.cs" });
            _manager.FilteredPreviousSteps.Add(new StepItem { StepIndex = 1, Title = "Thought for 4s", IsThinking = true, ThinkingDurationSeconds = 4.0 });
            _manager.NotifyFilteredPreviousStepsChanged();
            _manager.IsExpanded = true;
        });
    }

    public void ShowApprovalDemo()
    {
        _manager.RunOnUiAction(() =>
        {
            if (_manager.PendingApprovals.Count > 0) return;
            _manager.StopTimersForDemo();
            _manager.IsDemoMode = true;
            _manager.SetApprovalDemoState(true);
            _manager.CurrentTitle = "Allow running tests?";
            _manager.CurrentProject = "frontend-app";
            _manager.CurrentChatName = "UI Redesign";
            _manager.CurrentDetail = "dotnet test --configuration Release";
            _manager.CurrentState = PetState.NeedsApproval;
        });
    }

    public void ShowApprovalTruncatedDemo()
    {
        _manager.RunOnUiAction(() =>
        {
            if (_manager.PendingApprovals.Count > 0) return;
            _manager.StopTimersForDemo();
            _manager.IsDemoMode = true;
            _manager.SetApprovalDemoState(true);
            _manager.CurrentTitle = "Allow deploying build artifacts?";
            _manager.CurrentProject = "frontend-app";
            _manager.CurrentChatName = "UI Redesign";
            _manager.CurrentDetail = "$dist = 'C:\\Users\\Shaurya\\Code\\pod\\dist'\nGet-ChildItem $dist | ForEach-Object {\n    Write-Host \"Deploying $($_.Name)...\"\n    Copy-Item $_.FullName \"$env:LOCALAPPDATA\\AgyPet\\$($_.Name)\" -Force\n    Write-Host \"Done with $($_.Name)\"\n}\nWrite-Host 'Deployment complete successfully'";
            _manager.CurrentState = PetState.NeedsApproval;
        });
    }

    public void ShowQuotaReachedDemo(bool expanded = false)
    {
        _manager.RunOnUiAction(() =>
        {
            if (_manager.PendingApprovals.Count > 0) return;
            _manager.StopTimersForDemo();
            _manager.IsDemoMode = true;
            _manager.SetApprovalDemoState(false);
            _manager.CurrentState = PetState.QuotaReached;
            _manager.CurrentTitle = "Quota reached";
            _manager.CurrentProject = "pod";
            _manager.CurrentChatName = "UI Redesign";
            _manager.CurrentDetail = "Refreshes at 3:48 PM";
            _manager.IsExpanded = expanded;
        });
    }

    public void ShowDoneDemo(bool expanded = false)
    {
        _manager.RunOnUiAction(() =>
        {
            if (_manager.PendingApprovals.Count > 0) return;
            _manager.StopTimersForDemo();
            _manager.IsDemoMode = true;
            _manager.SetApprovalDemoState(false);
            _manager.CurrentState = PetState.Done;
            _manager.CurrentTitle = "Task finished";
            _manager.CurrentProject = "pod";
            _manager.CurrentChatName = "UI Redesign";
            _manager.CurrentDetail = "Edited 4 files · 3 commands · 2m 14s";
            HasCompletedDemoTask = true;
            DemoDoneSummary = "Edited 4 files · 3 commands · 2m 14s";
            _manager.NotifyHasPreviousTaskChanged();
            _manager.IsExpanded = expanded;
        });
    }

    public void ShowErrorDemo(bool expanded = false)
    {
        _manager.RunOnUiAction(() =>
        {
            if (_manager.PendingApprovals.Count > 0) return;
            _manager.StopTimersForDemo();
            _manager.IsDemoMode = true;
            _manager.SetApprovalDemoState(false);
            _manager.CurrentState = PetState.Error;
            _manager.CurrentTitle = "Task failed";
            _manager.CurrentProject = "pod";
            _manager.CurrentChatName = "UI Redesign";
            _manager.CurrentDetail = "git push origin master · PowerShell · exit code 1 · 2.1s";
            DemoErrorCommandInfo = "git push origin master · PowerShell · exit code 1 · 2.1s";
            DemoErrorMessage = "error: failed to push some refs to 'origin'\nUpdates were rejected because the remote contains work that you do not have locally.";
            _manager.IsExpanded = expanded;
        });
    }
}
