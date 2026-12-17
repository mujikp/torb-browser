namespace TORB;

internal sealed class BackdropPictureBox : PictureBox, IBackdropSurface
{
    internal double SurfaceOpacity = 0;
    internal BackdropPictureBox()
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
