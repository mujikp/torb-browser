using TORB;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Drawing.Imaging;
internal static class FeatureTests
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)]
    struct NativeMessage
    {
        public IntPtr Window; public uint Message; public UIntPtr WParam; public IntPtr LParam; public uint Time; public Point Point; public uint Private;
    }
    [DllImport("user32.dll")] static extern bool PeekMessage(out NativeMessage message, IntPtr window, uint min, uint max, uint remove);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref NativeMessage message);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref NativeMessage message);
    static void Messages()
    {
        var time = System.Diagnostics.Stopwatch.StartNew();
        int n = 0;
        while (n++ < 128 && time.ElapsedMilliseconds < 16 && PeekMessage(out var message, IntPtr.Zero, 0, 0, 1))
        {
            TranslateMessage(ref message);
            DispatchMessage(ref message);
        }
    }
    static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
    static int count;
    static void Check(bool valid, string message)
    {
        if (!valid)
        {
            Console.Error.WriteLine("FAIL " + message);
            throw new Exception(message);
        }
        count++;
        Console.WriteLine("PASS " + message);
    }
    static object? Field(object o, string name) => o.GetType().GetField(name, Flags)!.GetValue(o);
    static void Call(object o, string name, params object?[] args) => o.GetType().GetMethod(name, Flags)!.Invoke(o, args);
    static IEnumerable<Control> Controls(Control c)
    {
        foreach (Control child in c.Controls)
        {
            yield return child;
            foreach (var x in Controls(child))
                yield return x;
        }
    }
    static string Body(TextPage page) => string.Concat(page.Spans.Select(x => x.Text));
    static void Pump(Task task)
    {
        var time = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && time.ElapsedMilliseconds < 5000)
        {
            Messages();
            Thread.Sleep(1);
        }
        task.GetAwaiter().GetResult();
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo
    {
        public int Size; public string? Reserved; public string? Desktop; public string? Title; public int X, Y, Width, Height, CharsX, CharsY, Fill, Flags; public short Show, ReservedBytes; public IntPtr ReservedPointer, Input, Output, Error;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo
    {
        public IntPtr Process, Thread; public uint ProcessId, ThreadId;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcess(string app, System.Text.StringBuilder command, IntPtr processAttributes, IntPtr threadAttributes, bool inherit, uint flags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInfo process);
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int kind);
    [DllImport("kernel32.dll")] static extern bool SetHandleInformation(IntPtr handle, uint mask, uint flags);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint timeout);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr handle, out uint code);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr handle, uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    public static void Run(bool video = false, string? childMode = null)
    {
        var name = "TORB-features-" + Guid.NewGuid().ToString("N");
        if (childMode == "--installer-ui-child")
            Console.WriteLine("Installer verification desktop: " + name);
        var desktop = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
        if (desktop == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = name, Flags = 0x101, Show = 1, Input = GetStdHandle(-10), Output = GetStdHandle(-11), Error = GetStdHandle(-12) };
        foreach (var handle in new[] { startup.Input, startup.Output, startup.Error })
            if (handle != IntPtr.Zero && handle != (IntPtr)(-1))
                SetHandleInformation(handle, 1, 1);
        ProcessInfo child = default;
        try
        {
            var exe = Environment.ProcessPath!;
            var command = new System.Text.StringBuilder("\"" + exe + "\" " + (childMode ?? (video ? "--video-child" : "--features-child")));
            if (!CreateProcess(exe, command, IntPtr.Zero, IntPtr.Zero, true, 0x08000000, IntPtr.Zero, AppContext.BaseDirectory, ref startup, out child))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            if (WaitForSingleObject(child.Process, childMode == "--installer-ui-child" ? 180000u : 60000u) != 0)
            {
                TerminateProcess(child.Process, 1);
                WaitForSingleObject(child.Process, 5000);
                throw new TimeoutException("Private-desktop child test timed out");
            }
            GetExitCodeProcess(child.Process, out var code);
            if (code != 0)
                Environment.Exit((int)code);
        }
        finally { if (child.Thread != IntPtr.Zero) CloseHandle(child.Thread); if (child.Process != IntPtr.Zero) CloseHandle(child.Process); CloseDesktop(desktop); }
    }
    internal static void RunChild(bool video)
    {
        try
        {
            if (video)
                Video();
            else
                Execute();
            Console.WriteLine($"RESULT {count} feature checks passed on private non-input desktop");
        }
        catch (Exception e) { Console.Error.WriteLine(e); Environment.Exit(1); }
    }
    static void Execute()
    {
        Application.EnableVisualStyles();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        var dir = Path.Combine(Path.GetTempPath(), "TORB-features-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var html = "<title>Fixture</title><nav>MENU</nav><main id='本文'><article><h1>記事の見出し</h1><p>読みたい本文 <a href='https://target.example.com/'>次のページ</a></p></article></main><aside>RANKING</aside>";
            var full = PageParser.Parse(html, "https://example.com/article");
            var outline = PageSections.Outline(html);
            var article = outline.Single(x => x.Label.StartsWith("article"));
            var main = outline.Single(x => x.Label.StartsWith("main"));
            Check(outline.Any(x => x.Label.StartsWith("nav")) && outline.Any(x => x.Label.StartsWith("aside")), "tag outline exposes article, navigation and sidebar elements");
            var selected = PageSections.Select(full, article.Selector);
            Check(Body(selected).Contains("読みたい本文") && !Body(selected).Contains("MENU") && !Body(selected).Contains("RANKING"), "selecting a tag displays only its DOM subtree");
            Check(Body(PageSections.Select(full, main.Selector)).Contains("記事の見出し"), "Japanese element ID is escaped and selected correctly");
            Check(PageSections.Select(full, "#missing").Spans.Count == 0 && PageSections.Select(full, "#missing").SectionNotice != null, "missing saved tag produces explicit empty state");
            Check(PageSections.FromSourceSelection(html, html.IndexOf("<article>", StringComparison.Ordinal), 9)?.Selector == article.Selector, "HTML source selection resolves to the matching article element");
            using (var nativeSource = new TextBox { Multiline = true, Text = "<body>\n<p>前の行</p>\n<main><span id='reader'>読みたい範囲</span></main></body>" })
            {
                _ = nativeSource.Handle;
                nativeSource.Select(nativeSource.Text.IndexOf("<span", StringComparison.Ordinal), 5);
                var chosen = PageSections.FromSourceSelection(nativeSource.Text, nativeSource.SelectionStart, nativeSource.SelectionLength);
                var scoped = PageSections.Select(PageParser.Parse(nativeSource.Text, full.Url), chosen?.Selector);
                Check(chosen != null && Body(scoped).Trim() == "読みたい範囲", "native multiline code selection targets the selected inline element without newline offset drift");
            }
            var rulesPath = Path.Combine(dir, "rules.json");
            var rules = new SiteRuleStore(rulesPath);
            Check(!File.Exists(rulesPath), "tag preview does not create a settings file");
            rules.Save(new Uri(full.Url), article.Selector);
            var restarted = new SiteRuleStore(rulesPath);
            Check(Body(PageSections.ApplySaved(full, restarted)) == Body(selected), "explicit domain and selector survive restart");
            Check(PageSections.ApplySaved(full with
            {
                Url = "https://sub.example.com/"
            }, restarted).SelectedSelector == null, "rules do not silently broaden to subdomains");
            Check(!File.ReadAllText(rulesPath).Contains("読みたい本文"), "rule file contains no page source or article text");
            restarted.Remove("example.com");
            Check(new SiteRuleStore(rulesPath).Items.Count == 0, "saved rule can be removed");
            foreach (var fixture in new[] { "<a href='http://insecure.example/'>link</a>", "<svg><use href='http://insecure.example/icon'/></svg>", "<img src='http://insecure.example/x'>", "<base href='http://insecure.example/'><a href='/x'>x</a>", "<form action='http://insecure.example/'></form>", "<meta http-equiv='refresh' content='0;url=http://insecure.example/'>", "<a href='h&#116;tp://insecure.example/'>encoded</a>", "<a href='HTTP://insecure.example/'>upper</a>" })
            {
                try
                {
                    PageParser.Parse(fixture, "https://example.com/");
                    throw new Exception("Unsafe HTML was displayed");
                }
                catch (HttpReferenceReviewRequiredException) { Check(true, "entire page blocked for HTTP link/resource: " + fixture[..Math.Min(32, fixture.Length)]); }
            }
            Check(Body(PageParser.Parse("<p>http://example.com is prose</p>", "https://example.com/")).Contains("http://"), "ordinary HTTP text is not misclassified as a navigable reference");
            var hiddenUnsafe = html + "<footer><a href='http://insecure.example/'>hidden by selected article</a></footer>";
            try
            {
                PageParser.Parse(hiddenUnsafe, full.Url, selector: article.Selector);
                throw new Exception("Selected subtree bypassed scan");
            }
            catch (HttpReferenceReviewRequiredException) { Check(true, "tag selection cannot hide an unsafe link elsewhere in the page"); }
            foreach (var mode in new[] { "light", "dark", "sepia" })
                foreach (var baseColor in new[] { Color.White, Color.Black })
                {
                    var p = ThemePalette.For(mode);
                    var mixed = Color.FromArgb((int)(p.Chrome.R * .7 + baseColor.R * .3), (int)(p.Chrome.G * .7 + baseColor.G * .3), (int)(p.Chrome.B * .7 + baseColor.B * .3));
                    Check(Contrast(p.Text, mixed) >= 4.5, $"menu text contrast >=4.5 over {baseColor.Name} wallpaper in {mode}");
                }
            var imageFolder = Path.Combine(dir, "images");
            Directory.CreateDirectory(imageFolder);
            for (var i = 0; i < 3; i++)
            {
                using var image = new Bitmap(320, 220);
                using (var g = Graphics.FromImage(image))
                {
                    g.Clear(i == 0 ? Color.Red : i == 1 ? Color.Blue : Color.Green);
                    using var pen = new Pen(Color.White, 40);
                    g.DrawLine(pen, 0, 0, 320, 220);
                }
                image.Save(Path.Combine(imageFolder, $"{i}.png"), ImageFormat.Png);
            }
            Check(MediaFiles.List(imageFolder, false).Length == 3, "image folder enumerates only supported local images");
            Check(MediaFiles.Next(2, 3, false) == 0 && MediaFiles.Next(0, 3, false) == 1, "ordered slideshow wraps deterministically");
            for (var i = 0; i < 10; i++)
                Check(MediaFiles.Next(1, 3, true) != 1, "random order avoids immediate repeat");
            var imported = new AppearanceStore(Path.Combine(dir, "imported-theme"));
            var png = File.ReadAllBytes(Path.Combine(imageFolder, "0.png"));
            imported.ImportPng(png);
            Check(File.Exists(imported.BackgroundPath) && File.ReadAllBytes(imported.BackgroundPath!).SequenceEqual(png), "fixed image import stores the local PNG without network transfer");
            var previousFile = imported.Current.BackgroundFile;
            try
            {
                imported.ImportPng([1, 2, 3]);
                throw new Exception("Invalid image imported");
            }
            catch (InvalidDataException) { Check(imported.Current.BackgroundFile == previousFile, "failed image import keeps previous appearance"); }
            foreach (var invalidRule in new[] { "[{\"Domain\":null,\"Selector\":\"article\"}]", "[{\"Domain\":\"[invalid\",\"Selector\":\"article\"}]" })
            {
                var invalidFile = Path.Combine(dir, "invalid-rules-" + Guid.NewGuid().ToString("N") + ".json");
                File.WriteAllText(invalidFile, invalidRule);
                var invalidStore = new SiteRuleStore(invalidFile);
                Check(invalidStore.LoadFailed && File.ReadAllText(invalidFile) == invalidRule, "malformed domain rules are preserved and do not crash startup");
            }
            try
            {
                imported.Save(imported.Current with
                {
                    SlideshowFolder = Path.Combine(dir, new string('x', 5000))
                });
                throw new Exception("Oversize settings written");
            }
            catch (InvalidDataException) { Check(imported.Current.BackgroundFile == previousFile, "appearance write limit matches read limit and preserves previous settings"); }
            var bookmark = Path.Combine(dir, "bookmarks.json");
            int requests = 0;
            using var form = new BrowserForm((uri, ct, vp) => { requests++; return Task.FromResult(full); }, bookmark) { ClientSize = new Size(1164, 812) };
            form.Show();
            Messages();
            Pump(form.NavigateForTest(full.Url));
            Check(Controls(form).OfType<Button>().Any(x => x.Text == "設定"), "normal toolbar has a settings entrance");
            Controls(form).OfType<Button>().Single(x => x.Name == "DisplaySettings").PerformClick();
            Messages();
            Check(Controls(form).OfType<Label>().Any(x => x.Text.StartsWith("設定 · TORB ") && x.Visible), "settings button opens the visible versioned settings panel");
            Check(new[] { "背景画像を選ぶ", "画像フォルダを選ぶ", "動画フォルダを選ぶ" }.All(text => Controls(form).OfType<Button>().Any(button => button.Text == text && button.Visible)), "all fixed-image, slideshow and video selectors are visible in the settings panel");
            Check(Controls(form).OfType<Label>().Any(x => x.Text == "DONE"), "input-like progress field replaced by English DONE status");
            Check(!Controls(form).OfType<ProgressBar>().Any(x => x.Visible), "no visible progress box resembles an input field");
            Call(form, "SelectSection", article.Selector);
            Check(requests == 1 && form.Reader.Text.Contains("読みたい本文") && !form.Reader.Text.Contains("RANKING"), "tag selection updates actual reader without another request");
            var ownRules = (SiteRuleStore)Field(form, "siteRules")!;
            Check(ownRules.Items.Count == 0, "clicking a tag never automatically saves its domain");
            Controls(form).OfType<Button>().Single(button => button.Name == "SaveCurrentSiteRule").PerformClick();
            Check(ownRules.Items.Count == 1, "settings save action persists selected domain and element");
            var appearance = (AppearanceStore)Field(form, "appearance")!;
            appearance.Save(appearance.Current with
            {
                Mode = "dark",
                SlideshowFolder = imageFolder,
                HoldSeconds = 1,
                FadeSeconds = .2
            });
            Call(form, "ReloadBackground");
            Call(form, "ApplyAppearance");
            Messages();
            Check(form.Reader.TransparentBackdrop, "wallpaper enables transparent native reader backdrop");
            Check(form.Reader.ForeColor.GetBrightness() > .7 && form.Reader.BackColor.GetBrightness() < .3, "dark theme reaches actual reader foreground and background");
            Check(!form.Reader.Rtf!.Contains("\\highlight1"), "wallpaper reading removes opaque RTF background highlights");
            var first = (Bitmap)Field(form, "backgroundImage")!;
            var initial = first.GetPixel(1, first.Height - 2).ToArgb();
            var time = System.Diagnostics.Stopwatch.StartNew();
            while (time.ElapsedMilliseconds < 1600)
            {
                Messages();
                Thread.Sleep(5);
            }
            var afterPixel = ((Bitmap)Field(form, "backgroundImage")!).GetPixel(1, 200).ToArgb();
            Check(afterPixel != initial, "slideshow advances through real UI timer with configured fade");
            var all = Controls(form).OfType<Button>().Single(x => x.Name == "ToggleReadingPriority");
            all.PerformClick();
            Check(!form.Reader.Visible, "one-touch background priority hides text layer");
            all.PerformClick();
            Check(form.Reader.Visible && form.Reader.Text.Contains("読みたい本文"), "one-touch reading priority restores current article");
            var rendered = (RtfPage)Field(form, "rendered")!;
            var link = rendered.Links.Single();
            var rect = form.Reader.SegmentBounds(link, form.Reader.GetLineFromCharIndex(link.Start));
            var point = new Point(rect.Left + Math.Max(1, rect.Width / 2), rect.Top + rect.Height / 2);
            Check(form.Reader.HitTestLink(point)?.Url == link.Url, "native hit testing remains aligned over an animated transparent backdrop");
            var menu = new ContextMenuStrip();
            menu.Items.Add("背景メニュー");
            Call(form, "ThemeMenu", menu);
            Check(menu.Renderer.GetType().Name == "ThemeMenuRenderer", "popup menu uses wallpaper-aware translucent renderer");
            menu.Dispose();
            Directory.CreateDirectory(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Verification")));
            using (var screenshot = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(screenshot, new Rectangle(Point.Empty, screenshot.Size));
                screenshot.Save(Path.Combine(AppContext.BaseDirectory, "../../../../Verification/theme-dark-slideshow.png"));
            }
            var persisted = new AppearanceStore(Path.Combine(dir, "appearance"));
            Check(persisted.Current.Mode == "dark" && persisted.Current.SlideshowFolder == imageFolder, "appearance and explicit folder selection survive restart");
            form.Close();
            HttpReviewChecks(dir);
            var brokenDir = Path.Combine(dir, "broken");
            Directory.CreateDirectory(brokenDir);
            var brokenFile = Path.Combine(brokenDir, "bookmarks.json");
            File.WriteAllText(brokenFile, "corrupt original");
            using var broken = new BrowserForm((uri, ct, vp) => Task.FromResult(full), brokenFile);
            broken.Show();
            Messages();
            Pump(broken.NavigateForTest(full.Url));
            Call(broken, "AddBookmark");
            Check(File.ReadAllText(brokenFile) == "corrupt original", "bookmark action preserves corrupt original without crashing the UI");
            broken.Close();
        }
        finally { Directory.Delete(dir, true); }
    }
    static void HttpReviewChecks(string directory)
    {
        var reviewDirectory = Path.Combine(directory, "http-review");
        Directory.CreateDirectory(reviewDirectory);
        const string html = "<title>Review</title><main>HTTPS article<a href='http://legacy.example/link'>legacy</a></main><img src='http://images.example/a.png'>";
        HttpReferenceReviewRequiredException review;
        try
        {
            PageParser.Parse(html, "https://example.com/review");
            throw new Exception("Review was bypassed");
        }
        catch (HttpReferenceReviewRequiredException detected) { review = detected; }
        Check(review.References.Count == 2 && review.References.Contains("http://legacy.example/link") && review.References.Contains("http://images.example/a.png"), "review exposes every detected HTTP URL");
        using (var dialog = new HttpReferenceReviewForm(review, ThemePalette.For("dark")))
        {
            Check(review.References.All(url => dialog.ReferenceList.Text.Contains(url)), "confirmation lists the actual detected URLs");
            Check(dialog.AcceptButton == dialog.DeclineButton && dialog.CancelButton == dialog.DeclineButton, "Enter, Escape and close default to declining");
            dialog.Shown += (_, _) => dialog.BeginInvoke((Action)(() => dialog.ApproveButton.PerformClick()));
            Check(dialog.ShowDialog() == DialogResult.OK, "real confirmation dialog approval returns OK");
        }
        using (var dialog = new HttpReferenceReviewForm(review, ThemePalette.For("light")))
        {
            dialog.Shown += (_, _) => dialog.BeginInvoke((Action)(() => dialog.DeclineButton.PerformClick()));
            Check(dialog.ShowDialog() == DialogResult.Cancel, "real confirmation dialog decline returns Cancel");
        }
        var approved = review.ApproveCurrentPage();
        Check(Body(approved).Contains("HTTPS article") && approved.HttpReferencesApproved, "explicit approval renders the inspected HTTPS article");
        Check(PageSections.Select(approved, "main").Spans.Count > 0, "tag selection preserves approval for the same captured document");
        Check(!UrlPolicy.Allowed(new Uri("http://legacy.example/link")), "approval does not enable HTTP navigation or resource requests");
        try
        {
            PageParser.Parse(html, "https://example.com/review");
            throw new Exception("Approval persisted");
        }
        catch (HttpReferenceReviewRequiredException) { Check(true, "reloading requires a fresh review; no site-wide approval is saved"); }
        using var browser = new BrowserForm((uri, token, size) => Task.FromResult(PageParser.Parse(uri.AbsolutePath == "/clean" ? "<p>new clean response</p>" : html, uri.AbsoluteUri)), Path.Combine(reviewDirectory, "bookmarks.json"));
        browser.Show();
        Messages();
        var confirmations = 0;
        browser.ConfirmHttpReferencesForTests = current => { confirmations++; return false; };
        Pump(browser.NavigateForTest("https://example.com/review"));
        Check(confirmations == 1 && !browser.Reader.Text.Contains("HTTPS article") && browser.FeedbackText.Contains("遮断"), "normal navigation shows review and decline keeps the article withheld");
        browser.ConfirmHttpReferencesForTests = current => { confirmations++; return true; };
        Pump(browser.NavigateForTest("https://example.com/review"));
        Check(confirmations == 2 && browser.Reader.Text.Contains("HTTPS article"), "normal navigation approval displays the inspected article exactly once");
        browser.ConfirmHttpReferencesForTests = current => { Pump(browser.NavigateForTest("https://example.com/clean")); return true; };
        Pump(browser.NavigateForTest("https://example.com/review"));
        Check(browser.Reader.Text.Contains("new clean response") && !browser.Reader.Text.Contains("HTTPS article"), "a newer navigation prevents an old review approval from replacing current content");
        browser.Close();
    }
    static void Video()
    {
        Application.EnableVisualStyles();
        var folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Tests/Fixtures"));
        var seen = new HashSet<string>();
        var colors = new HashSet<string>();
        int frames = 0;
        string? failure = null;
        using var video = new WindowsVideoPlaylist();
        video.Frame += bitmap => { using (bitmap) { frames++; if (video.CurrentFile != null) seen.Add(Path.GetFileName(video.CurrentFile)); var color = bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 2); if (color.R > 150 && color.B < 80) colors.Add("red"); if (color.B > 150 && color.R < 80) colors.Add("blue"); } };
        video.Failed += message => failure = message;
        video.Start(folder, false);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 7000 && colors.Count < 2 && failure == null)
        {
            Messages();
            Thread.Sleep(5);
        }
        Check(failure == null, "Windows media codecs open local MP4 fixtures");
        Check(frames >= 3, "video delivers actual decoded frames");
        Check(colors.SetEquals(new[] { "red", "blue" }), "actual decoded pixels show both videos in the playlist");
        Check(seen.Contains("01-red.mp4") && seen.Contains("02-blue.mp4"), "video end advances to the next file");
        video.Stop();
        var before = frames;
        watch.Restart();
        while (watch.ElapsedMilliseconds < 350)
        {
            Messages();
            Thread.Sleep(5);
        }
        Check(frames == before, "stopping background video releases playback and frame events");
        video.StartFile(Path.Combine(folder, "01-red.mp4"));
        watch.Restart();
        while (watch.ElapsedMilliseconds < 3500 && frames < before + 5)
        {
            Messages();
            Thread.Sleep(5);
        }
        Check(frames >= before + 5 && Path.GetFileName(video.CurrentFile) == "01-red.mp4", "single-video source produces actual frames through the normal codec path");
        video.SetPaused(true);
        before = frames;
        video.SetVisualEnabled(false);
        video.SetVisualEnabled(true);
        watch.Restart();
        while (watch.ElapsedMilliseconds < 300)
        {
            Messages();
            Thread.Sleep(5);
        }
        Check(frames == before && video.IsPaused, "visual toggle does not resume a paused video");
        video.SetMuted(false);
        Check(!video.IsMuted, "active local player can enable its own audio without system volume changes");
        video.SetMuted(true);
        video.SetPaused(false);
        watch.Restart();
        while (watch.ElapsedMilliseconds < 2000 && frames == before)
        {
            Messages();
            Thread.Sleep(5);
        }
        Check(video.IsMuted && frames > before, "muting and resuming the same player preserves playback");
        video.Stop();

    }
    static double Contrast(Color a, Color b)
    {
        static double L(Color c)
        {
            static double F(double v) => v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
            return .2126 * F(c.R / 255d) + .7152 * F(c.G / 255d) + .0722 * F(c.B / 255d);
        }
        var x = L(a);
        var y = L(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
}
