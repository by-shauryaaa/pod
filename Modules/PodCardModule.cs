using System;
using System.Windows;
using System.Windows.Media;
using AgyPet.Controls;

namespace AgyPet.Modules;

// How a module's card currently presents in the shared pod shell.
public enum CardVisibility
{
    Hidden,
    Compact,
    Normal,
    Expanded
}

// Immutable description of a module card. The host owns geometry: modules only pick a
// visibility, a surface colour (or optional mesh gradient) and a content key (a change of key cross-fades the content).
public sealed record CardPresentation(
    CardVisibility Visibility,
    Color CardColor,
    string ContentKey,
    double MinExpandedHeight = PodVisualSpec.CardHeightExpandedMinimum,
    // True while the card shows controls the pointer may be about to press (an approval).
    // The host keeps such a card stationary while other cards appear or disappear.
    bool HoldsPointerCriticalUi = false,
    // When set, the host paints this mesh gradient over CardColor.
    MeshPalette? Mesh = null,
    // False stops the mesh's drift regardless of the palette (user setting).
    bool MeshMotion = true,
    // You asked for this card just now, so it goes in front: the drawer and the always-on display make way,
    // and it shows over full-screen apps too.
    bool TakesOver = false,
    // For a card whose size isn't its module's own. A change of width alone doesn't cross-fade the content.
    double? Width = null,
    // False when the content moves from one state to the next by itself, so a new colour alone doesn't cross-fade it either.
    bool ColourFades = true)
{
    public static CardPresentation Hidden { get; } = new(CardVisibility.Hidden, Colors.Transparent, "hidden");
}

// A module that renders a card in the pod. Cards are laid out left to right in registry order.
public interface IPodCardModule : IModule
{
    CardPresentation Presentation { get; }

    // Raised for any change; the host diffs Presentation and refreshes content in place
    // when only the content changed.
    event EventHandler? PresentationChanged;

    // Called twice: the host cross-fades between two instances of the content view.
    FrameworkElement CreateContentView();
    void ApplyContent(FrameworkElement view);

    // Called after the shared hover delays (180 ms in, 300 ms out).
    void SetHovered(bool hovered);

    // A click on the card background that did not start a drag.
    void OnCardClicked();
}

// Modules with background work start when the pod window loads and stop when it closes.
public interface IModuleLifecycle
{
    void Start();
    void Stop();
}
