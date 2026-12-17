using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TORB;

internal sealed partial class LinkReader
{
    private int[] glyphPixels = [], shadowPixels = [];
    private Point rasterScroll;
    private float rasterZoom;
    private int rasterFirstLine;
    private bool canShiftGlyphs;
    internal long GlyphRasterPixels
    {
        get; private set;
    }
    [DllImport("gdi32.dll")] private static extern bool SetViewportOrgEx(IntPtr dc, int x, int y, IntPtr previous);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern IntPtr GetScrollPosition(IntPtr window, int message, IntPtr wparam, ref Point position);

    private void CaptureNativeGlyphs()
    {
        Point position = default;
        GetScrollPosition(Handle, 0x04dd, IntPtr.Zero, ref position);
        int displacement = position.Y - rasterScroll.Y;
        bool canReuse = canShiftGlyphs && glyphLayer?.Size == ClientSize && rasterZoom == ZoomFactor &&
            position.X == rasterScroll.X && Math.Abs(displacement) < ClientSize.Height &&
            Math.Abs(FirstVisibleLine - rasterFirstLine) <= Math.Abs(displacement) + 1;
        if (canReuse && displacement == 0)
        {
            glyphsDirty = false;
            return;
        }
        EnsureGlyphStorage();
        Rectangle exposed = ClientRectangle;
        if (canReuse && displacement != 0)
        {
            ShiftGlyphRows(displacement);
            // Include the antialiased edge and one-pixel text halo at the retained/exposed boundary.
            int height = Math.Min(ClientSize.Height, Math.Abs(displacement) + 2);
            exposed = new Rectangle(0, displacement > 0 ? ClientSize.Height - height : 0, ClientSize.Width, height);
        }
        CaptureGlyphRegion(exposed);
        if (canReuse && displacement != 0)
        {
            // Clipping removes offscreen glyphs whose one-pixel halo was present before the shift.
            var edge = new Rectangle(0, displacement > 0 ? 0 : ClientSize.Height - 2, ClientSize.Width, 2);
            CaptureGlyphRegion(edge);
        }
        WriteGlyphBitmap(glyphLayer!, glyphPixels);
        WriteGlyphBitmap(glyphShadow!, shadowPixels);
        rasterScroll = position;
        rasterZoom = ZoomFactor;
        rasterFirstLine = FirstVisibleLine;
        canShiftGlyphs = true;
        glyphsDirty = false;
        GlyphRasterCount++;
    }
    private void EnsureGlyphStorage()
    {
        if (glyphLayer?.Size == ClientSize)
            return;
        DisposeGlyphBuffers();
        glyphLayer = CreateGlyphBitmap();
        glyphShadow = CreateGlyphBitmap();
        glyphPixels = new int[ClientSize.Width * ClientSize.Height];
        shadowPixels = new int[glyphPixels.Length];
    }
    private Bitmap CreateGlyphBitmap()
    {
        var bitmap = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppPArgb);
        bitmap.SetResolution(DeviceDpi, DeviceDpi);
        return bitmap;
    }
    private void ShiftGlyphRows(int displacement)
    {
        int source = Math.Max(0, displacement) * ClientSize.Width * sizeof(int);
        int destination = Math.Max(0, -displacement) * ClientSize.Width * sizeof(int);
        int bytes = (ClientSize.Height - Math.Abs(displacement)) * ClientSize.Width * sizeof(int);
        Buffer.BlockCopy(glyphPixels, source, glyphPixels, destination, bytes);
        Buffer.BlockCopy(shadowPixels, source, shadowPixels, destination, bytes);
    }
    private void CaptureGlyphRegion(Rectangle exposed)
    {
        var capture = Rectangle.Intersect(ClientRectangle, Rectangle.Inflate(exposed, 1, 1));
        var pixels = CaptureGlyphPixels(capture);
        GlyphRasterPixels += (long)capture.Width * capture.Height;
        for (int y = exposed.Top; y < exposed.Bottom; y++)
        {
            int source = (y - capture.Top) * capture.Width + exposed.Left - capture.Left;
            int destination = y * ClientSize.Width + exposed.Left;
            Array.Copy(pixels.Glyphs, source, glyphPixels, destination, exposed.Width);
            Array.Copy(pixels.Shadow, source, shadowPixels, destination, exposed.Width);
        }
    }
    private (int[] Glyphs, int[] Shadow) CaptureGlyphPixels(Rectangle capture)
    {
        int windowStyle = GetWindowStyle(Handle, -20);
        // Native printing must leave our black/white matte intact. Only offscreen capture uses transparency.
        SetWindowStyle(Handle, -20, windowStyle | 0x20);
        try
        {
            using var black = CaptureNativeRegion(capture, Color.Black);
            using var white = CaptureNativeRegion(capture, Color.White);
            return GlyphCompositor.Compose(ReadPixels(black), ReadPixels(white), capture.Size, TextShadowOpacity);
        }
        finally { SetWindowStyle(Handle, -20, windowStyle); }
    }
    private Bitmap CaptureNativeRegion(Rectangle bounds, Color background)
    {
        var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        try
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.Clear(background);
            var dc = graphics.GetHdc();
            try
            {
                SetViewportOrgEx(dc, -bounds.X, -bounds.Y, IntPtr.Zero);
                var print = Message.Create(Handle, WM_PRINTCLIENT, dc, (IntPtr)PRF_CLIENT);
                base.WndProc(ref print);
            }
            finally { graphics.ReleaseHdc(dc); }
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }
    private static void WriteGlyphBitmap(Bitmap bitmap, int[] pixels)
    {
        var locked = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            Marshal.Copy(pixels, 0, locked.Scan0, pixels.Length);
        }
        finally { bitmap.UnlockBits(locked); }
    }
}
