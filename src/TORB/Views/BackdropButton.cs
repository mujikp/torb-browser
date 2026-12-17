namespace TORB;

internal sealed class BackdropButton : Button, IBackdropSurface
{
    private bool isHovered, isPressed;
    internal bool IsSelectedTab;
    internal BackdropButton()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        BackColor = Color.Transparent;
    }
    protected override void OnMouseEnter(EventArgs e) { isHovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { isHovered = isPressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { isPressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { isPressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (FindForm() is BrowserForm browser) browser.DrawSurfaceBackdrop(e.Graphics, this, isPressed ? .65 : isHovered ? .45 : .15);
        else base.OnPaintBackground(e);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (FindForm() is not BrowserForm) { base.OnPaint(e); return; }
        OnPaintBackground(e);
        OverlayText.Draw(this, e.Graphics, ClientRectangle, TextFormatFlags.SingleLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (IsSelectedTab)
        {
            using var underline = new Pen(ForeColor, 2);
            e.Graphics.DrawLine(underline, 7, Height - 2, Width - 7, Height - 2);
        }
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -3, -3), ForeColor, Color.Transparent);
    }
}
