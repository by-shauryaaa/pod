using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace AgyPet.Modules.Minis;

// What one mini shows. Every mini is drawn by the shared MiniView, so providers only pick an icon, a text and a surface.
public sealed record MiniPresentation(bool Visible, Geometry Icon, string Text, Color Surface, string? SecondaryText = null)
{
    public static MiniPresentation Hidden { get; } = new(false, Geometry.Empty, "", Colors.Transparent);
}

public abstract record MiniOption(string Key, string Label, string? Description);
public sealed record MiniToggleOption(string Key, string Label, string? Description, bool Default) : MiniOption(Key, Label, Description);
public sealed record MiniChoiceOption(string Key, string Label, string? Description,
    IReadOnlyList<(string Value, string Label)> Choices, string Default) : MiniOption(Key, Label, Description);

// Anything that can put a mini on the AOD: a mod (implemented next to IPodCardModule) or a built-in such as Date & time.
public interface IMiniProvider
{
    // Stable key in AodSettings.Minis.
    string MiniId { get; }
    string MiniName { get; }
    string MiniDescription { get; }
    Geometry MiniIcon { get; }
    bool DefaultEnabled { get; }
    // Whether its words are in Allo and move, like MovingTitle in the drawer. It has one text, no SecondaryText.
    bool MovingMini => false;

    IReadOnlyList<MiniOption> MiniOptions => Array.Empty<MiniOption>();
    string? ValidateMiniOptions(IReadOnlyDictionary<string, string> values) => null;

    // MiniPresentation.Hidden when there is nothing to show right now.
    MiniPresentation MiniPresentation { get; }
    event EventHandler? MiniPresentationChanged;

    // True while the AOD shows this mini, so providers only keep timers running when they are seen.
    void SetMiniShowing(bool showing) { }

    void OnMiniClicked() { }

    // Expandable minis (§1.4).
    bool IsExpandable => false;
    FrameworkElement? CreateExpandedView() => null;
    void ApplyExpanded(FrameworkElement view) { }
}

// A mod that provides several minis exposes them via IMiniSource (§1.1).
public interface IMiniSource
{
    IReadOnlyList<IMiniProvider> Minis { get; }
}
