using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using AgyPet.Models;
using AgyPet.State;

namespace AgyPet.Controls;

public partial class SpeechBubble : UserControl
{
    public SpeechBubble()
    {
        InitializeComponent();
        Loaded += (s, e) =>
        {
            PetStateManager.Instance.PropertyChanged += StateManager_PropertyChanged;
            UpdateDisplay();
        };
        Unloaded += (s, e) =>
        {
            PetStateManager.Instance.PropertyChanged -= StateManager_PropertyChanged;
        };
    }

    private void StateManager_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        UpdateDisplay();
    }

    private void UpdateDisplay()
    {
        var manager = PetStateManager.Instance;
        var state = manager.CurrentState;
        var title = manager.CurrentTitle;
        var project = manager.CurrentProject;
        var projectPath = manager.CurrentProjectPath;
        var detail = manager.CurrentDetail;
        int count = manager.PendingCount;

        TitleText.Text = string.IsNullOrWhiteSpace(title) ? "Antigravity" : title;

        // Subtitle: Project name
        if (!string.IsNullOrWhiteSpace(project) && state != PetState.Idle)
        {
            ProjectPanel.Visibility = Visibility.Visible;
            ProjectText.Text = project;
            ProjectPanel.ToolTip = string.IsNullOrWhiteSpace(projectPath) ? project : projectPath;
        }
        else
        {
            ProjectPanel.Visibility = Visibility.Collapsed;
        }

        // Detail container
        if (!string.IsNullOrWhiteSpace(detail))
        {
            DetailContainer.Visibility = Visibility.Visible;
            DetailText.Text = detail;
        }
        else
        {
            DetailContainer.Visibility = Visibility.Collapsed;
        }

        // Action buttons
        if (state == PetState.NeedsApproval)
        {
            ButtonsPanel.Visibility = Visibility.Visible;
        }
        else
        {
            ButtonsPanel.Visibility = Visibility.Collapsed;
        }

        // Queue Badge
        if (count > 1)
        {
            QueueBadge.Visibility = Visibility.Visible;
            QueueText.Text = $"1 of {count}";
        }
        else
        {
            QueueBadge.Visibility = Visibility.Collapsed;
        }

        // Bubble visibility: collapse when idle and no active status message
        bool shouldShow = state != PetState.Idle || !string.IsNullOrWhiteSpace(detail);
        Visibility = shouldShow ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AcceptButton_Click(object sender, RoutedEventArgs e)
    {
        PetStateManager.Instance.ResolveActiveApproval("allow");
    }

    private void DenyButton_Click(object sender, RoutedEventArgs e)
    {
        PetStateManager.Instance.ResolveActiveApproval("deny");
    }
}
