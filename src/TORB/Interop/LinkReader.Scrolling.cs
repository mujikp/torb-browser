using System.Runtime.InteropServices;
namespace TORB;

internal sealed partial class LinkReader
{
    private const int WM_SETREDRAW = 0x000b;
    private bool isScrolling;
    [DllImport("user32.dll")] private static extern bool UpdateWindow(IntPtr window);
    private bool TryHandleBufferedScroll(ref Message message)
    {
        bool isScrollMessage = message.Msg is 0x0114 or 0x0115 or 0x020a or 0x020e or 0x00b5 or 0x00b6 or 0x00b7 or 0x04de ||
            message.Msg == 0x0100 && (Keys)message.WParam.ToInt32() is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End;
        if (!isScrollMessage || !transparentBackdrop || BackgroundPainter == null || isScrolling || isUpdatingDocument || !Visible)
            return false;
        isScrolling = true;
        SetNativeRedraw(false);
        try
        {
            base.WndProc(ref message);
        }
        finally
        {
            glyphsDirty = true;
            SetNativeRedraw(true);
            isScrolling = false;
            // RichEdit can paint directly while scrolling. Present only the completed native layout and backdrop.
            Invalidate(false);
            UpdateWindow(Handle);
        }
        return true;
    }
    private void SetNativeRedraw(bool isEnabled)
    {
        var redraw = Message.Create(Handle, WM_SETREDRAW, isEnabled ? (IntPtr)1 : IntPtr.Zero, IntPtr.Zero);
        base.WndProc(ref redraw);
    }
}
