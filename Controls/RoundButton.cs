using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace AgyPet.Controls;

// The black circle with an icon in the card's colour: 30 wide, 5 from the card's edge, and a little smaller while it's pressed.
public sealed class RoundButton : Button
{
    public const double Size = 30, IconSize = 19, Inset = 5;

    private static readonly ControlTemplate Look = Shape("<Ellipse Fill='Black'/>", "");

    public RoundButton() { Template = Look; Width = Height = Size; FocusVisualStyle = null; VerticalAlignment = VerticalAlignment.Center; }

    // back: what's behind the icon. trigger: more triggers for it.
    internal static ControlTemplate Shape(string back, string trigger) => (ControlTemplate)XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
        "<Grid x:Name='All' Background='Transparent' RenderTransformOrigin='.5,.5'>" + back + "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid>" +
        "<ControlTemplate.Triggers>" + trigger + "<Trigger Property='IsPressed' Value='True'><Setter TargetName='All' Property='RenderTransform'><Setter.Value><ScaleTransform ScaleX='.92' ScaleY='.92'/></Setter.Value></Setter></Trigger>" +
        "</ControlTemplate.Triggers></ControlTemplate>");
}
