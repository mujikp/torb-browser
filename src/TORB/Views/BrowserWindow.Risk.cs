using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
namespace TORB.Desktop;
internal static class RiskButton
{
    private static readonly Color Red = Color.FromArgb(255, 153, 75, 76);
    private static SolidColorBrush Ink() => new(Microsoft.UI.Colors.White);
    private static SolidColorBrush Fill() => new(Red);

    internal static void Set(Control control, bool active = true)
    {
        if ((control.ReadLocalValue(Control.BackgroundProperty) is SolidColorBrush brush && brush.Color == Red) == active) return;
        if (active)
        {
            control.Background = Fill();
            control.Foreground = Ink();
        }
        else
        {
            control.ClearValue(Control.BackgroundProperty);
            control.ClearValue(Control.ForegroundProperty);
        }
        string prefix = control switch { ComboBox => "ComboBox", MenuFlyoutItem => "MenuFlyoutItem", _ => "Button" };
        foreach (string state in new[] { "PointerOver", "Pressed" })
        {
            string background = prefix + "Background" + state, foreground = prefix + "Foreground" + state;
            if (active)
            {
                control.Resources[background] = Fill();
                control.Resources[foreground] = Ink();
            }
            else
            {
                control.Resources.Remove(background);
                control.Resources.Remove(foreground);
            }
        }
    }

    internal static void HighlightOn(ToggleSwitch toggle)
    {
        foreach (string state in new[] { "", "PointerOver", "Pressed" })
            toggle.Resources["ToggleSwitchFillOn" + state] = Fill();
    }

    internal static Style ApprovalStyle() => new(typeof(Button))
    {
        Setters = { new Setter(Control.BackgroundProperty, Fill()), new Setter(Control.ForegroundProperty, Ink()) }
    };
}
