using System.Reflection;
using TORB;
internal static class Interaction
{
    static int passed;
    static readonly BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Check(bool ok, string name)
    {
        if (!ok)
            throw new Exception(name);
        passed++;
        Console.WriteLine("PASS " + name);
    }
    static void Pointer(LinkReader reader, string method, Point point, MouseButtons button = MouseButtons.Left, int clicks = 1)
    {
        typeof(LinkReader).GetMethod(method, flags)!.Invoke(reader, [new MouseEventArgs(button, clicks, point.X, point.Y, 0)]);
    }
    static void Click(LinkReader reader, Point p)
    {
        Pointer(reader, "OnMouseDown", p);
        Check(reader.PressedLink != null, "link shows pressed state before release");
        Pointer(reader, "OnMouseUp", p);
    }
    static void Pump(Task task)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && watch.ElapsedMilliseconds < 5000)
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }
        if (!task.IsCompleted)
            throw new Exception("Async test timed out");
        task.GetAwaiter().GetResult();
    }
    static RtfPage Fixture(BrowserForm form, string html)
    {
        var page = PageParser.Parse(html, "https://lite.duckduckgo.com/lite/");
        typeof(BrowserForm).GetField("page", flags)!.SetValue(form, page);
        typeof(BrowserForm).GetMethod("Render", flags)!.Invoke(form, null);
        return (RtfPage)typeof(BrowserForm).GetField("rendered", flags)!.GetValue(form)!;
    }
    static void Layout(BrowserForm f)
    {
        f.CreateControl();
        f.PerformLayout();
        _ = f.Reader.Handle;
    }
    static Point Center(Rectangle r) => new(r.Left + r.Width / 2, r.Top + r.Height / 2);
    static string Html => "<title>Results</title>DuckDuckGo<table><tr><td>1.</td><td><a href='https://www.yahoo.com/'>Yahoo</a></td></tr><tr><td></td><td>Description next to a result.</td></tr><tr><td>2.</td><td><a href='https://mail.yahoo.com/'>Yahoo Mail</a></td></tr></table><p><a href='https://one.example.com/'>One</a> <a href='https://two.example.com/'>Two</a></p>";
    internal static void Run()
    {
        Application.EnableVisualStyles();
        var temp = Path.Combine(Path.GetTempPath(), "TORB-candidate-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            foreach (float zoom in new[] { 1f, 1.25f, 1.5f, 2f })
            {
                int calls = 0;
                string? destination = null;
                using var form = new BrowserForm((uri, ct, vp) => { calls++; destination = uri.AbsoluteUri; return Task.FromResult(PageParser.Parse("<p>Opened</p>", uri.AbsoluteUri)); }, Path.Combine(temp, "bookmarks.json")) { ClientSize = new Size(900, 700) };
                Layout(form);
                var rendered = Fixture(form, Html);
                var reader = form.Reader;
                reader.ZoomFactor = zoom;
                foreach (var link in rendered.Links)
                {
                    int line = reader.GetLineFromCharIndex(link.Start);
                    var bounds = reader.SegmentBounds(link, line);
                    Console.WriteLine($"GEOMETRY zoom={zoom} '{reader.Text.Substring(link.Start, link.Length)}' {bounds}");
                    foreach (var p in new[] { Center(bounds), new Point(bounds.Left, bounds.Top + bounds.Height / 2), new Point(bounds.Right - 1, bounds.Top + bounds.Height / 2) })
                        Check(reader.HitTestLink(p) == link && reader.CursorAt(p) == Cursors.Hand, $"center/edges cursor and hit agree at {zoom}");
                    Check(reader.HitTestLink(new Point(bounds.Left + 1, bounds.Top - bounds.Height - 4))?.Url != link.Url, "upper neighbouring row does not fire this link");
                }
                var first = rendered.Links[0];
                var b = reader.SegmentBounds(first, reader.GetLineFromCharIndex(first.Start));
                var number = reader.GetPositionFromCharIndex(reader.Text.IndexOf("1.", StringComparison.Ordinal));
                Check(reader.HitTestLink(new Point(number.X + 2, number.Y + 5)) == null, "result number is not clickable");
                var description = reader.GetPositionFromCharIndex(reader.Text.IndexOf("Description", StringComparison.Ordinal));
                Check(reader.HitTestLink(new Point(description.X + 5, description.Y + 5)) == null, "neighbouring description is not clickable");
                Check(reader.HitTestLink(new Point(reader.ClientSize.Width - 20, b.Top + 4)) == null, "far right blank margin is not clickable");
                Check(reader.HitTestLink(new Point(5, reader.ClientSize.Height - 10)) == null, "below last line is not clickable (baseline regression)");
                var point = Center(b);
                reader.Select(description.X < 0 ? 0 : reader.Text.IndexOf("Description", StringComparison.Ordinal), 7);
                int before = calls;
                Click(reader, point);
                Check(calls == before + 1 && destination == first.Url, "real MouseDown/MouseUp callbacks reach navigation exactly once despite previous selection");
                Fixture(form, Html);
                reader.ZoomFactor = zoom;
                first = ((RtfPage)typeof(BrowserForm).GetField("rendered", flags)!.GetValue(form)!).Links[0];
                b = reader.SegmentBounds(first, reader.GetLineFromCharIndex(first.Start));
                point = Center(b);
                before = calls;
                Pointer(reader, "OnMouseDown", point);
                Pointer(reader, "OnMouseUp", new Point(point.X + 30, point.Y));
                Check(calls == before, "drag release does not navigate");
                var second = reader.HitTestLink(Center(reader.SegmentBounds(rendered.Links[1], reader.GetLineFromCharIndex(rendered.Links[1].Start))));
                Pointer(reader, "OnMouseDown", point);
                Pointer(reader, "OnMouseUp", Center(reader.SegmentBounds(second!, reader.GetLineFromCharIndex(second!.Start))));
                Check(calls == before, "release over another link does not navigate");
                Pointer(reader, "OnMouseDown", point, MouseButtons.Right);
                Pointer(reader, "OnMouseUp", point, MouseButtons.Right);
                Check(calls == before, "right click does not navigate");
                Check(reader.HandleLinkKey(Keys.Tab) && reader.KeyboardLink == first, "Tab focuses first link for visible focus outline");
                Check(reader.HandleLinkKey(Keys.Enter) && calls == before + 1 && destination == first.Url, "Enter uses the same navigation callback exactly once");
                Check(!form.Visible, "test form never shown on user desktop");
            }
            Offsets();
            TypographyAndNeighbours(temp);
            ScrollAndWrap(temp);
            Races(temp);
            Check(!File.Exists(Path.Combine(temp, "bookmarks.json")), "interaction tests do not create bookmarks/history");
            Console.WriteLine($"RESULT {passed} interaction checks passed; no UI shown, no Tor started, no external connections");
        }
        finally { Directory.Delete(temp, true); }
    }
    static void TypographyAndNeighbours(string temp)
    {
        int calls = 0;
        string? destination = null;
        using var form = new BrowserForm((uri, ct, vp) => { calls++; destination = uri.AbsoluteUri; return Task.FromResult(PageParser.Parse("Opened", uri.AbsoluteUri)); }, Path.Combine(temp, "bookmarks.json"));
        Layout(form);
        var rendered = Fixture(form, Html);
        var reader = form.Reader;
        var one = rendered.Links[^2];
        var two = rendered.Links[^1];
        var a = reader.SegmentBounds(one, reader.GetLineFromCharIndex(one.Start));
        var b = reader.SegmentBounds(two, reader.GetLineFromCharIndex(two.Start));
        Check(reader.HitTestLink(new Point((a.Right + b.Left) / 2, a.Top + a.Height / 2)) == null, "overlapping inline link padding never chooses an adjacent destination");
        var label = AllControls(form).OfType<Label>().Single(x => x.Text == "文字サイズ");
        var grid = (TableLayoutPanel)label.Parent!;
        var row = grid.GetPositionFromControl(label).Row;
        var size = (ComboBox)grid.GetControlFromPosition(1, row)!;
        size.Text = "24";
        rendered = (RtfPage)typeof(BrowserForm).GetField("rendered", flags)!.GetValue(form)!;
        var link = rendered.Links[0];
        Check(link.FontSize == 24, "actual settings TextChanged callback rerenders link metrics");
        var bounds = reader.SegmentBounds(link, reader.GetLineFromCharIndex(link.Start));
        var point = Center(bounds);
        Click(reader, point);
        Check(calls == 1 && destination == link.Url, "click after actual font-size callback reaches correct navigation once");
    }
    static void Offsets()
    {
        var page = PageParser.Parse("<pre>A&#13;B</pre><p>1. <a href='https://www.yahoo.com/'>Yahoo</a></p>", "https://example.com/");
        var old = LegacyRendering.ReadingRenderer.Render(page, new LegacyRendering.ReadingStyle());
        using var box = new RichTextBox { Rtf = old.Rtf, DetectUrls = false };
        int drawn = box.Text.IndexOf("Yahoo", StringComparison.Ordinal);
        Check(old.Links.Single().Start != drawn, "baseline reproduced: escaped CR was removed from drawing but counted in link offsets");
        Console.WriteLine($"BASELINE offset={old.Links.Single().Start} drawn={drawn}");
        var fixedPage = ReadingRenderer.Render(page, new ReadingStyle());
        box.Rtf = fixedPage.Rtf;
        Check(fixedPage.Links.Single().Start == box.Text.IndexOf("Yahoo", StringComparison.Ordinal), "rendered text and link offsets share normalization");
    }
    static void ScrollAndWrap(string temp)
    {
        using var form = new BrowserForm((uri, ct, vp) => Task.FromResult(PageParser.Parse("ok", uri.AbsoluteUri)), Path.Combine(temp, "bookmarks.json")) { ClientSize = new Size(800, 540) };
        Layout(form);
        string html = string.Concat(Enumerable.Range(1, 60).Select(i => $"<p>{i}. <a href='https://example.com/{i}'>Result {i} long link title which wraps across several words in a narrow viewport</a></p><p>Description {i}</p>"));
        var rendered = Fixture(form, html);
        var reader = form.Reader;
        reader.ZoomFactor = 2;
        var target = rendered.Links[40];
        reader.Select(target.Start, 0);
        reader.ScrollToCaret();
        int line = reader.GetLineFromCharIndex(target.Start);
        var bounds = reader.SegmentBounds(target, line);
        Check(bounds.Top >= 0 && bounds.Top < reader.ClientSize.Height, "target actually scrolled into viewport");
        Check(reader.HitTestLink(Center(bounds)) == target && reader.CursorAt(Center(bounds)) == Cursors.Hand, "scroll/zoom use current native character coordinates");
        var next = reader.SegmentBounds(target, line + 1);
        Check(!next.IsEmpty && reader.HitTestLink(Center(next)) == target, "wrapped continuation has the same destination");
        form.ClientSize = new Size(1000, 620);
        form.PerformLayout();
        reader.ZoomFactor = 1.25f;
        reader.Select(target.Start, 0);
        reader.ScrollToCaret();
        bounds = reader.SegmentBounds(target, reader.GetLineFromCharIndex(target.Start));
        Check(reader.HitTestLink(Center(bounds)) == target, "resize and zoom change invalidate geometry naturally");
    }
    static IEnumerable<Control> AllControls(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var nested in AllControls(child))
                yield return nested;
        }
    }
    static void Races(string temp)
    {
        var pending = new Dictionary<string, TaskCompletionSource<TextPage>>();
        using var form = new BrowserForm((uri, ct, vp) => { var tcs = new TaskCompletionSource<TextPage>(); pending[uri.AbsolutePath] = tcs; return tcs.Task; }, Path.Combine(temp, "bookmarks.json"));
        Layout(form);
        var a = form.NavigateForTest("https://example.com/a");
        Check(form.IsLoading && form.FeedbackText.Contains("読み込み中"), "busy feedback is immediate before transport returns");
        var b = form.NavigateForTest("https://example.com/b");
        pending["/b"].SetResult(PageParser.Parse("<title>B</title><p>Newest</p>", "https://example.com/b"));
        Pump(b);
        string state = form.FeedbackText;
        pending["/a"].SetResult(PageParser.Parse("<title>A</title><p>Stale</p>", "https://example.com/a"));
        Pump(a);
        var address = (TextBox)typeof(BrowserForm).GetField("address", flags)!.GetValue(form)!;
        var history = (List<string>)typeof(BrowserForm).GetField("history", flags)!.GetValue(form)!;
        Check(address.Text == "https://example.com/b" && history.SequenceEqual(new[] { "https://example.com/b" }), "late old result cannot overwrite address or history");
        Check(form.Reader.Text.Contains("Newest") && form.Text.Contains("B") && form.FeedbackText == state && !form.IsLoading, "late old success cannot overwrite page/title/status/loading state");
        var old = form.NavigateForTest("https://example.com/oldfail");
        var current = form.NavigateForTest("https://example.com/current");
        pending["/oldfail"].SetException(new IOException("old failure"));
        Pump(old);
        Check(form.IsLoading && form.FeedbackText.Contains("読み込み中"), "old failure cannot end newer loading state");
        pending["/current"].SetResult(PageParser.Parse("Current", "https://example.com/current"));
        Pump(current);
        var clearPending = form.NavigateForTest("https://example.com/clear");
        var clear = AllControls(form).OfType<Button>().Single(c => c.Text == "閲覧内容を消去");
        typeof(Button).GetMethod("OnClick", flags)!.Invoke(clear, [EventArgs.Empty]);
        pending["/clear"].SetResult(PageParser.Parse("Should not return", "https://example.com/clear"));
        Pump(clearPending);
        Check(form.Reader.TextLength == 0 && address.TextLength == 0 && history.Count == 0 && form.FeedbackText.Contains("消去完了"), "clear callback invalidates in-flight result, address, history and feedback");
        var stopped = form.NavigateForTest("https://example.com/stop");
        form.Reader.HandleLinkKey(Keys.Escape);
        state = form.FeedbackText;
        pending["/stop"].SetResult(PageParser.Parse("Late", "https://example.com/stop"));
        Pump(stopped);
        Check(!form.IsLoading && form.FeedbackText == state && state.Contains("中止") && !form.Reader.Text.Contains("Late"), "Escape stops immediately and late result cannot overwrite stop feedback");
        var failed = form.NavigateForTest("https://example.com/fail");
        pending["/fail"].SetException(new IOException("simulated"));
        Pump(failed);
        Check(!form.IsLoading && form.FeedbackText.Contains("読み込み失敗"), "failure feedback is explicit and clears busy state");
        var timeout = form.NavigateForTest("https://example.com/timeout");
        pending["/timeout"].SetException(new OperationCanceledException());
        Pump(timeout);
        Check(form.FeedbackText.Contains("時間切れ") && !form.IsLoading, "transport deadline is reported as timeout rather than user stop");
    }
}
