using System.Drawing.Imaging;
namespace TORB;

internal sealed class BackdropPictureBox : PictureBox, IBackdropSurface
{
    internal double SurfaceOpacity = 0;
    internal bool IsLogoTransparent;
    internal BackdropPictureBox()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.SupportsTransparentBackColor, true);
        DoubleBuffered = true;
        BackColor = Color.Transparent;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (!IsLogoTransparent || Image == null) { base.OnPaint(e); return; }
        double scale = Math.Min((double)Width / Image.Width, (double)Height / Image.Height);
        var target = new Rectangle((Width - (int)(Image.Width * scale)) / 2, (Height - (int)(Image.Height * scale)) / 2, (int)(Image.Width * scale), (int)(Image.Height * scale));
        using var colors = new ImageAttributes();
        // The approved source icon keeps its white fill; only the toolbar reveals the shared canvas.
        colors.SetColorKey(Color.FromArgb(245, 245, 245), Color.White);
        e.Graphics.DrawImage(Image, target, 0, 0, Image.Width, Image.Height, GraphicsUnit.Pixel, colors);
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (FindForm() is BrowserForm browser) browser.DrawSurfaceBackdrop(e.Graphics, this, SurfaceOpacity);
        else base.OnPaintBackground(e);
    }
}
