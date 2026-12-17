namespace TORB;

internal sealed partial class LinkReader
{
    private ReaderCanvas? canvas;
    internal Control FrameSurface => canvas is { Visible: true } ? canvas : this;
    private void UpdateCanvas()
    {
        if (!transparentBackdrop || Parent == null || Disposing || IsDisposed)
        {
            canvas?.Dispose();
            canvas = null;
            return;
        }
        if (canvas == null)
        {
            canvas = new ReaderCanvas(this) { Name = "ReaderCanvas", TabStop = false };
            Parent.Controls.Add(canvas);
        }
        if (canvas.Parent != Parent)
            canvas.Parent = Parent;
        canvas.Bounds = new Rectangle(Parent.PointToClient(PointToScreen(Point.Empty)), ClientSize);
        canvas.Visible = Visible;
        canvas.BringToFront();
    }
    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        UpdateCanvas();
    }
    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        UpdateCanvas();
    }
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        UpdateCanvas();
    }
    internal void PaintCanvas(Graphics graphics)
    {
        if (Disposing || IsDisposed || !transparentBackdrop)
            return;
        var dc = graphics.GetHdc();
        try
        {
            DrawBufferedFrame(dc);
        }
        finally { graphics.ReleaseHdc(dc); }
    }
    private void InvalidateFrame()
    {
        Invalidate(false);
        canvas?.Invalidate(false);
    }
}
