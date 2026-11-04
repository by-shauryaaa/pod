using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AgyPet.Views.PodSettings;

public abstract class SettingsPage : ScrollViewer, IDisposable
{
    public abstract string Id { get; }

    protected SettingsPage()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Focusable = false;
    }

    public virtual void Load() { }

    public virtual void Dispose() { }

    public virtual void OnSettingsChanged(string? propertyName) { }

    public void ScrollTo(string anchor)
    {
        if (string.IsNullOrWhiteSpace(anchor)) return;
        var target = FindElementByTag(Content as DependencyObject, anchor);
        target?.BringIntoView();
    }

    private static FrameworkElement? FindElementByTag(DependencyObject? root, string tag)
    {
        if (root == null) return null;
        if (root is FrameworkElement fe && string.Equals(fe.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
        {
            return fe;
        }

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            var found = FindElementByTag(child, tag);
            if (found != null) return found;
        }

        // Also check logical tree for non-visuals / panels
        if (root is Panel panel)
        {
            foreach (UIElement child in panel.Children)
            {
                var found = FindElementByTag(child, tag);
                if (found != null) return found;
            }
        }
        else if (root is ContentControl cc && cc.Content is DependencyObject childContent)
        {
            var found = FindElementByTag(childContent, tag);
            if (found != null) return found;
        }
        else if (root is Decorator dec && dec.Child != null)
        {
            var found = FindElementByTag(dec.Child, tag);
            if (found != null) return found;
        }

        return null;
    }
}
