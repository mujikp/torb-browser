using System.Reflection;
using System.Runtime.InteropServices;
using TORB;
internal static class NativeInteraction
{
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr handle, uint msg, IntPtr wp, IntPtr lp);
    static int passed;
    static readonly BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Check(bool ok, string name)
    {
        if (!ok)
            throw new Exception(name);
        passed++;
        Console.WriteLine("PASS " + name);
    }
    static void MessageAt(RichTextBox r, uint msg, Point p, int flags = 0) => SendMessage(r.Handle, msg, (IntPtr)flags, (IntPtr)((p.Y << 16) | (p.X & 0xffff)));
    static void ClickAt(RichTextBox r, Point p)
    {
        MessageAt(r, 0x200, p);
        MessageAt(r, 0x201, p, 1);
        MessageAt(r, 0x202, p);
    }
    internal static void Run(bool pixels = false, bool mixed = false)
    {
        FeatureTests.Run(childMode: mixed ? "--native-mixed-child" : pixels ? "--native-pixels-child" : "--native-mouse-child");
    }
    internal static void RunChild(bool pixels = false, bool mixed = false)
    {
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Exception? failure = null;
        using var host = new Form { ShowInTaskbar = false, WindowState = FormWindowState.Minimized };
        host.Shown += (_, _) => host.BeginInvoke(() =>
        {
            try
            {
                if (mixed)
                    RunMixedNative();
                else if (pixels)
                    RunPixelsOnPrivateDesktop();
                else
                    RunOnPrivateDesktop();
            }
            catch (Exception error) { failure = error; }
            finally { foreach (var form in Application.OpenForms.Cast<Form>().Where(form => form != host).ToArray()) form.Close(); host.Close(); }
        });
        Application.Run(host);
        if (failure != null)
            throw failure;
    }
    static string Html => "DuckDuckGo<table><tr><td>1.</td><td><a href='https://www.yahoo.com/'>Yahoo</a></td></tr><tr><td></td><td>Description</td></tr><tr><td>2.</td><td><a href='https://mail.yahoo.com/'>Yahoo Mail</a></td></tr></table>";
    static void Fixture(Form form, RichTextBox reader)
    {
        var type = form.GetType();
        type.GetField("page", flags)!.SetValue(form, PageParser.Parse(Html, "https://lite.duckduckgo.com/lite/"));
        type.GetMethod("Render", flags)!.Invoke(form, null);
        Application.DoEvents();
    }
    static void RunOnPrivateDesktop()
    {
        int baselineCalls = 0;
        {
            using var old = new BaselineVersion.BrowserForm();
            old.Show();
            Application.DoEvents();
            var reader = (RichTextBox)old.GetType().GetField("reader", flags)!.GetValue(old)!;
            old.NavigationReached += _ => baselineCalls++;
            Fixture(old, reader);
            var oldRender = (RtfPage)old.GetType().GetField("rendered", flags)!.GetValue(old)!;
            var last = oldRender.Links[^1];
            var lastPoint = reader.GetPositionFromCharIndex(last.Start);
            var below = new Point(lastPoint.X, lastPoint.Y + 35);
            Console.WriteLine("BASELINE blank-below hit: " + old.GetType().GetMethod("LinkAt", flags)!.Invoke(old, [below]));
            int at = reader.Text.IndexOf("Yahoo", StringComparison.Ordinal);
            var p = reader.GetPositionFromCharIndex(at + 2);
            p.Offset(2, 8);
            ClickAt(reader, p);
            Console.WriteLine($"BASELINE native center clicks delivered to Navigate: {baselineCalls}; native selected length: {reader.SelectionLength}");
            Console.WriteLine("BASELINE retained only until isolated test process exits");
        }
        foreach (float zoom in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            Console.WriteLine("NATIVE zoom " + zoom);
            int calls = 0;
            string? destination = null;
            using var form = new BrowserForm((uri, ct, vp) => { calls++; destination = uri.AbsoluteUri; return Task.FromResult(PageParser.Parse("<title>Opened</title>ok", uri.AbsoluteUri)); }, Path.Combine(Path.GetTempPath(), "TORB-unused-" + Guid.NewGuid() + ".json")) { ClientSize = new Size(900, 700) };
            form.Show();
            Application.DoEvents();
            var reader = form.Reader;
            foreach (string position in new[] { "center", "left", "right", "top-padding", "bottom-padding", "number", "description", "blank-below" })
            {
                Console.WriteLine("NATIVE position " + position);
                Fixture(form, reader);
                reader.ZoomFactor = zoom;
                int at = reader.Text.IndexOf("Yahoo", StringComparison.Ordinal);
                var rendered = (RtfPage)typeof(BrowserForm).GetField("rendered", flags)!.GetValue(form)!;
                var link = rendered.Links[0];
                var b = reader.SegmentBounds(link, reader.GetLineFromCharIndex(at));
                var p = position switch
                {
                    "left" => new Point(b.Left, b.Top + b.Height / 2),
                    "right" => new Point(b.Right - 1, b.Top + b.Height / 2),
                    "top-padding" => new Point(b.Left + b.Width / 2, b.Top - 2),
                    "bottom-padding" => new Point(b.Left + b.Width / 2, b.Bottom + 2),
                    "number" => reader.GetPositionFromCharIndex(reader.Text.IndexOf("1.", StringComparison.Ordinal)),
                    "description" => reader.GetPositionFromCharIndex(reader.Text.IndexOf("Description", StringComparison.Ordinal)),
                    "blank-below" => new Point(30, reader.ClientSize.Height - 20),
                    _ => new Point(b.Left + b.Width / 2, b.Top + b.Height / 2)
                };
                var expected = reader.HitTestLink(p)?.Url;
                if (position == "center")
                {
                    var screen = reader.PointToScreen(p);
                    var pointer = Control.MousePosition;
                    form.Location = new Point(form.Left + pointer.X - screen.X, form.Top + pointer.Y - screen.Y);
                    MessageAt(reader, 0x200, p);
                    SendMessage(reader.Handle, 0x20, reader.Handle, (IntPtr)((0x200 << 16) | 1));
                    Check(Cursor.Current?.Handle == Cursors.Hand.Handle, "native WM_SETCURSOR uses the same link hit geometry");
                }
                Check((reader.CursorAt(p) == Cursors.Hand) == (expected != null), "cursor mapping matches native click target");
                int before = calls;
                ClickAt(reader, p);
                Check(calls == before + (expected == null ? 0 : 1) && (expected == null || destination == expected), $"native down/up {position} at zoom {zoom}: exact hit/navigation agreement");
                if (position is "center" or "left" or "right")
                    Check(expected == link.Url, "native letter position actually targets Yahoo");
                if (position is "number" or "description" or "blank-below")
                    Check(expected == null, "native nonlink point does not fire");
            }
            // All forms belong to this private test process only.
        }
        NativeScroll();
        Console.WriteLine($"RESULT {passed} native mouse checks passed on private non-input desktop; no Tor or real network");


    }
    static void NativeScroll()
    {
        int calls = 0;
        string? destination = null;
        using var form = new BrowserForm((uri, ct, vp) => { calls++; destination = uri.AbsoluteUri; return Task.FromResult(PageParser.Parse("Opened", uri.AbsoluteUri)); }, Path.Combine(Path.GetTempPath(), "TORB-unused-" + Guid.NewGuid() + ".json")) { ClientSize = new Size(800, 540) };
        form.Show();
        Application.DoEvents();
        var reader = form.Reader;
        foreach (float zoom in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            var page = PageParser.Parse(string.Concat(Enumerable.Range(1, 60).Select(i => $"<p>{i}. <a href='https://example.com/{i}'>Long result {i} title with enough words to wrap at large zoom</a></p><p>Description</p>")), "https://lite.duckduckgo.com/lite/");
            typeof(BrowserForm).GetField("page", flags)!.SetValue(form, page);
            typeof(BrowserForm).GetMethod("Render", flags)!.Invoke(form, null);
            reader.ZoomFactor = zoom;
            var links = ((RtfPage)typeof(BrowserForm).GetField("rendered", flags)!.GetValue(form)!).Links;
            var link = links[40];
            reader.Select(link.Start, 0);
            reader.ScrollToCaret();
            var bounds = reader.SegmentBounds(link, reader.GetLineFromCharIndex(link.Start));
            var point = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
            Check(bounds.Top >= 0 && bounds.Top < reader.ClientSize.Height, "native test target is actually visible after scroll");
            int before = calls;
            ClickAt(reader, point);
            Check(calls == before + 1 && destination == link.Url, $"native scroll/zoom {zoom} click reaches expected navigation once");
        }
    }

    static void RunPixelsOnPrivateDesktop()
    {
        var output = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Verification"));
        Directory.CreateDirectory(output);
        foreach (float zoom in new[] { 1f, 1.25f, 1.5f, 2f })
        foreach (decimal lineHeight in new[] { 1.2m, 2m, 3m, 4m })
        {
            int clicks = 0;
            string? destination = null;
            using var form = new BrowserForm((uri, ct, vp) => { clicks++; destination = uri.AbsoluteUri; return Task.FromResult(PageParser.Parse("opened", uri.AbsoluteUri)); }, Path.Combine(Path.GetTempPath(), "TORB-unused-" + Guid.NewGuid() + ".json")) { ClientSize = new Size(900, 900) };
            form.Show();
            Application.DoEvents();
            var reader = form.Reader;
            Fixture(form, reader);
            var style = (ReadingStyle)typeof(BrowserForm).GetField("style", flags)!.GetValue(form)!;
            style.LinkColor = Color.Blue;
            style.TextColor = Color.Lime;
            style.LineHeight = lineHeight;
            typeof(BrowserForm).GetMethod("Render", flags)!.Invoke(form, null);
            reader.ZoomFactor = zoom;
            Application.DoEvents();
            using var bitmap = new Bitmap(reader.ClientSize.Width, reader.ClientSize.Height);
            reader.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            var rows = new SortedDictionary<int, List<Point>>();
            for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
            {
                var c = bitmap.GetPixel(x, y);
                if (c.B > 200 && c.G < 100 && c.R < 100)
                {
                    if (!rows.ContainsKey(y))
                        rows[y] = [];
                    rows[y].Add(new Point(x, y));
                }
            }
            var groups = new List<List<Point>>();
            int previous = -10;
            foreach (var row in rows)
            {
                if (row.Key > previous + (int)Math.Ceiling(5 * zoom))
                    groups.Add([]);
                groups[^1].AddRange(row.Value);
                previous = row.Key;
            }
            var links = ((RtfPage)typeof(BrowserForm).GetField("rendered", flags)!.GetValue(form)!).Links;
            Check(groups.Count == links.Count, "raster identifies exactly the expected link lines");
            Console.WriteLine($"PIXELS zoom={zoom} lineHeight={lineHeight} dpi={reader.DeviceDpi} blueGroups={groups.Count}");
            for (int i = 0; i < Math.Min(groups.Count, links.Count); i++)
            {
                if (i > 0)
                {
                    Fixture(form, reader);
                    reader.ZoomFactor = 1f;
                    reader.ZoomFactor = zoom;
                }
                var pixels = groups[i];
                var ink = Rectangle.FromLTRB(pixels.Min(p => p.X), pixels.Min(p => p.Y), pixels.Max(p => p.X) + 1, pixels.Max(p => p.Y) + 1);
                var link = links[i];
                var bounds = reader.SegmentBounds(link, reader.GetLineFromCharIndex(link.Start));
                int misses = pixels.Count(p => reader.HitTestLink(p)?.Url != link.Url);
                Console.WriteLine($"INK {i} raster={ink} predicted={bounds} misses={misses}/{pixels.Count}");
                Check(misses == 0, $"actual glyph pixels covered at zoom {zoom}, line spacing {lineHeight}");
                int before = clicks;
                ClickAt(reader, pixels[pixels.Count / 2]);
                Check(clicks == before + 1 && destination == link.Url, "native click on actual drawn glyph reaches its destination exactly once");
                using var g = Graphics.FromImage(bitmap);
                using var pen = new Pen(Color.Red);
                g.DrawRectangle(pen, bounds);
            }
            bitmap.Save(Path.Combine(output, $"pixel-geometry-{zoom}-{lineHeight}.png"));
        }
        Console.WriteLine($"RESULT {passed} raster/native-click checks passed");
    }

    static void RunMixedNative()
    {
        const string target = "https://news.yahoo.co.jp/pickup/6606322";
        foreach (string family in new[] { "Times New Roman", "Yu Gothic UI" })
        foreach (float zoom in new[] { 1f, 1.5f, 2f })
        foreach (decimal spacing in new[] { 1.2m, 2m, 3m })
        foreach (bool inline in new[] { false, true })
        {
            int calls = 0;
            string? destination = null;
            using var form = new BrowserForm((uri, ct, vp) => { calls++; destination = uri.AbsoluteUri; return Task.FromResult(PageParser.Parse("opened", uri.AbsoluteUri)); }, Path.Combine(Path.GetTempPath(), "TORB-unused-" + Guid.NewGuid() + ".json")) { ClientSize = new Size(900, 950) };
            form.Show();
            Application.DoEvents();
            var reader = form.Reader;
            var page = PageParser.Parse("<p>12/15(火) 15:43 更新</p><ul><li><h2><a href='" + target + "'>海外同性婚の有効判断 市即時抗告</a></h2></li><li>別の行の本文と箇条書き</li></ul>", "https://news.yahoo.co.jp/");
            if (inline)
            {
                SiteTypography T(decimal size, Color color) => new(family, size, 0, spacing, color, Color.White, false);
                page = new TextPage("https://news.yahoo.co.jp/", "mixed", new TextSpan[] { new("\n", Site: T(30, Color.Lime)), new("大きな本文 ", Site: T(30, Color.Lime)), new("海外同性婚の有効判断 市即時抗告", Bold: true, Link: target, Site: T(18, Color.Blue)), new(" 小さい補足\n", Site: T(9, Color.Lime)) });
            }
            typeof(BrowserForm).GetField("page", flags)!.SetValue(form, page);
            var style = (ReadingStyle)typeof(BrowserForm).GetField("style", flags)!.GetValue(form)!;
            style.FontFamily = family;
            style.LinkColor = Color.Blue;
            style.TextColor = Color.Lime;
            style.LineHeight = spacing;
            for (int h = 0; h < 6; h++)
                style.HeadingColors[h] = Color.Lime;
            typeof(BrowserForm).GetMethod("Render", flags)!.Invoke(form, null);
            reader.ZoomFactor = 1f;
            reader.ZoomFactor = zoom;
            using var bitmap = new Bitmap(reader.ClientSize.Width, reader.ClientSize.Height);
            reader.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            var pixels = new List<Point>();
            for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
            {
                var c = bitmap.GetPixel(x, y);
                if (c.B > 170 && c.B > c.G + 40 && c.B > c.R + 60 && c.G < 200 && c.R < 180)
                    pixels.Add(new Point(x, y));
            }
            Check(pixels.Count > 0, $"actual Japanese link is drawn: {family} zoom={zoom} spacing={spacing} inline={inline}");
            int misses = pixels.Count(p => reader.HitTestLink(p)?.Url != target);
            Check(misses == 0, $"native engine covers all {pixels.Count} Japanese glyph pixels (misses={misses})");
            var click = pixels[pixels.Count / 2];
            ClickAt(reader, click);
            Check(calls == 1 && destination == target, "native click on Japanese headline reaches exact destination once");
            if (family == "Times New Roman" && zoom == 1 && spacing == 2 && !inline)
            {
                var output = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Verification"));
                bitmap.Save(Path.Combine(output, "native-japanese-headline.png"));
            }
        }
        Console.WriteLine($"RESULT {passed} Japanese/mixed-font raster and native click checks passed");
    }

}
