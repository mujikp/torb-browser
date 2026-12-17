namespace TORB;

internal sealed class ReaderCanvas(LinkReader reader) : Control
{
    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }
    protected override void OnPaint(PaintEventArgs e) => reader.PaintCanvas(e.Graphics);
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0084)
        {
            // Native RichEdit underneath still owns the cursor, links, selection and keyboard focus.
            message.Result = (IntPtr)(-1); // HTTRANSPARENT within this UI thread.
            return;
        }
        if (message.Msg == 0x0014)
        {
            message.Result = (IntPtr)1;
            return;
        }
        base.WndProc(ref message);
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        TabStop = false;
        AccessibleRole = AccessibleRole.None;
    }
}
