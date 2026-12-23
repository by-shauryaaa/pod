using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;

namespace AgyPet.Views.PodSettings;

// Screen readers and Voice Access flip WPF's own switches without a click, so a handler on Click never hears of it:
// the switch moves and nothing is saved. These turn that request into a real click.
public sealed class ClickableSwitch : CheckBox
{
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(ClickableSwitch owner) : CheckBoxAutomationPeer(owner), IToggleProvider
    {
        void IToggleProvider.Toggle()
        {
            if (!IsEnabled()) throw new System.Windows.Automation.ElementNotEnabledException();
            owner.OnClick();
        }
    }
}

public sealed class ClickableChoice : RadioButton
{
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(ClickableChoice owner) : RadioButtonAutomationPeer(owner), ISelectionItemProvider
    {
        void ISelectionItemProvider.Select()
        {
            if (!IsEnabled()) throw new System.Windows.Automation.ElementNotEnabledException();
            owner.OnClick();
        }
    }
}
