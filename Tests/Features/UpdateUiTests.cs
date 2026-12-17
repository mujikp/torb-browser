using TORB;
using System.Drawing.Imaging;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;

internal static class UpdateUiTests
{
    private static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wparam, IntPtr lparam);
    private delegate bool VisitWindow(IntPtr window, IntPtr state);
    [DllImport("user32.dll")] private static extern bool EnumWindows(VisitWindow visit, IntPtr state);
    private static int passed;
    private static object? Field(object value, string name) => value.GetType().GetField(name, Flags)!.GetValue(value);
    private static object? Call(object value, string name, params object?[] args) => value.GetType().GetMethod(name, Flags)!.Invoke(value, args);
    private static IEnumerable<Control> Controls(Control parent) => parent.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(Controls(child)));
    private static void Check(bool valid, string name)
    {
        if (!valid)
            throw new Exception(name);
        passed++;
        Console.WriteLine("PASS " + name);
    }
    private static void Wait(Func<bool> ready, int maximum = 10000)
    {
        var clock = Stopwatch.StartNew();
        while (!ready() && clock.ElapsedMilliseconds < maximum)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
        Check(ready(), "asynchronous operation completed within deadline");
    }
    private static void Pump(Task task)
    {
        Wait(() => task.IsCompleted);
        task.GetAwaiter().GetResult();
    }
    private static Button Button(BrowserForm browser, string name)
    {
        if (name.StartsWith("ToggleBackground"))
            Call(browser, "SelectToolTab", true);
        if (name.StartsWith("TogglePage"))
            Call(browser, "SelectToolTab", false);
        return Controls(browser).OfType<Button>().Single(item => item.Name == name);
    }
    internal static void Run()
    {
        Application.EnableVisualStyles();
        string root = Path.Combine(Path.GetTempPath(), "TORB-update-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Exception? failure = null;
            using var host = new Form { ShowInTaskbar = false, WindowState = FormWindowState.Minimized };
            host.Shown += (_, _) => host.BeginInvoke(() =>
            {
                try
                {
                    Execute(root);
                }
                catch (Exception error) { failure = error; }
                finally { host.Close(); }
            });
            Application.Run(host);
            if (failure != null)
                throw failure;
            Console.WriteLine($"RESULT {passed} update UI checks passed on private non-input desktop");
        }
        finally { Directory.Delete(root, true); }
    }
    private static void Execute(string root)
    {
        const string html = "<title>Test Article</title><meta property='og:site_name' content='Example News'><article><a href='/before'>BEFORE</a><p><a href='/image-link'><img src='/media.png' alt='sample'></a></p><video src='/media.mp4'></video><p><a href='/after'>AFTER</a></p></article>";
        var page = PageParser.Parse(html, "https://example.com/article");
        using var fake = new FakeSocks();
        using var transport = new TorWebClient(fake.Port, fake.RootCertificate);
        byte[] png;
        using (var image = new Bitmap(80, 40))
        {
            using (var drawing = Graphics.FromImage(image))
                drawing.Clear(Color.OrangeRed);
            using var data = new MemoryStream();
            image.Save(data, ImageFormat.Png);
            png = data.ToArray();
        }
        string fixtures = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Tests/Fixtures"));
        fake.MediaResponse = path => path == "/media.png" ? new("image/png", png) : path == "/media.mp4" ? new("video/mp4", File.ReadAllBytes(Path.Combine(fixtures, "01-red.mp4"))) : null;
        var navigations = new List<string>();
        using var form = new BrowserForm((uri, token, viewport) => { navigations.Add(uri.AbsoluteUri); return Task.FromResult(PageParser.Parse(html, uri.AbsoluteUri)); }, Path.Combine(root, "bookmarks.json")) { ClientSize = new Size(1164, 812) };
        form.PageMediaTransportForTests = transport;
        form.Show();
        Pump(form.NavigateForTest(page.Url));
        var appearance = (AppearanceStore)Field(form, "appearance")!;
        Check(!appearance.Current.ShowPageImages && !appearance.Current.ShowPageVideos && fake.Requests.Count == 0, "page media defaults OFF and makes no subresource requests");
        Check(page.Spans.Count(span => span.Media?.Kind == PageMediaKind.Image) == 1 && page.Spans.Count(span => span.Media?.Kind == PageMediaKind.Video) == 1, "HTML media spans are not duplicated by paragraph breaks");
        Button(form, "DisplaySettings").PerformClick();
        var preview = Controls(form).OfType<Label>().Single(item => item.Name == "CurrentSiteRulePreview");
        Check(preview.Text.Contains("Example News") && preview.Text.Contains("example.com") && preview.Text.Contains("保存"), "settings identify site, domain and save target");
        Check(!Button(form, "SaveCurrentSiteRule").Enabled && !Button(form, "RemoveSavedSiteRule").Enabled, "save and remove are disabled without an eligible selection");
        Check(Controls(form).OfType<Button>().Any(button => button.Text == "動画ファイルを選ぶ"), "settings provide a single local video picker");
        Button(form, "CloseSettings").PerformClick();
        Check(!Controls(form).Single(item => item.Name == "SettingsPanel").Visible, "settings close button hides its own panel");

        using (var wallpaper = new Bitmap(100, 100))
        {
            using (var graphics = Graphics.FromImage(wallpaper))
                graphics.Clear(Color.FromArgb(40, 90, 150));
            using var data = new MemoryStream();
            wallpaper.Save(data, ImageFormat.Png);
            appearance.ImportPng(data.ToArray());
        }
        Call(form, "ReloadBackground");
        Call(form, "ApplyAppearance");
        Application.DoEvents();
        form.Reader.Refresh();
        var reader = form.Reader;
        string rtf = reader.Rtf!;
        int glyphs = reader.GlyphRasterCount, frames = reader.BufferedFrameCount;
        for (int i = 0; i < 12; i++)
        {
            Call(form, "InvalidateBackdrop");
            reader.Refresh();
        }
        Check(reader.GlyphRasterCount == glyphs && reader.BufferedFrameCount >= frames + 12 && reader.Rtf == rtf, "background-only frames reuse native glyphs and RTF while presenting one buffered composite");
        using (var shot = new Bitmap(reader.Width, reader.Height))
        {
            reader.DrawToBitmap(shot, reader.ClientRectangle);
            Check(Near(shot.GetPixel(shot.Width - 24, shot.Height - 20), Color.FromArgb(40, 90, 150)), "background fills empty reader below text without an opaque frame");
        }
        var feedback = Controls(form).Single(item => item.Name == "LoadingFeedback");
        var badge = Controls(feedback).OfType<Label>().Single(item => item.Text == "DONE");
        var detail = Controls(feedback).OfType<Label>().Single(item => item != badge);
        Check(feedback.Width <= 720 && detail.Left - badge.Right is >= 0 and < 25, "English and Japanese status remain adjacent in a compact group");
        foreach (var size in new[] { new Size(800, 540), new Size(1400, 900) })
        {
            form.ClientSize = size;
            Application.DoEvents();
            using var surface = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
            using (var graphics = Graphics.FromImage(surface))
                form.DrawBackdrop(graphics, form.ClientRectangle);
            Check(Near(surface.GetPixel(1, 1), Color.FromArgb(40, 90, 150)) && Near(surface.GetPixel(surface.Width - 2, surface.Height - 2), Color.FromArgb(40, 90, 150)), "single root canvas covers both client corners at " + size);
        }
        form.ClientSize = new Size(1164, 812);
        Application.DoEvents();
        Button(form, "ToggleBackgroundImages").PerformClick();
        Check(!appearance.Current.ShowBackgroundImages && appearance.Current.ShowBackgroundVideos && appearance.Current.IsBackgroundMuted, "background image toggle is independent of video and audio");
        var imageAppearance = appearance.Current;
        appearance.Save(imageAppearance with
        {
            BackgroundFile = null,
            SlideshowFolder = null,
            VideoFile = Path.Combine(fixtures, "01-red.mp4")
        });
        Call(form, "ReloadBackground");
        Call(form, "ApplyAppearance");
        Check(!Button(form, "ToggleBackgroundImages").Visible && Button(form, "ToggleBackgroundVideos").Visible && Button(form, "ToggleBackgroundAudio").Visible, "video background exposes only video and audio controls");
        Button(form, "ToggleBackgroundAudio").PerformClick();
        Check(!appearance.Current.IsBackgroundMuted && !((WindowsVideoPlaylist)Field(form, "videoPlayer")!).IsMuted && !appearance.Current.ShowBackgroundImages, "audio toggle only changes this application's player mute preference");
        Button(form, "ToggleBackgroundAudio").PerformClick();
        appearance.Save(imageAppearance with
        {
            ShowBackgroundImages = true
        });
        Call(form, "ReloadBackground");
        Call(form, "ApplyAppearance");
        Check(Button(form, "ToggleBackgroundImages").Visible && !Button(form, "ToggleBackgroundVideos").Visible && !Button(form, "ToggleBackgroundAudio").Visible, "image background exposes no inactive video or audio toggles");
        VerifyToolTabs(form);
        VerifyScopeMenu(form, navigations);

        Button(form, "TogglePageVideos").PerformClick();
        var videos = reader.Parent!.Controls.OfType<PageVideoView>().ToArray();
        Check(videos.Length == 1 && fake.Requests.Count == 0, "video display adds an inline player without fetching or playing its source");
        var video = videos[0];
        Check(video.Bounds.Width > 0 && video.Bounds.Height > 0 && video.Parent == reader.Parent, "video player uses native inline object geometry");
        video.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().First().PerformClick();
        Wait(() => Field(video, "localFile") != null);
        string temporaryVideo = (string)Field(video, "localFile")!;
        Check(File.Exists(temporaryVideo) && Path.GetFileName(Path.GetDirectoryName(temporaryVideo)!).StartsWith("TORB-media-"), "explicit play downloads into an owned bounded local cache");
        Button(form, "TogglePageImages").PerformClick();
        Wait(() => ((RtfPage)Field(form, "rendered")!).Media!.Any(region => region.Kind == PageMediaKind.Image));
        Check(reader.Parent!.Controls.OfType<PageVideoView>().Single() == video && (string?)Field(video, "localFile") == temporaryVideo, "enabling page images retains the active video instance and file");
        appearance.Save(appearance.Current with
        {
            Mode = "dark"
        });
        Call(form, "ApplyAppearance");
        Check(video.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().All(button => button.ForeColor == ThemePalette.For("dark").Text), "dark mode reaches inline media controls without restarting playback");
        var rendered = (RtfPage)Field(form, "rendered")!;
        Button(form, "DisplaySettings").PerformClick();
        Wait(() => ((RtfPage)Field(form, "rendered")!).Media!.Where(region => region.Kind == PageMediaKind.Video).All(region => region.Width <= reader.ClientSize.Width));
        Check(reader.Parent!.Controls.OfType<PageVideoView>().Single() == video, "viewport resize reflows inline media while keeping the active video instance");
        Button(form, "CloseSettings").PerformClick();
        Wait(() => ((RtfPage)Field(form, "rendered")!).Media!.Single(region => region.Kind == PageMediaKind.Video).Width == 720);
        rendered = (RtfPage)Field(form, "rendered")!;
        Check(reader.Text == rendered.PlainText, "native WMF object character offsets exactly match renderer plain text: native=" + reader.Text.Replace("\n", "[LF]") + "; renderer=" + rendered.PlainText.Replace("\n", "[LF]"));
        Check(rendered.Links.All(link => link.Length == 1 || reader.Text.Substring(link.Start, link.Length) is "BEFORE" or "AFTER"), "link offsets before and after native inline media remain exact");
        foreach (float zoom in new[] { .8f, 1f, 1.5f })
        {
            reader.ZoomFactor = zoom;
            var link = rendered.Links.First();
            reader.Select(link.Start, 0);
            reader.ScrollToCaret();
            Application.DoEvents();
            var bounds = reader.SegmentBounds(link, reader.GetLineFromCharIndex(link.Start));
            Check(bounds.Width > 0 && reader.HitTestLink(new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2))?.Url == link.Url, "native link hit remains aligned with media at zoom " + zoom);
        }
        Button(form, "TogglePageImages").PerformClick();
        Check(reader.Parent!.Controls.OfType<PageVideoView>().Single() == video && appearance.Current.ShowPageVideos, "disabling images does not destroy the video instance");
        Button(form, "TogglePageVideos").PerformClick();
        Wait(() => !File.Exists(temporaryVideo));
        Check(!reader.Parent!.Controls.OfType<PageVideoView>().Any() && !appearance.Current.ShowPageImages, "video OFF removes player and its owned temporary file");
        Button(form, "TogglePageImages").PerformClick();
        Wait(() => ((RtfPage)Field(form, "rendered")!).Media!.Any(region => region.Kind == PageMediaKind.Image));
        var imageLink = ((RtfPage)Field(form, "rendered")!).Links.Single(link => link.Length == 1);
        var imageBounds = reader.SegmentBounds(imageLink, reader.GetLineFromCharIndex(imageLink.Start));
        Check(imageBounds.Width > 0 && imageBounds.Height >= 35, "linked image uses the native full image hit area");
        var imageCenter = new Point(imageBounds.Left + imageBounds.Width / 2, imageBounds.Top + imageBounds.Height / 2);
        Check(reader.CursorAt(imageCenter) == Cursors.Hand, "linked image cursor agrees with native activation region");
        int beforeNavigation = navigations.Count;
        var packed = (IntPtr)((imageCenter.Y << 16) | (imageCenter.X & 0xffff));
        SendMessage(reader.Handle, 0x0201, (IntPtr)1, packed);
        Check(reader.PressedLink?.Url == imageLink.Url && reader.SelectionStart == imageLink.Start && reader.SelectionLength == imageLink.Length, "mouse press uses native focus and selection for visible feedback");
        SendMessage(reader.Handle, 0x0202, IntPtr.Zero, packed);
        Check(navigations.Count == beforeNavigation + 1 && navigations[^1] == "https://example.com/image-link", "actual mouse messages on inline image reach browser navigation exactly once");
        Button(form, "TogglePageImages").PerformClick();
        Pump(form.ClosePageMediaForTests());
        var output = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Verification"));
        Directory.CreateDirectory(output);
        Button(form, "DisplaySettings").PerformClick();
        Application.DoEvents();
        using (var screenshot = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(screenshot, new Rectangle(Point.Empty, screenshot.Size));
            screenshot.Save(Path.Combine(output, "update-0.2.2-ui.png"));
        }
        Button(form, "TogglePageVideos").PerformClick();
        var closingVideo = reader.Parent!.Controls.OfType<PageVideoView>().Single();
        closingVideo.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().First().PerformClick();
        Wait(() => Field(closingVideo, "localFile") != null);
        string closingFile = (string)Field(closingVideo, "localFile")!;
        form.Close();
        Wait(() => form.IsDisposed);
        Check(!File.Exists(closingFile) && !Directory.Exists(Path.GetDirectoryName(closingFile)!), "normal browser close with an active page video removes its owned file and directory");
    }
    private static void VerifyToolTabs(BrowserForm form)
    {
        Check(!Controls(form).Any(control => control.Text.StartsWith("表示範囲:") || control is Button && control.Text == "ページ全体"), "redundant range label and ambiguous full-page button are absent");
        Call(form, "SelectToolTab", false);
        Check(Controls(form).Single(control => control.Name == "PageTools").Visible && !Controls(form).Single(control => control.Name == "BackgroundTools").Visible && Button(form, "SelectReadingScope").Text == "読む範囲 ▾", "page tab contains a clearly named scope selector");
        foreach (var width in new[] { 800, 1164 })
        {
            form.ClientSize = new Size(width, 812);
            Application.DoEvents();
            foreach (bool background in new[] { false, true })
            {
                Call(form, "SelectToolTab", background);
                Application.DoEvents();
                var panel = Controls(form).Single(control => control.Name == (background ? "BackgroundTools" : "PageTools"));
                Check(panel.Height <= 34 && panel.Controls.Cast<Control>().Where(control => control.Visible).All(control => panel.ClientRectangle.Contains(control.Bounds)), "selected tool tab fits one compact row at width " + width);
            }
            var header = Controls(form).Single(control => control.Name == "ReaderToolTabs");
            Check(header.Height <= 40 && header.Controls.Cast<Control>().All(control => header.ClientRectangle.Contains(control.Bounds)), "tabs and adjacent status fit the compact header at width " + width);
        }
        var logo = Controls(form).Single(control => control.Name == "BrandLogo");
        using var logoImage = new Bitmap(logo.Width, logo.Height);
        logo.DrawToBitmap(logoImage, logo.ClientRectangle);
        Check(logoImage.GetPixel(logo.Width / 2, logo.Height / 4).B > 90 && logoImage.GetPixel(logo.Width / 2, logo.Height / 4).R < 150, "toolbar logo white fill reveals the synthetic blue background");
        form.ClientSize = new Size(1164, 812);
        Call(form, "SelectToolTab", false);
        Application.DoEvents();
    }
    private static void VerifyScopeMenu(BrowserForm form, List<string> navigations)
    {
        ContextMenuStrip Open()
        {
            Button(form, "SelectReadingScope").PerformClick();
            Application.DoEvents();
            ContextMenuStrip? menu = null;
            EnumWindows((window, _) => { if (Control.FromHandle(window) is ContextMenuStrip { Name: "ReadingScopeMenu", Visible: true } current) menu = current; return true; }, IntPtr.Zero);
            Check(menu != null, "actual scope button opens the tag table of contents");
            return menu!;
        }
        int requests = navigations.Count;
        var selected = Open();
        selected.Items.OfType<ToolStripMenuItem>().First(item => item.Text?.Contains("article") == true).PerformClick();
        selected.Close();
        Application.DoEvents();
        Check(((TextPage)Field(form, "page")!).SelectedSelector != null, "selecting an actual tag menu item reaches the normal partial-view handler");
        var entire = Open();
        ((ToolStripMenuItem)entire.Items[0]).PerformClick();
        entire.Close();
        Application.DoEvents();
        Check(((TextPage)Field(form, "page")!).SelectedSelector == null && navigations.Count == requests, "show entire page returns to the captured whole HTML without a new request");
        var tab = Button(form, "PageToolsTab");
        typeof(Control).GetMethod("OnKeyDown", Flags)!.Invoke(tab, [new KeyEventArgs(Keys.Right)]);
        Check(Controls(form).Single(control => control.Name == "BackgroundTools").Visible && (bool)Field(Button(form, "BackgroundToolsTab"), "IsSelectedTab")!, "keyboard right arrow selects the background tab and its visible selection underline");
        Call(form, "SelectToolTab", false);
    }
    private static bool Near(Color actual, Color expected) => Math.Abs(actual.R - expected.R) <= 2 && Math.Abs(actual.G - expected.G) <= 2 && Math.Abs(actual.B - expected.B) <= 2;
}
