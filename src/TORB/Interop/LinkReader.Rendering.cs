using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TORB;

internal sealed partial class LinkReader
{
    private readonly BufferedGraphicsContext rasterContext = new();
    private Bitmap? glyphLayer, glyphShadow;
    private bool glyphsDirty = true;
    internal double TextShadowOpacity = .88;
    internal int GlyphRasterCount
    {
        get; private set;
    }
    internal int BufferedFrameCount
    {
        get; private set;
    }
    private const int WM_PRINTCLIENT = 0x0318;
    private const int PRF_CLIENT = 4;
    [StructLayout(LayoutKind.Sequential)]
    private struct PaintRect
    {
        public int Left, Top, Right, Bottom;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct PaintState
    {
        public IntPtr Dc; public int Erase; public PaintRect Rectangle; public int Restore, Incremental;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Reserved;
    }
    [DllImport("user32.dll")] private static extern IntPtr BeginPaint(IntPtr window, ref PaintState state);
    [DllImport("user32.dll")] private static extern bool EndPaint(IntPtr window, ref PaintState state);
    internal void InvalidateBackdropFrame() => InvalidateFrame();
    internal void InvalidateGlyphs()
    {
        canShiftGlyphs = false;
        glyphsDirty = true;
        InvalidateFrame();
    }
    protected override void OnTextChanged(EventArgs e)
    {
        canShiftGlyphs = false;
        glyphsDirty = true;
        base.OnTextChanged(e);
    }
    protected override void OnSelectionChanged(EventArgs e)
    {
        canShiftGlyphs = false;
        glyphsDirty = true;
        base.OnSelectionChanged(e);
    }
    protected override void OnVScroll(EventArgs e)
    {
        glyphsDirty = true;
        base.OnVScroll(e);
        if (!isUpdatingDocument)
            ViewportChanged?.Invoke();
    }
    protected override void OnHScroll(EventArgs e)
    {
        glyphsDirty = true;
        base.OnHScroll(e);
        if (!isUpdatingDocument)
            ViewportChanged?.Invoke();
    }
    protected override void OnGotFocus(EventArgs e)
    {
        canShiftGlyphs = false;
        glyphsDirty = true;
        base.OnGotFocus(e);
    }
    protected override void OnLostFocus(EventArgs e)
    {
        canShiftGlyphs = false;
        glyphsDirty = true;
        base.OnLostFocus(e);
    }
    protected override void OnSizeChanged(EventArgs e)
    {
        canShiftGlyphs = false;
        glyphsDirty = true;
        base.OnSizeChanged(e);
        UpdateCanvas();
        if (!isUpdatingDocument)
            ViewportChanged?.Invoke();
    }
    protected override void OnFontChanged(EventArgs e)
    {
        canShiftGlyphs = false;
        glyphsDirty = true;
        base.OnFontChanged(e);
    }
    protected override void OnHandleDestroyed(EventArgs e)
    {
        DisposeGlyphBuffers();
        base.OnHandleDestroyed(e);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            canvas?.Dispose();
            canvas = null;
        }
        base.Dispose(disposing);
        if (disposing)
        {
            DisposeGlyphBuffers();
            rasterContext.Dispose();
        }
    }
    private void DisposeGlyphBuffers()
    {
        glyphLayer?.Dispose();
        glyphLayer = null;
        glyphShadow?.Dispose();
        glyphShadow = null;
        glyphPixels = shadowPixels = [];
        canShiftGlyphs = false;
        glyphsDirty = true;
    }
    private void PaintBufferedWindow()
    {
        var state = new PaintState { Reserved = new byte[32] };
        var dc = BeginPaint(Handle, ref state);
        try
        {
            if (dc != IntPtr.Zero)
                DrawBufferedFrame(dc);
        }
        finally { EndPaint(Handle, ref state); }
    }
    private void DrawBufferedFrame(IntPtr targetDc)
    {
        if (ClientSize.Width < 1 || ClientSize.Height < 1 || BackgroundPainter == null)
            return;
        if (glyphsDirty || glyphLayer?.Size != ClientSize)
            CaptureNativeGlyphs();
        using var target = Graphics.FromHdc(targetDc);
        rasterContext.MaximumBuffer = new Size(ClientSize.Width + 1, ClientSize.Height + 1);
        using var frame = rasterContext.Allocate(target, ClientRectangle);
        BackgroundPainter(frame.Graphics);
        if (glyphShadow != null)
            frame.Graphics.DrawImageUnscaled(glyphShadow, 0, 0);
        if (glyphLayer != null)
            frame.Graphics.DrawImageUnscaled(glyphLayer, 0, 0);
        frame.Render(target);
        BufferedFrameCount++;
    }
    private static int[] ReadPixels(Bitmap image)
    {
        var pixels = new int[image.Width * image.Height];
        var locked = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            Marshal.Copy(locked.Scan0, pixels, 0, pixels.Length);
        }
        finally { image.UnlockBits(locked); }
        return pixels;
    }
}
