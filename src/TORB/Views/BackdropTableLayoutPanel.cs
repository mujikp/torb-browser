namespace TORB;

internal sealed class BackdropTableLayoutPanel : TableLayoutPanel, IBackdropSurface
{
    internal double SurfaceOpacity = 0;
    internal BackdropTableLayoutPanel()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.SupportsTransparentBackColor, true);
        DoubleBuffered = true;
        BackColor = Color.Transparent;
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (FindForm() is BrowserForm browser) browser.DrawSurfaceBackdrop(e.Graphics, this, SurfaceOpacity);
        else base.OnPaintBackground(e);
    }
}
