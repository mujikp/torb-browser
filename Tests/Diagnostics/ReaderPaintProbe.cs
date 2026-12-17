using System.Runtime.InteropServices;
using System.Drawing.Imaging;

internal sealed class ReaderPaintProbe : NativeWindow
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds
    {
        public int Left, Top, Right, Bottom;
    }
    [DllImport("user32.dll")] private static extern bool GetUpdateRect(IntPtr window, out Bounds bounds, bool erase);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern uint GetPixel(IntPtr dc, int x, int y);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);
    internal int[] ReadClient(Control reader)
    {
        using var image = new Bitmap(reader.ClientSize.Width, reader.ClientSize.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(image))
        {
            var target = graphics.GetHdc();
            var source = GetDC(reader.Handle);
            try
            {
                if (!BitBlt(target, 0, 0, image.Width, image.Height, source, 0, 0, 0x00cc0020))
                    throw new Exception("Cannot sample owned reader client surface");
            }
            finally { ReleaseDC(reader.Handle, source); graphics.ReleaseHdc(target); }
        }
        var pixels = new int[image.Width * image.Height];
        var locked = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            Marshal.Copy(locked.Scan0, pixels, 0, pixels.Length);
        }
        finally { image.UnlockBits(locked); }
        return pixels;
    }
    internal uint[] ReadBackground(Control reader)
    {
        var dc = GetDC(reader.Handle);
        try
        {
            return Enumerable.Range(1, 8).Select(row => GetPixel(dc, reader.ClientSize.Width - 50, row * reader.ClientSize.Height / 10)).ToArray();
        }
        finally { ReleaseDC(reader.Handle, dc); }
    }
    internal List<Rectangle> Regions { get; } = [];
    internal ReaderPaintProbe(Control reader) => AssignHandle(reader.Handle);
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x000f && GetUpdateRect(Handle, out var bounds, false))
            Regions.Add(Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom));
        base.WndProc(ref message);
    }
}
