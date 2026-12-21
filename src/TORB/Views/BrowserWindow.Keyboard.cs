using Microsoft.UI.Xaml.Input;
using Windows.System;
namespace TORB.Desktop;
internal sealed partial class BrowserWindow
{
    private void InstallKeyboardShortcuts()
    {
        root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        void Add(VirtualKey key, Action action, VirtualKeyModifiers modifiers = VirtualKeyModifiers.Control)
        {
            var shortcut = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
            shortcut.Invoked += (_, args) => { action(); args.Handled = true; };
            root.KeyboardAccelerators.Add(shortcut);
        }
        void Zoom(float multiplier) => scroll.ChangeView(null, null, Math.Clamp(scroll.ZoomFactor * multiplier, .5f, 3f));
        Add(VirtualKey.T, async () => await ChangeTabAsync(runtime.AddTab));
        Add(VirtualKey.W, async () => await ChangeTabAsync(() => runtime.CloseTab(runtime.ActiveTab)));
        Add(VirtualKey.R, async () => await runtime.ReloadAsync());
        Add(VirtualKey.F5, async () => await runtime.ReloadAsync(), VirtualKeyModifiers.None);
        Add(VirtualKey.Left, async () => await runtime.GoBackAsync(), VirtualKeyModifiers.Menu);
        Add(VirtualKey.Right, async () => await runtime.GoForwardAsync(), VirtualKeyModifiers.Menu);
        Add(VirtualKey.Add, () => Zoom(1.25f));
        Add((VirtualKey)187, () => Zoom(1.25f));
        Add(VirtualKey.Subtract, () => Zoom(.8f));
        Add((VirtualKey)189, () => Zoom(.8f));
        Add(VirtualKey.Number0, () => scroll.ChangeView(null, null, 1f));
        Add(VirtualKey.L, () => { address.Focus(Microsoft.UI.Xaml.FocusState.Keyboard); address.SelectAll(); });
    }
}
