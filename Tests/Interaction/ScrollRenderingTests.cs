using TORB;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;

internal static class ScrollRenderingTests
{
    private const uint WM_MOUSEWHEEL = 0x020a, WM_VSCROLL = 0x0115, WM_KEYDOWN = 0x0100, EM_LINESCROLL = 0x00b6;
    private static readonly BindingFlags FLAGS = BindingFlags.NonPublic | BindingFlags.Instance;
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wparam, IntPtr lparam);
    [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] state);
    private static int passed;
    private static object? Field(object target, string name) => target.GetType().GetField(name, FLAGS)!.GetValue(target);
    private static object? Call(object target, string name, params object?[] arguments) => target.GetType().GetMethod(name, FLAGS)!.Invoke(target, arguments);
    private static void Check(bool isValid, string description)
    {
        if (!isValid)
            throw new Exception(description);
        Console.WriteLine("PASS " + description);
        passed++;
    }
    internal static void Run()
    {
        Application.EnableVisualStyles();
        string directory = Path.Combine(Path.GetTempPath(), "TORB-scroll-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        Exception? failure = null;
        try
        {
            using var host = new Form { ShowInTaskbar = false, WindowState = FormWindowState.Minimized };
            host.Shown += (_, _) => host.BeginInvoke(() =>
            {
                try
                {
                    Execute(directory);
                }
                catch (Exception error) { failure = error; }
                finally { host.Close(); }
            });
            Application.Run(host);
            if (failure != null)
                throw failure;
            Console.WriteLine($"RESULT {passed} native scroll/composite checks passed on private non-input desktop");
        }
        finally { Directory.Delete(directory, true); }
    }
    private static void Execute(string directory)
    {
        string html = "<title>Scroll fixture</title>" + string.Concat(Enumerable.Range(0, 120).Select(index => $"<p><a href='/article/{index}'>Line {index:D3} 日本語の本文をスクロール</a></p>"));
        int requests = 0;
        using var form = new BrowserForm((uri, token, viewport) => { requests++; return Task.FromResult(PageParser.Parse(html, uri.AbsoluteUri)); }, Path.Combine(directory, "bookmarks.json")) { ClientSize = new Size(900, 700) };
        form.Show();
        var navigation = form.NavigateForTest("https://example.com/scroll");
        while (!navigation.IsCompleted)
            Application.DoEvents();
        navigation.GetAwaiter().GetResult();
        var appearance = (AppearanceStore)Field(form, "appearance")!;
        using (var wallpaper = new Bitmap(160, 120))
        {
            using (var graphics = Graphics.FromImage(wallpaper))
            {
                graphics.Clear(Color.FromArgb(32, 90, 150));
                using var stripe = new SolidBrush(Color.FromArgb(70, 120, 40));
                for (int y = 0; y < wallpaper.Height; y += 24)
                    graphics.FillRectangle(stripe, 0, y, wallpaper.Width, 8);
            }
            using var data = new MemoryStream();
            wallpaper.Save(data, ImageFormat.Png);
            appearance.ImportPng(data.ToArray());
        }
        Call(form, "ReloadBackground");
        Call(form, "ApplyAppearance");
        Application.DoEvents();
        SetKeyboardState(new byte[256]);
        form.Activate();
        form.Reader.Focus();
        form.Reader.Refresh();
        var reader = form.Reader;
        var paintProbe = new ReaderPaintProbe(reader);
        var beforeParentPaint = paintProbe.ReadClient(reader);
        reader.Parent!.Invalidate(true);
        reader.Parent.Update();
        var afterParentPaint = paintProbe.ReadClient(reader);
        int parentDifferences = beforeParentPaint.Where((pixel, index) => index % reader.ClientSize.Width > 4 && pixel != afterParentPaint[index]).Count();
        Console.WriteLine("ANCESTOR REPAINT differing pixels=" + parentDifferences);
        Check(parentDifferences < 10, "ancestor background repaint cannot expose a frame without the text layer");
        reader.Refresh();
        string rtf = reader.Rtf!;
        object background = Field(form, "backgroundImage")!;
        // The source file remains unavailable throughout scrolling: painting must use decoded memory.
        using var lockedBackground = new FileStream(appearance.BackgroundPath!, FileMode.Open, FileAccess.Read, FileShare.None);
        foreach (float zoom in new[] { 1f, 1.5f })
        {
            reader.ZoomFactor = zoom;
            reader.ScrollToLine(0);
            reader.Refresh();
            foreach (var operation in new (string Name, uint Message, IntPtr WParam, IntPtr LParam)[]
            {
                ("scrollbar line down", WM_VSCROLL, (IntPtr)1, IntPtr.Zero),

                ("scrollbar page down", WM_VSCROLL, (IntPtr)3, IntPtr.Zero),

                ("programmatic line scroll", EM_LINESCROLL, IntPtr.Zero, (IntPtr)3)
            })
            {
                var stablePixels = paintProbe.ReadBackground(reader);
                Check(stablePixels.All(pixel => pixel != uint.MaxValue), operation.Name + " samples a readable visible presentation surface");
                var transientPixels = new List<uint[]>();
                EventHandler observe = (_, _) => transientPixels.Add(paintProbe.ReadBackground(reader));
                reader.VScroll += observe;
                paintProbe.Regions.Clear();
                int first = reader.FirstVisibleLine, frames = reader.BufferedFrameCount, glyphs = reader.GlyphRasterCount;
                var pointer = reader.PointToScreen(new Point(reader.Width / 2, reader.Height / 2));
                var screenPoint = (IntPtr)((pointer.Y << 16) | (pointer.X & 0xffff));
                SendMessage(reader.Handle, operation.Message, operation.WParam, operation.Message == WM_MOUSEWHEEL ? screenPoint : operation.LParam);
                reader.Update();
                reader.VScroll -= observe;
                Console.WriteLine("CLIENT PIXELS " + string.Join(",", stablePixels.Select(pixel => pixel.ToString("X8"))));
                foreach (var sample in transientPixels)
                    Console.WriteLine("SCROLL PIXELS " + string.Join(",", sample.Select(pixel => pixel.ToString("X8"))));
                Check(transientPixels.All(sample => sample.SequenceEqual(stablePixels)), operation.Name + " never exposes a shifted background during native scroll");
                Console.WriteLine("PAINT REGIONS " + string.Join(";", paintProbe.Regions));
                Console.WriteLine($"SCROLL {operation.Name}: first={first}->{reader.FirstVisibleLine}, frames={frames}->{reader.BufferedFrameCount}, lines={reader.Lines.Length}, size={reader.ClientSize}, length={reader.TextLength}, wheelLines={SystemInformation.MouseWheelScrollLines}, zoom={reader.ZoomFactor}, focus={reader.Focused}");
                Check(reader.FirstVisibleLine > first, operation.Name + " reaches native scrolling at zoom " + zoom);
                Check(paintProbe.Regions.Count > 0 && paintProbe.Regions.All(region => region.Contains(reader.ClientRectangle)), operation.Name + " presents the whole client rather than a scrolled strip");
                Check(reader.BufferedFrameCount == frames + 1, operation.Name + " presents one complete composite when queued painting runs at zoom " + zoom + $" (frames {frames} -> {reader.BufferedFrameCount})");
                Check(reader.Rtf == rtf && ReferenceEquals(background, Field(form, "backgroundImage")) && requests == 1, operation.Name + " does not reload background, RTF or page");
                var firstFrame = paintProbe.ReadClient(reader);
                Console.WriteLine($"GLYPH RASTERS {glyphs}->{reader.GlyphRasterCount}");
                reader.InvalidateGlyphs();
                reader.Refresh();
                var settledFrame = paintProbe.ReadClient(reader);
                int changed = firstFrame.Where((pixel, index) => index % reader.ClientSize.Width > 4 && index % reader.ClientSize.Width < reader.ClientSize.Width - 40 && pixel != settledFrame[index]).Count();
                Check(changed < 10, operation.Name + " first visible text frame matches final native viewport without a later correction; differing pixels=" + changed);
                ValidateBackground(form);
                ValidateVisibleLink(reader, (RtfPage)Field(form, "rendered")!);
            }
        }
        VerifyVideoScroll(form, appearance, paintProbe);
        form.Close();
    }
    private static void VerifyVideoScroll(BrowserForm form, AppearanceStore appearance, ReaderPaintProbe probe)
    {
        string video = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Tests/Fixtures/scroll-motion.mp4"));
        appearance.Save(appearance.Current with
        {
            BackgroundFile = null,
            VideoFile = video
        });
        Call(form, "ReloadBackground");
        Call(form, "ApplyAppearance");
        form.ClientSize = new Size(1920, 1080);
        var player = (WindowsVideoPlaylist)Field(form, "videoPlayer")!;
        int frames = 0;
        Action<Bitmap> observe = _ => frames++;
        player.Frame += observe;
        try
        {
            var clock = Stopwatch.StartNew();
            while (frames < 3 && clock.ElapsedMilliseconds < 10000)
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
            Check(frames >= 3, "actual Windows codec produces background motion frames at full HD");
            form.Reader.ScrollToLine(0);
            form.Reader.Refresh();
            var active = Field(player, "player");
            string rtf = form.Reader.Rtf!;
            int initialFrames = frames;
            for (int iteration = 0; iteration < 24; iteration++)
            {
                SendMessage(form.Reader.Handle, WM_VSCROLL, (IntPtr)1, IntPtr.Zero);
                var until = Stopwatch.StartNew();
                int before = frames;
                while (frames == before && until.ElapsedMilliseconds < 500)
                {
                    Application.DoEvents();
                    Thread.Sleep(3);
                }
                form.Reader.Update();
                ValidateVideoText(form.Reader, probe);
            }
            Console.WriteLine($"VIDEO stress frames={initialFrames}->{frames}; samePlayer={ReferenceEquals(active, Field(player, "player"))}; elapsed={clock.Elapsed.TotalSeconds:F1}s");
            Check(frames >= initialFrames + 16, "real video frames continue while scrolling");
            Check(ReferenceEquals(active, Field(player, "player")), "scrolling keeps the same active video player without reopening its source");
            Check(form.Reader.Rtf == rtf, "video and scroll stress never stream the RTF again");
        }
        finally { player.Frame -= observe; }
    }
    private static void ValidateVideoText(LinkReader reader, ReaderPaintProbe probe)
    {
        var glyph = (Bitmap?)Field(reader, "glyphLayer");
        if (glyph == null)
            throw new Exception("Text layer missing during video scroll");
        int[] actual = probe.ReadClient(reader);
        int checkedPixels = 0, missing = 0;
        for (int y = 5; y < Math.Min(glyph.Height - 5, 300); y += 3)
            for (int x = 5; x < Math.Min(glyph.Width - 40, 700); x += 3)
            {
                var expected = glyph.GetPixel(x, y);
                if (expected.A != 255)
                    continue;
                int drawn = actual[y * reader.ClientSize.Width + x];
                if ((drawn & 0x00ffffff) != (expected.ToArgb() & 0x00ffffff))
                    missing++;
                checkedPixels++;
            }
        Check(checkedPixels >= 50 && missing == 0, $"video scroll preserves opaque text pixels in the presented frame ({checkedPixels} sampled, {missing} missing)");
    }
    private static void ValidateBackground(BrowserForm form)
    {
        using var actual = new Bitmap(form.Reader.Width, form.Reader.Height);
        using var expected = new Bitmap(actual.Width, actual.Height);
        form.Reader.DrawToBitmap(actual, form.Reader.ClientRectangle);
        using (var graphics = Graphics.FromImage(expected))
            form.DrawBackdrop(graphics, form.Reader.ClientRectangle, form.Reader);
        Check(Enumerable.Range(1, 8).All(row => actual.GetPixel(actual.Width - 50, row * actual.Height / 10).ToArgb() == expected.GetPixel(expected.Width - 50, row * expected.Height / 10).ToArgb()), "scrolling keeps the fixed background at the same root coordinates");
    }
    private static void ValidateVisibleLink(LinkReader reader, RtfPage page)
    {
        var link = page.Links.First(range => { var point = reader.GetPositionFromCharIndex(range.Start); return point.Y >= 10 && point.Y < reader.Height - 60; });
        var rectangle = reader.SegmentBounds(link, reader.GetLineFromCharIndex(link.Start));
        var center = new Point(rectangle.Left + rectangle.Width / 2, rectangle.Top + rectangle.Height / 2);
        Check(reader.HitTestLink(center)?.Url == link.Url && reader.CursorAt(center) == Cursors.Hand, "composited text retains native link hit geometry after scrolling");
    }
}
