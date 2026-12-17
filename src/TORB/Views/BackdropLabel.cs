namespace TORB;

internal sealed class BackdropLabel : Label, IBackdropSurface
{
    internal BackdropLabel()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        UseMnemonic = false;
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (FindForm() is BrowserForm browser) browser.DrawSurfaceBackdrop(e.Graphics, this, 0);
        else base.OnPaintBackground(e);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (FindForm() is not BrowserForm) { base.OnPaint(e); return; }
        var bounds = new Rectangle(Padding.Left, Padding.Top, Math.Max(0, Width - Padding.Horizontal), Math.Max(0, Height - Padding.Vertical));
        var flags = AutoEllipsis ? TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis : MaximumSize.Width > 0 ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine;
        if (TextAlign is ContentAlignment.MiddleLeft or ContentAlignment.MiddleCenter or ContentAlignment.MiddleRight) flags |= TextFormatFlags.VerticalCenter;
        if (TextAlign is ContentAlignment.TopCenter or ContentAlignment.MiddleCenter or ContentAlignment.BottomCenter) flags |= TextFormatFlags.HorizontalCenter;
        else if (TextAlign is ContentAlignment.TopRight or ContentAlignment.MiddleRight or ContentAlignment.BottomRight) flags |= TextFormatFlags.Right;
        OverlayText.Draw(this, e.Graphics, bounds, flags);
    }
}
