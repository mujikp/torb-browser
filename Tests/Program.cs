using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Runtime.InteropServices;
using TORB;
using System.Diagnostics.Tracing;
using System.Collections.Concurrent;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Net.Security;

internal static class Program
{
    static int passed;
    static void Check(bool success, string name)
    {
        if (!success)
            throw new Exception(name);
        passed++;
        Console.WriteLine("PASS " + name);
    }
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Contains("--scroll-pipeline-child"))
        {
            RunVerification(ScrollPipelineTests.Run);
            return;
        }
        if (args.Contains("--scroll-pipeline"))
        {
            FeatureTests.Run(childMode: "--scroll-pipeline-child");
            return;
        }
        if (args.Contains("--page-execution-ui-child"))
        {
            RunVerification(PageExecutionUiTests.Run);
            return;
        }
        if (args.Contains("--page-execution-ui"))
        {
            FeatureTests.Run(childMode: "--page-execution-ui-child");
            return;
        }
        if (args.Contains("--page-execution"))
        {
            RunVerification(() => Task.Run(PageExecutionTests.Run).GetAwaiter().GetResult());
            return;
        }
        if (args.Contains("--scroll-rendering-child"))
        {
            RunVerification(ScrollRenderingTests.Run);
            return;
        }
        if (args.Contains("--scroll-rendering"))
        {
            FeatureTests.Run(childMode: "--scroll-rendering-child");
            return;
        }
        if (args.Contains("--native-mixed-child"))
        {
            RunVerification(() => NativeInteraction.RunChild(false, true));
            return;
        }
        if (args.Contains("--native-pixels-child"))
        {
            RunVerification(() => NativeInteraction.RunChild(true));
            return;
        }
        if (args.Contains("--native-mouse-child"))
        {
            RunVerification(() => NativeInteraction.RunChild());
            return;
        }
        if (args.Contains("--installer-ui-child"))
        {
            RunVerification(InstallerUiTests.Run);
            return;
        }
        if (args.Contains("--installer-ui"))
        {
            FeatureTests.Run(childMode: "--installer-ui-child");
            return;
        }
        if (args.Contains("--setup-close-child"))
        {
            RunVerification(SetupCloseTests.Run);
            return;
        }
        if (args.Contains("--setup-close"))
        {
            FeatureTests.Run(childMode: "--setup-close-child");
            return;
        }
        if (args.Contains("--update-ui-child"))
        {
            RunVerification(UpdateUiTests.Run);
            return;
        }
        if (args.Contains("--update-ui"))
        {
            FeatureTests.Run(childMode: "--update-ui-child");
            return;
        }
        if (args.Contains("--media-network"))
        {
            Task.Run(MediaNetworkTests.Run).GetAwaiter().GetResult();
            return;
        }
        if (args.Contains("--yahoo-review"))
        {
            YahooReviewTests.Run().GetAwaiter().GetResult();
            return;
        }
        if (args.Contains("--features-child"))
        {
            FeatureTests.RunChild(false);
            return;
        }
        if (args.Contains("--video-child"))
        {
            FeatureTests.RunChild(true);
            return;
        }
        if (args.Contains("--video"))
        {
            FeatureTests.Run(true);
            return;
        }
        if (args.Contains("--features"))
        {
            FeatureTests.Run();
            return;
        }
        if (args.Contains("--mixed-link"))
        {
            NativeInteraction.Run(false, true);
            return;
        }
        if (args.Contains("--connection"))
        {
            ConnectionTests.Run();
            return;
        }
        if (args.Contains("--pixel-geometry"))
        {
            NativeInteraction.Run(true);
            return;
        }
        if (args.Contains("--interaction"))
        {
            Interaction.Run();
            return;
        }
        if (args.Contains("--native-interaction"))
        {
            NativeInteraction.Run();
            return;
        }
        if (args.Contains("--live"))
        {
            Live().GetAwaiter().GetResult();
            return;
        }
        if (args.Contains("--online"))
        {
            Online().GetAwaiter().GetResult();
            return;
        }
        if (args.Contains("--network"))
        {
            Task.Run(Network).GetAwaiter().GetResult();
            return;
        }
        if (args.Contains("--mixed"))
        {
            MixedContent();
            return;
        }
        if (args.Contains("--layout"))
        {
            LayoutChecks();
            return;
        }
        if (args.Contains("--google"))
        {
            GoogleLive().GetAwaiter().GetResult();
            return;
        }
        if (args.Contains("--search-probe"))
        {
            SearchProbe.Run().GetAwaiter().GetResult();
            return;
        }
        if (args.Contains("--search-probe-ja"))
        {
            SearchProbe.Run(true).GetAwaiter().GetResult();
            return;
        }
        if (args.Contains("--search-live"))
        {
            SearchProbe.RunChosen().GetAwaiter().GetResult();
            return;
        }
        if (args.Contains("--search-timing"))
        {
            SearchProbe.Timing().GetAwaiter().GetResult();
            return;
        }
        ParserAndTypography();
        SiteDefaults();
        MixedContent();
        InputAndBookmarks();
        Integrity();
        Task.Run(Network).GetAwaiter().GetResult();
        Console.WriteLine($"RESULT {passed} checks passed");
    }
    private static void RunVerification(Action verification)
    {
        try
        {
            verification();
        }
        catch (Exception error) { Console.Error.WriteLine(error); Environment.Exit(1); }
    }
    static void LayoutChecks()
    {
        Application.EnableVisualStyles();
        using var form = new BrowserForm { ClientSize = new Size(1164, 812) };
        form.CreateControl();
        form.PerformLayout();
        var layout = form.Controls.OfType<TableLayoutPanel>().Single();
        var bar = (TableLayoutPanel)layout.GetControlFromPosition(0, 0)!;
        ((Panel)bar.GetControlFromPosition(3, 0)!).Controls.OfType<TextBox>().Single().Text = "https://example.com/";
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        using (var graphics = Graphics.FromImage(bitmap))
        {
            void PaintHidden(Control parent, Point offset)
            {
                foreach (Control child in parent.Controls.Cast<Control>().Reverse())
                {
                    var bounds = new Rectangle(offset.X + child.Left, offset.Y + child.Top, child.Width, child.Height);
                    if (child.Width <= 0 || child.Height <= 0 || !graphics.ClipBounds.IntersectsWith(bounds))
                        continue;
                    var saved = graphics.Save();
                    graphics.SetClip(bounds, System.Drawing.Drawing2D.CombineMode.Intersect);
                    using var image = new Bitmap(child.Width, child.Height);
                    child.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                    graphics.DrawImageUnscaled(image, bounds.Location);
                    PaintHidden(child, bounds.Location);
                    graphics.Restore(saved);
                }
            }
            var origin = new Point((form.Width - form.ClientSize.Width) / 2, form.Height - form.ClientSize.Height - (form.Width - form.ClientSize.Width) / 2);
            PaintHidden(form, origin);
        }
        var directory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Verification"));
        Directory.CreateDirectory(directory);
        bitmap.Save(Path.Combine(directory, "layout-current.png"));
        var border = (form.Width - form.ClientSize.Width) / 2;
        var titleHeight = form.Height - form.ClientSize.Height - border;
        using (var toolbar = bitmap.Clone(new Rectangle(border, titleHeight, form.ClientSize.Width, bar.Height), bitmap.PixelFormat))
            toolbar.Save(Path.Combine(directory, "toolbar-fixed.png"));
        Console.WriteLine($"BAR client={bar.ClientRectangle} display={bar.DisplayRectangle} rowHeights={string.Join(',', bar.GetRowHeights())}");
        foreach (Control control in bar.Controls)
            Console.WriteLine($"CONTROL {control.GetType().Name} {control.Text} {control.Bounds}");
        Check(bar.GetRowHeights().Single() <= bar.DisplayRectangle.Height, "toolbar row fits available height");
        foreach (Control control in bar.Controls)
            Check(bar.ClientRectangle.Contains(control.Bounds), "toolbar control is not clipped: " + control.GetType().Name + " " + control.Text);
        foreach (var width in new[] { 800, 1164, 1440 })
            foreach (var factor in new[] { 1f, 1.25f, 1.5f, 2f })
            {
                using var scaled = new BrowserForm { AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(width, 812) };
                scaled.Scale(new SizeF(factor, factor));
                scaled.PerformLayout();
                var scaledLayout = scaled.Controls.OfType<TableLayoutPanel>().Single();
                var scaledBar = (TableLayoutPanel)scaledLayout.GetControlFromPosition(0, 0)!;
                scaledBar.PerformLayout();
                Check(scaledBar.GetRowHeights().Single() <= scaledBar.DisplayRectangle.Height && scaledBar.Controls.Cast<Control>().All(c => scaledBar.ClientRectangle.Contains(c.Bounds)), $"toolbar fits at width {width}, simulated scale {factor:P0}");
            }
        var body = (TableLayoutPanel)layout.GetControlFromPosition(0, 2)!;
        var toggle = (Button)bar.Controls["DisplaySettings"]!;
        var click = typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        click.Invoke(toggle, [EventArgs.Empty]);
        form.PerformLayout();
        Check(body.ColumnStyles[1].Width > 0, "actual settings callback opens sidebar on hidden form");
        var settings = (Panel)body.GetControlFromPosition(1, 0)!;
        var grid = settings.Controls.OfType<TableLayoutPanel>().Single();
        grid.PerformLayout();
        var typography = grid.Controls.OfType<ComboBox>().Where(c => c.Items.Contains("標準")).ToArray();
        Check(typography.Length == 4 && typography.All(c => c.Text == "標準"), "all four typography selectors retain the default");
        click.Invoke(toggle, [EventArgs.Empty]);
        form.PerformLayout();
        Check(body.ColumnStyles[1].Width == 0, "actual settings callback closes sidebar");
        Check(bar.Controls["BrandLogo"] is PictureBox picture && picture.Image is { Width: > 100, Height: > 100 }, "approved logo is actually connected to toolbar");
        Check(form.Icon != null && form.Icon.Size.Width >= 16, "actual window icon is set");
        Check(bar.Controls["WebSearch"] is Button { Text: "検索" } && bar.Controls["BookmarksMenu"] is Button, "search and bookmarks are visible toolbar controls");
    }
    static void InputAndBookmarks()
    {
        Check(BrowserInput.Resolve("example.com").AbsoluteUri == "https://example.com/", "bare domain opens HTTPS");
        var search = BrowserInput.Resolve("日本語 と TORB");
        Check(search.Host == "lite.duckduckgo.com" && Uri.UnescapeDataString(search.Query) == "?q=日本語 と TORB", "Japanese query routes to DuckDuckGo Lite without losing text");
        Check(BrowserInput.Search("a&b #c").Query.Contains("%26") && BrowserInput.Search("a&b #c").Query.Contains("%23"), "search text cannot inject URL parameters");
        var actualLink = "https://example.com/article?a=1&b=2";
        var resultPage = PageParser.Parse("<a href='https://duckduckgo.com/l/?uddg=" + Uri.EscapeDataString(actualLink) + "'>result</a>", "https://lite.duckduckgo.com/lite/");
        Check(resultPage.Spans.Single(x => x.Link != null).Link == actualLink, "DuckDuckGo result link opens the validated real HTTPS destination");
        Check(BrowserInput.NormalizeSearchLink(new Uri("https://duckduckgo.com/l/?uddg=http%3A%2F%2F127.0.0.1%2F")).Host == "duckduckgo.com", "unsafe DuckDuckGo redirect is not promoted to an allowed destination");
        foreach (var blocked in new[] { "http://example.com/", "https://127.0.0.1/", "javascript:alert(1)", "file:///c:/secret", "192.168.1.1", "https://user:pass@example.com/", @"C:\private\notes", @"\\server\private" })
        {
            try
            {
                BrowserInput.Resolve(blocked);
                throw new Exception("Input was leaked to Google");
            }
            catch (InvalidDataException) { Check(true, "unsafe URL rejected rather than searched: " + blocked); }
        }
        var root = Path.Combine(Path.GetTempPath(), "TORB-bookmark-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var file = Path.Combine(root, "data", "bookmarks.json");
            var store = new BookmarkStore(file);
            Check(!File.Exists(file), "opening browser does not create bookmark/history file");
            store.Add("日本語の題名", new Uri("https://example.com/article"));
            var restarted = new BookmarkStore(file);
            Check(restarted.Items.Single().Title == "日本語の題名" && restarted.Items.Single().Url == "https://example.com/article", "explicit bookmark survives restart");
            restarted.Add("更新", new Uri("https://example.com/article"));
            Check(restarted.Items.Count == 1 && new BookmarkStore(file).Items.Single().Title == "更新", "bookmark update is atomic and deduplicated");
            restarted.Remove("https://example.com/article");
            Check(new BookmarkStore(file).Items.Count == 0, "explicit bookmark deletion survives restart");
            File.WriteAllText(file, "corrupt original");
            var corrupt = new BookmarkStore(file);
            try
            {
                corrupt.Add("追加", new Uri("https://example.com/"));
                throw new Exception("corrupt data overwritten");
            }
            catch (InvalidDataException) { Check(corrupt.LoadFailed && File.ReadAllText(file) == "corrupt original", "invalid bookmark file is preserved and cannot be overwritten"); }
        }
        finally { Directory.Delete(root, true); }
        using var logo = BrandAssets.LoadLogo();
        using var icon = BrandAssets.LoadIcon();
        Check(logo.Width > 100 && logo.Height > 100 && icon.Width > 0, "logo PNG and ICO embedded resources load from actual application");
        Check(BrowserInput.GoogleRequiresJavaScript(new TextPage("https://www.google.com/search?q=test", "Google", [new TextSpan("click", Link: "https://www.google.com/httpservice/retry/enablejs?token=example")])) && !BrowserInput.GoogleRequiresJavaScript(new TextPage("https://example.com/", "Test", [new TextSpan("JavaScript")])), "Google JS requirement is recognized from actual link route, not ordinary prose");
    }
    static async Task GoogleLive()
    {
        using var client = new TorWebClient(TorSession.SocksPort);
        var result = await client.GetAsync(new Uri("https://www.google.com/search?q=Tor%20Project"), default);
        var text = string.Concat(result.Spans.Select(x => x.Text));
        var sourceLinks = result.Spans.Where(x => x.Link != null && x.Link.Contains("torproject.org", StringComparison.OrdinalIgnoreCase)).ToArray();
        Console.WriteLine("GOOGLE_URL " + result.Url);
        Console.WriteLine("GOOGLE_VISIBLE_CHARACTERS " + text.Length);
        Console.WriteLine("GOOGLE_SOURCE_LINKS " + sourceLinks.Length);
        foreach (var target in result.Spans.Where(x => x.Link != null).Select(x => new Uri(x.Link!)).DistinctBy(x => x.AbsolutePath))
            Console.WriteLine("GOOGLE_LINK_PATH " + target.Host + target.AbsolutePath);
        if (sourceLinks.Length > 0)
            Check(true, "real Google result links available through Tor without JavaScript");
        else
            Console.WriteLine("GOOGLE_LIMITATION " + text[..Math.Min(800, text.Length)].Replace('\n', ' '));
    }
    static void ParserAndTypography()
    {
        var html = """
        <title>日本語の試験</title><h1>見出し一</h1><h2>見出し二</h2><h3>三</h3><h4>四</h4><h5>五</h5><h6>六</h6>
        <p>本文 <strong>強調</strong> <em>斜体</em> <a href='/next' onclick='alert(1)'>次のページ</a></p>
        <script>EXECUTED</script><img src='https://track.example/pixel'><video src='/movie'>MOVIE</video>
        <iframe src='/frame'>FRAME</iframe><svg><text>SVG</text></svg><div hidden>HIDDEN</div>
        <a href='javascript:alert(1)'>危険なリンク</a><a download href='/file'>ファイル</a>
        <p>{\\object\\objdata 010203} 日本語😀</p>
        """;
        var page = PageParser.Parse(html, "https://example.com/");
        var text = string.Concat(page.Spans.Select(x => x.Text));
        Check(page.Title == "日本語の試験", "HTML title and Japanese");
        Check(!new[] { "EXECUTED", "MOVIE", "FRAME", "SVG", "HIDDEN" }.Any(text.Contains), "active and hidden content excluded");
        Check(Enumerable.Range(1, 6).All(i => page.Spans.Any(x => x.Heading == i)), "H1 through H6 preserved");
        Check(page.Spans.Any(x => x.Bold && x.Text == "強調") && page.Spans.Any(x => x.Italic), "emphasis preserved");
        Check(page.Spans.Where(x => x.Link != null).All(x => x.Link == "https://example.com/next"), "only navigable non-download links retained");
        foreach (var bad in new[] { "file:///c:/secret", "javascript:alert(1)", "https://localhost/", "http://127.0.0.1/", "http://[::1]/", "https://user:pass@example.com/", "http://192.168.1.1/", "https://example.com:8080/", "http://machine.local/" })
            Check(!UrlPolicy.Allowed(new Uri(bad)), "blocked URL " + bad);
        var style = new ReadingStyle { FontFamily = "Yu Gothic UI", FontSize = 15, LetterSpacing = 1.5m, LineHeight = 2 };
        style.HeadingColors[0] = Color.Magenta;
        style.LinkColor = Color.Green;
        style.StrongColor = Color.Red;
        var rendered = ReadingRenderer.Render(page, style);
        Check(rendered.Rtf.Contains("\\expndtw30") && rendered.Rtf.Contains("\\sl600"), "character and line spacing encoded");
        Check(rendered.Rtf.Contains("\\red255\\green0\\blue255") && rendered.Rtf.Contains("\\red0\\green128\\blue0"), "custom colors encoded");
        using var box = new RichTextBox { DetectUrls = false, Rtf = rendered.Rtf };
        Check(box.Text.TrimEnd('\n') == rendered.PlainText.TrimEnd('\n'), "native RichEdit Unicode/RTF round trip and escaped object text");
        var link = rendered.Links.Single();
        Check(box.Text.Substring(link.Start, link.Length) == "次のページ", "native link offsets match Unicode paragraphs");
        box.Select(link.Start, link.Length);
        Check(box.SelectionColor.ToArgb() == Color.Green.ToArgb(), "native RichEdit applies configured link color");
        Check(box.SelectionFont!.Name == style.FontFamily && box.SelectionFont.Size == 15, "native RichEdit applies selected font and size");
        var cf = Marshal.AllocHGlobal(116);
        try
        {
            for (int i = 0; i < 116; i++)
                Marshal.WriteByte(cf, i, 0);
            Marshal.WriteInt32(cf, 116);
            SendMessage(box.Handle, 0x043A, (IntPtr)1, cf);
            Check(Marshal.ReadInt16(cf, 94) == 30, "native RichEdit applies actual letter spacing (twips)");
        }
        finally { Marshal.FreeHGlobal(cf); }
        var pf = Marshal.AllocHGlobal(188);
        try
        {
            for (int i = 0; i < 188; i++)
                Marshal.WriteByte(pf, i, 0);
            Marshal.WriteInt32(pf, 188);
            SendMessage(box.Handle, 0x043D, IntPtr.Zero, pf);
            Check(Marshal.ReadInt32(pf, 164) == 600, "native RichEdit applies actual line spacing (twips)");
        }
        finally { Marshal.FreeHGlobal(pf); }
        Check(ReadingRenderer.Escape("{\\rtf}").StartsWith("\\{\\\\rtf\\}"), "RTF injection escaped");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 50; i++)
            PageParser.Parse(html, "https://example.com/");
        Console.WriteLine($"MEASURE 50 fixture parses {watch.ElapsedMilliseconds} ms");
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr wparam, IntPtr lparam);
    static void Integrity()
    {
        TorSession.VerifyRuntime(Path.Combine(AppContext.BaseDirectory, "Runtime"));
        Check(true, "all bundled runtime hashes match verified archive");
        var root = Path.Combine(Path.GetTempPath(), "TORB-integrity-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "tor"));
        try
        {
            File.WriteAllText(Path.Combine(root, "tor", "tor.exe"), "tampered test fixture");
            File.WriteAllText(Path.Combine(root, "integrity.json"), "{\"tor/tor.exe\":\"0000\"}");
            try
            {
                TorSession.VerifyRuntime(root);
                throw new Exception("tampering accepted");
            }
            catch (InvalidDataException) { Check(true, "modified runtime blocks launch"); }
            var goodHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(root, "tor", "tor.exe"))));
            File.WriteAllText(Path.Combine(root, "integrity.json"), System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { ["tor/tor.exe"] = goodHash, ["../escape"] = "0000" }));
            try
            {
                TorSession.VerifyRuntime(root);
                throw new Exception("invalid runtime accepted");
            }
            catch (InvalidDataException) { Check(true, "invalid runtime manifest rejected"); }
        }
        finally { Directory.Delete(root, true); }
    }
    static void SiteDefaults()
    {
        var normal = PageParser.Parse("<h1>Heading</h1><p>Body<strong>Bold</strong><a href='/link'>Link</a></p>", "https://example.com/");
        var styled = PageParser.Parse("<link rel=stylesheet href='/tracking.css'><style>body{font:99px Georgia;color:red}p{display:none}</style><h1 style='font-size:1px'>Heading</h1><p style='color:green'>Body<strong>Bold</strong><a href='/link'>Link</a></p>", "https://example.com/");
        Check(normal.Spans.SequenceEqual(styled.Spans), "external, embedded and inline CSS do not affect text or typography");
        Check(styled.Spans.Any(x => x.Heading == 1 && x.Bold) && styled.Spans.Any(x => x.Link != null), "standard headings emphasis and links retained without CSS");
        var manual = new ReadingStyle { FontFamily = "Georgia", FontSize = 15, LetterSpacing = 3, LineHeight = 2, TextColor = Color.Red };
        using var box = new RichTextBox { Rtf = ReadingRenderer.Render(styled, manual).Rtf };
        box.Select(box.Text.IndexOf("Body", StringComparison.Ordinal), 4);
        Check(box.SelectionFont!.Name == "Georgia" && box.SelectionFont.Size == 15 && box.SelectionColor.ToArgb() == Color.Red.ToArgb(), "manual typography and colors still apply without CSS");
        Check(ReadingRenderer.Render(styled, manual).Rtf.Contains("\\expndtw60"), "manual letter spacing remains available");
    }
    static async Task Network()
    {
        using var fake = new FakeSocks();
        using var client = new TorWebClient(fake.Port, fake.RootCertificate);
        var page = await client.GetAsync(new Uri("https://example.com/start"), default);
        Check(page.Url == "https://example.com/next" && page.Spans.Any(x => x.Text.Contains("本文")), "SOCKS HTTP redirects and HTML parse");
        Check(fake.Hosts.All(x => x == "example.com") && fake.Hosts.Count == 2, "SOCKS receives destination hostname (remote DNS), no subresources");
        Check(fake.Requests.All(x => !x.Contains("Referer:", StringComparison.OrdinalIgnoreCase) && !x.Contains("Cookie:", StringComparison.OrdinalIgnoreCase) && !x.Contains("Origin:", StringComparison.OrdinalIgnoreCase)), "no Referer/Cookie/Origin after Set-Cookie and redirect");
        await MustReject(client, "/attachment", "attachment blocked");
        await MustReject(client, "/image", "image response blocked");
        await MustReject(client, "/large", "oversized response blocked");
        await MustReject(client, "/local", "redirect to local address blocked");
        await MustReject(client, "/loop", "redirect loop bounded");
        await MustReject(client, "/downgrade", "HTTPS to HTTP redirect blocked");
        var beforeHttp = fake.Hosts.Count;
        try
        {
            await client.GetAsync(new Uri("http://example.com/plain"), default);
            throw new Exception("HTTP accepted");
        }
        catch (InvalidDataException) { Check(fake.Hosts.Count == beforeHttp, "plain HTTP rejected before any proxy connection"); }
        var plain = await client.GetAsync(new Uri("https://example.com/plain"), default);
        Check(plain.Spans.Single().Text == "<script>plain text</script>", "plain text never interpreted as HTML");
        var count = fake.Requests.Count;
        await MustReject(client, "/styled", "page containing HTTP stylesheet reference is blocked");
        count = fake.Requests.Count;
        var styled = await client.GetAsync(new Uri("https://example.com/styled-safe"), default);
        Check(styled.Spans.Any(x => x.Text == "Styled"), "HTML text readable without stylesheet");
        Check(fake.Requests.Count == count + 1 && fake.Requests[count].StartsWith("GET /styled-safe "), "zero CSS, import, image, font or script requests");
        await client.GetAsync(new Uri("https://other.example/plain"), default);
        Check(fake.Authentications.Where(x => x.Host == "example.com").Select(x => x.User).Distinct().Count() == 1 && fake.Authentications.Where(x => x.Host == "other.example").All(x => x.User != fake.Authentications.First().User), "different destinations use separate Tor stream-isolation credentials");
        foreach (var bad in new[] { "tls.example.com", "wrong.example.com", "expired.example.com" })
        {
            try
            {
                await client.GetAsync(new Uri("https://" + bad + "/"), default);
                throw new Exception("Invalid TLS certificate accepted");
            }
            catch (HttpRequestException e) when (HasAuthenticationError(e)) { Check(true, "invalid TLS certificate rejected by actual transport: " + bad); }
        }
        var port = fake.Port;
        fake.Dispose();
        using var offline = new TorWebClient(port);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await offline.GetAsync(new Uri("https://example.com/"), cancel.Token);
            throw new Exception("direct fallback");
        }
        catch (HttpRequestException) { Check(true, "proxy unavailable fails closed"); }
    }
    static void MixedContent()
    {
        var harmless = """
        <html xmlns='http://www.w3.org/1999/xhtml'><body>
        <p>http://text.example/</p><a href='http://link.example/'>普通のリンク</a>
        <script>const s='http://string.example/';</script>
        <style>/* url(http://comment.example/) */ p::before { content:'http://css-string.example/'; }</style>
        <img src='https://safe.example/image' srcset='data:image/svg+xml,http://not-a-resource.example/ 1x, https://safe.example/image2 2x'>
        </body></html>
        """;
        Check(MixedContentInspector.InspectHtml(harmless, "https://example.com/").SetEquals(new[] { "http://link.example/" }), "HTTP links are blocked; prose, namespaces, script strings, CSS strings/comments and data URLs are not references");
        var actual = """
        <img src='http://image.example/p.png'><script src='http://script.example/a.js'></script>
        <video poster='http://video.example/poster' src='http://video.example/v.mp4'></video>
        <img srcset='https://safe.example/a 1x, http://set.example/b 2x'>
        <style>@import 'http://style.example/a.css'; @font-face {font-family:x;src:url(http://font.example/f.woff2)}
        body{background-image:url('h\74tp://css.example/b.png')}
        </style>
        """;
        var found = MixedContentInspector.InspectHtml(actual, "https://example.com/");
        Check(found.Count == 8, "HTML source/srcset and parsed CSS import/font/background URLs detected: " + string.Join(",", found));
        Check(MixedContentInspector.InspectHtml("<base href='http://base.example/'><img src='a.png'>", "https://example.com/").Contains("http://base.example/a.png"), "insecure base URL applied to relative resource references");
        Check(!UrlPolicy.Allowed(new Uri("http://example.com/")), "HTTP is globally prohibited");
    }
    static async Task MustReject(TorWebClient client, string path, string name)
    {
        try
        {
            await client.GetAsync(new Uri("https://example.com" + path), default);
            throw new Exception(name);
        }
        catch (Exception error) when (error is InvalidDataException or HttpReferenceReviewRequiredException) { Check(true, name); }
    }
    static async Task Live()
    {
        var before = Directory.GetDirectories(Path.GetTempPath(), "TORB-*").ToHashSet();
        using var tor = new TorSession();
        using var ct = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        await tor.StartAsync(Console.WriteLine, ct.Token);
        using var web = new TorWebClient(TorSession.SocksPort);
        var page = await web.GetAsync(new Uri("https://check.torproject.org/"), ct.Token);
        var text = string.Concat(page.Spans.Select(x => x.Text));
        Check(text.Contains("Congratulations", StringComparison.OrdinalIgnoreCase) && text.Contains("configured to use Tor", StringComparison.OrdinalIgnoreCase), "Tor Project confirms real Tor exit connection");
        tor.Dispose();
        Check(!Directory.GetDirectories(Path.GetTempPath(), "TORB-*").Any(x => !before.Contains(x)), "session Tor data removed after shutdown");
        Check(!System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x => x.Port == TorSession.SocksPort), "owned Tor listener stopped after shutdown");
        Console.WriteLine("RESULT live Tor confirmed; no exit IP or page content logged");
    }
    static async Task Online()
    {
        using var trace = new NetProbe();
        using var client = new TorWebClient(TorSession.SocksPort);
        var officialIp = "";
        var exitIp = "";
        foreach (var address in new[] { "https://check.torproject.org/", "https://api.ipify.org/" })
        {
            try
            {
                var page = await client.GetAsync(new Uri(address), default);
                var text = string.Concat(page.Spans.Select(x => x.Text));
                if (address.Contains("check.torproject.org"))
                {
                    Check(text.Contains("Congratulations", StringComparison.OrdinalIgnoreCase) && text.Contains("configured to use Tor", StringComparison.OrdinalIgnoreCase), "online Tor Project confirms exit connection");
                    officialIp = System.Text.RegularExpressions.Regex.Match(text, @"Your IP address appears to be:\s*([0-9a-fA-F:.]+)").Groups[1].Value;
                    Console.WriteLine("TOR_PROJECT_EXIT_IP " + officialIp);
                }
                else if (address.Contains("api.ipify.org"))
                {
                    Check(IPAddress.TryParse(text.Trim(), out _), "online ipify returns valid exit IP");
                    exitIp = text.Trim();
                    Console.WriteLine("IPIFY_EXIT_IP " + exitIp);
                }
                else
                    Check(text.Contains("Example Domain"), "example.com text fetched through Tor");
            }
            catch (Exception e) { Console.WriteLine("PROBE_ERROR " + new Uri(address).Host + " " + e); }
        }
        // The official list is served as an attachment/octet-stream, which the browser correctly rejects.
        // Read it in this test only, using the exact same Tor transport and a bounded in-memory buffer.
        var listUri = new Uri("https://check.torproject.org/torbulkexitlist");
        var list = await client.ClientFor(listUri).GetStringAsync(listUri);
        var exits = list.Split('\n').Select(x => x.Trim()).ToHashSet();
        Check(exits.Contains(exitIp), "external IP appears in Tor Project official exit list");
        if (officialIp.Length > 0)
            Check(exits.Contains(officialIp), "Tor check reported IP appears in official exit list");
        var unverifiedTls = 0;
        foreach (var address in new[] { "https://self-signed.badssl.com/", "https://wrong.host.badssl.com/", "https://expired.badssl.com/" })
        {
            try
            {
                await client.GetAsync(new Uri(address), default);
                throw new Exception("Invalid certificate was accepted");
            }
            catch (HttpRequestException e) when (HasAuthenticationError(e)) { Check(true, "invalid TLS certificate blocked: " + new Uri(address).Host); }
            catch (HttpRequestException) { unverifiedTls++; Console.WriteLine("UNVERIFIED TLS endpoint unreachable through Tor: " + new Uri(address).Host); }
            catch (OperationCanceledException) { unverifiedTls++; Console.WriteLine("UNVERIFIED TLS endpoint timed out: " + new Uri(address).Host); }
        }
        Check(trace.DnsStarts.Count == 0, "online requests cause zero managed destination-DNS resolution events");
        Console.WriteLine($"RESULT IP and managed DNS checks passed; TLS endpoints unverified: {unverifiedTls}; no direct public-IP lookup performed");
    }
    static bool HasAuthenticationError(Exception e) => e is AuthenticationException || (e.InnerException != null && HasAuthenticationError(e.InnerException));
}

internal sealed class NetProbe : EventListener
{
    public ConcurrentQueue<string> DnsStarts { get; } = new();
    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "System.Net.NameResolution")
            EnableEvents(source, EventLevel.Informational);
    }
    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        if (e.EventName == "ResolutionStart")
            DnsStarts?.Enqueue(e.Payload?[0]?.ToString() ?? "unknown");
    }
}

internal sealed class FakeSocks : IDisposable
{
    internal Func<string, MediaFixtureResponse?>? MediaResponse;
    readonly TcpListener listener = new(IPAddress.Loopback, 0);
    readonly CancellationTokenSource stop = new();
    readonly Task loop;
    public List<string> Hosts { get; } = [];
    public List<string> Requests { get; } = [];
    public List<(string Host, string User)> Authentications { get; } = [];
    public int Port
    {
        get;
    }
    private readonly RSA rootKey = RSA.Create(2048);
    public X509Certificate2 RootCertificate
    {
        get;
    }
    public FakeSocks()
    {
        var rootRequest = new CertificateRequest("CN=TORB ephemeral test CA", rootKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        rootRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        rootRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        RootCertificate = rootRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        loop = Run();
    }
    async Task Run()
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(stop.Token);
                _ = Serve(client).ContinueWith(t => { if (t.Exception != null && t.Exception.GetBaseException() is not IOException) Console.WriteLine("FAKE SOCKS ERROR " + t.Exception.GetBaseException().Message); });
            }
        }
        catch (OperationCanceledException) { }
        catch (SocketException) when (stop.IsCancellationRequested) { }
    }
    async Task Serve(TcpClient client)
    {
        using (client)
        {
            var stream = client.GetStream();
            var first = new byte[2];
            await stream.ReadExactlyAsync(first);
            var methods = new byte[first[1]];
            await stream.ReadExactlyAsync(methods);
            var authenticated = methods.Contains((byte)2);
            await stream.WriteAsync(new byte[] { 5, authenticated ? (byte)2 : (byte)0 });
            var username = "";
            if (authenticated)
            {
                var auth = new byte[2];
                await stream.ReadExactlyAsync(auth);
                var user = new byte[auth[1]];
                await stream.ReadExactlyAsync(user);
                username = Encoding.ASCII.GetString(user);
                var passLength = new byte[1];
                await stream.ReadExactlyAsync(passLength);
                var pass = new byte[passLength[0]];
                await stream.ReadExactlyAsync(pass);
                await stream.WriteAsync(new byte[] { 1, 0 });
            }
            var request = new byte[4];
            await stream.ReadExactlyAsync(request);
            if (request[3] != 3)
                throw new Exception("SOCKS did not use remote DNS");
            var length = new byte[1];
            await stream.ReadExactlyAsync(length);
            var host = new byte[length[0]];
            await stream.ReadExactlyAsync(host);
            Hosts.Add(Encoding.ASCII.GetString(host));
            Authentications.Add((Encoding.ASCII.GetString(host), username));
            var port = new byte[2];
            await stream.ReadExactlyAsync(port);
            await stream.WriteAsync(new byte[] { 5, 0, 0, 1, 127, 0, 0, 1, 0, 80 });
            if (port[0] * 256 + port[1] != 443)
                throw new Exception("Plain HTTP reached proxy");
            using var key = RSA.Create(2048);
            var hostname = Encoding.ASCII.GetString(host);
            var certRequest = new CertificateRequest("CN=" + hostname, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var san = new SubjectAlternativeNameBuilder();
            san.AddDnsName(hostname == "wrong.example.com" ? "different.example.com" : hostname);
            certRequest.CertificateExtensions.Add(san.Build());
            certRequest.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
            using var issued = hostname == "tls.example.com" ? certRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)) : certRequest.Create(RootCertificate, DateTimeOffset.UtcNow.AddHours(-4), hostname == "expired.example.com" ? DateTimeOffset.UtcNow.AddHours(-2) : DateTimeOffset.UtcNow.AddHours(1), RandomNumberGenerator.GetBytes(16));
            using var withKey = issued.HasPrivateKey ? new X509Certificate2(issued) : issued.CopyWithPrivateKey(key);
            // Windows Schannel needs a temporary user-key container. No OS trust entries are added.
            using var certificate = X509CertificateLoader.LoadPkcs12(withKey.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.UserKeySet);
            using var secure = new SslStream(stream, leaveInnerStreamOpen: true);
            try
            {
                await secure.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate, EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 });
            }
            catch (AuthenticationException) { return; }
            catch (IOException) { return; }
            Stream wire = secure;
            var head = new StringBuilder();
            var b = new byte[1];
            while (!head.ToString().EndsWith("\r\n\r\n"))
            {
                await wire.ReadExactlyAsync(b);
                head.Append((char)b[0]);
            }
            var raw = head.ToString();
            Requests.Add(raw);
            var path = raw.Split(' ')[1];
            if (MediaResponse?.Invoke(path) is { } mediaResponse)
            {
                await wire.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: {mediaResponse.ContentType}\r\n{mediaResponse.ExtraHeaders}Content-Length: {mediaResponse.DeclaredLength ?? mediaResponse.Bytes.Length}\r\nConnection: close\r\n\r\n"));
                await wire.WriteAsync(mediaResponse.Bytes);
                return;
            }
            var body = "<h1>見出し</h1><p>本文<a href='/plain'>リンク</a></p><img src='/image'><script src='/script'></script>";
            var extra = "";
            var status = "200 OK";
            var type = "text/html; charset=utf-8";
            switch (path)
            {
                case "/start":
                    status = "302 Found";
                    extra = "Location: /next\r\nSet-Cookie: secret=value\r\n";
                    break;
                case "/attachment":
                    extra = "Content-Disposition: attachment; filename=secret.html\r\n";
                    break;
                case "/image":
                    type = "image/png";
                    break;
                case "/local":
                    status = "302 Found";
                    extra = "Location: https://127.0.0.1/\r\n";
                    break;
                case "/loop":
                    status = "302 Found";
                    extra = "Location: /loop\r\n";
                    break;
                case "/downgrade":
                    status = "302 Found";
                    extra = "Location: http://example.com/plain\r\n";
                    break;
                case "/plain":
                    type = "text/plain";
                    body = "<script>plain text</script>";
                    break;
                case "/styled-safe":
                    body = "<link rel='stylesheet' href='/sheet.css'><p>Styled</p><img src='/pixel'><script src='/script'></script>";
                    break;
                case "/styled":
                    body = "<link rel='stylesheet' href='/sheet.css'><link rel='stylesheet' href='/evil.css'><link rel='stylesheet' href='http://127.0.0.1/local.css'><p>Styled</p><img src='/pixel'><script src='/script'></script>";
                    break;
                case "/sheet.css":
                    type = "text/css";
                    body = "@import '/import.css';body{font-family:Georgia,serif;background:url(/pixel)}@font-face{font-family:Other;src:url(/font.woff2)}";
                    break;
                case "/import.css":
                    type = "text/css";
                    body = "@import '/sheet.css';body{color:#123456}";
                    break;
                case "/evil.css":
                    type = "image/png";
                    break;
            }
            var content = Encoding.UTF8.GetBytes(body);
            var count = path == "/large" ? TorWebClient.MaxBytes + 1 : content.Length;
            await wire.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: {type}\r\n{extra}Content-Length: {count}\r\nConnection: close\r\n\r\n"));
            await wire.WriteAsync(content);
        }
    }
    public void Dispose()
    {
        if (!stop.IsCancellationRequested)
        {
            stop.Cancel();
            listener.Stop();
            RootCertificate.Dispose();
            rootKey.Dispose();
        }
    }
}
