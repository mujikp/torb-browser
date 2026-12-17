using System.Diagnostics;
using System.Reflection;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using TORB;

internal static class ScrollPipelineTests
{
    private const BindingFlags FLAGS = BindingFlags.Instance | BindingFlags.NonPublic;
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wparam, IntPtr lparam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    internal static void Run()
    {
        Application.EnableVisualStyles();
        string directory = Path.Combine(Path.GetTempPath(), "TORB-pipeline-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Execute(directory);
        }
        finally { Directory.Delete(directory, true); }
    }
    private static void Execute(string directory)
    {
        string html = string.Concat(Enumerable.Range(0, 400).Select(i => $"<p><a href='/item/{i}'>Row {i:D3} Native layout and scroll fixture</a> with readable text</p>"));
        using var form = new BrowserForm((uri, token, viewport) => Task.FromResult(PageParser.Parse(html, uri.AbsoluteUri)), Path.Combine(directory, "bookmarks.json"));
        form.Show();
        var navigation = form.NavigateForTest("https://example.com/scroll");
        while (!navigation.IsCompleted)
            Application.DoEvents();
        navigation.GetAwaiter().GetResult();
        form.ClientSize = new Size(1920, 1080);
        var background = new Bitmap(1920, 1080);
        using (var graphics = Graphics.FromImage(background))
            graphics.Clear(Color.SteelBlue);
        typeof(BrowserForm).GetField("backgroundImage", FLAGS)!.SetValue(form, background);
        typeof(BrowserForm).GetMethod("ApplyAppearance", FLAGS)!.Invoke(form, null);
        Application.DoEvents();
        var reader = form.Reader;
        reader.Refresh();
        int hidden = 0, events = 0;
        reader.VScroll += (_, _) => { events++; if (!IsWindowVisible(reader.Handle)) hidden++; };
        var timings = new List<double>();
        for (int i = 0; i < 36; i++)
        {
            var clock = Stopwatch.StartNew();
            SendMessage(reader.Handle, 0x0115, (IntPtr)1, IntPtr.Zero);
            reader.Update();
            timings.Add(clock.Elapsed.TotalMilliseconds);
        }
        timings.Sort();
        Console.WriteLine($"SCROLL PIPELINE: events={events}, hidden={hidden}, p50={timings[18]:F2}ms, p95={timings[34]:F2}ms, max={timings[^1]:F2}ms, glyphs={reader.GlyphRasterCount}, pixels={reader.GlyphRasterPixels}");
        if (events < 30)
            throw new Exception("Fixture did not exercise native scrolling");
        if (hidden != 0)
            throw new Exception("Native text HWND becomes hidden during scroll notifications, exposing the video-only ancestor");
        Console.WriteLine("PASS text HWND remains visible throughout native scrolling");
        var point = reader.FrameSurface.PointToScreen(new Point(20, 20));
        var packed = (IntPtr)((point.Y << 16) | (point.X & 0xffff));
        if (reader.FrameSurface == reader || SendMessage(reader.FrameSurface.Handle, 0x0084, IntPtr.Zero, packed) != (IntPtr)(-1))
            throw new Exception("Presentation surface must pass native mouse targeting to RichEdit");
        Console.WriteLine("PASS presentation surface passes mouse targeting to the native document");
        VerifyBurst(reader);
        VerifyCache(reader);
        form.Close();
        Console.WriteLine("RESULT 18 scroll pipeline checks passed");
    }
    private static void VerifyBurst(LinkReader reader)
    {
        reader.Refresh();
        int rasters = reader.GlyphRasterCount, frames = reader.BufferedFrameCount;
        for (int i = 0; i < 12; i++)
            SendMessage(reader.Handle, 0x0115, (IntPtr)1, IntPtr.Zero);
        if (reader.GlyphRasterCount != rasters || reader.BufferedFrameCount != frames)
            throw new Exception("Queued scrolling performs synchronous intermediate paints");
        reader.Update();
        if (reader.GlyphRasterCount != rasters + 1 || reader.BufferedFrameCount != frames + 1)
            throw new Exception("Queued scrolling did not coalesce into one completed frame");
        Console.WriteLine("PASS twelve queued native scrolls present one complete frame");
    }
    private static void VerifyCache(LinkReader reader)
    {
        foreach (float zoom in new[] { .75f, 1f, 1.5f })
        {
            reader.ZoomFactor = zoom;
            reader.ScrollToLine(0);
            reader.InvalidateGlyphs();
            reader.Update();
            foreach (int direction in new[] { 1, 1, 0, 3, 2 })
            {
                long rasterPixels = reader.GlyphRasterPixels;
                SendMessage(reader.Handle, 0x0115, (IntPtr)direction, IntPtr.Zero);
                reader.Update();
                long changedPixels = reader.GlyphRasterPixels - rasterPixels;
                if (direction is 0 or 1 && changedPixels >= (long)reader.Width * reader.Height / 4)
                    throw new Exception("A line scroll rerasterized the whole viewport");
                int[] retained = Snapshot(reader);
                reader.InvalidateGlyphs();
                reader.Update();
                int[] full = Snapshot(reader);
                int difference = retained.Where((pixel, i) => pixel != full[i]).Count();
                if (difference != 0)
                    throw new Exception($"Cached scroll differs from fresh native text: zoom={zoom}, direction={direction}, pixels={difference}; first=" + string.Join(";", retained.Select((p, i) => (p, i)).Where(x => x.p != full[x.i]).Take(12).Select(x => $"{x.i % reader.ClientSize.Width},{x.i / reader.ClientSize.Width}:{x.p:X8}->{full[x.i]:X8}")));
                Console.WriteLine($"PASS cached scroll equals full native text at zoom {zoom}, direction {direction}; raster pixels={changedPixels}");
            }
        }
    }
    private static int[] Snapshot(LinkReader reader)
    {
        using var bitmap = new Bitmap(reader.ClientSize.Width, reader.ClientSize.Height);
        reader.DrawToBitmap(bitmap, reader.ClientRectangle);
        var pixels = new int[bitmap.Width * bitmap.Height];
        var locked = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            Marshal.Copy(locked.Scan0, pixels, 0, pixels.Length);
        }
        finally { bitmap.UnlockBits(locked); }
        return pixels;
    }

}
