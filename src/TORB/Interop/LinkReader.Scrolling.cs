using System.Runtime.InteropServices;
namespace TORB;

internal sealed partial class LinkReader
{
    private bool isScrolling;
    [DllImport("user32.dll")] private static extern bool ValidateRect(IntPtr window, IntPtr rectangle);
    private bool TryHandleBufferedScroll(ref Message message)
    {
        bool isScrollMessage = message.Msg is 0x0114 or 0x0115 or 0x020a or 0x020e or 0x00b5 or 0x00b6 or 0x00b7 or 0x04de ||
            message.Msg == 0x0100 && (Keys)message.WParam.ToInt32() is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End;
        if (!isScrollMessage || !transparentBackdrop || BackgroundPainter == null || isScrolling || isUpdatingDocument || !Visible)
            return false;
        using var update = new NativeTextUpdate(Handle);
        isScrolling = true;
        try
        {
            base.WndProc(ref message);
        }
        finally
        {
            glyphsDirty = true;
            try
            {
                update.Dispose();
            }
            finally { isScrolling = false; }
            // Coalesce queued wheel messages into one paint rather than blocking each input on a full raster.
            InvalidateFrame();
        }
        return true;
    }
}
