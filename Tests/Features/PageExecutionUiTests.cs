using TORB;
using System.Diagnostics;
using System.Reflection;

internal static class PageExecutionUiTests
{
    private const BindingFlags FLAGS = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int passed;
    private static object? Field(object target, string name) => target.GetType().GetField(name, FLAGS)!.GetValue(target);
    private static IEnumerable<Control> Controls(Control parent) => parent.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(Controls(child)));
    private static Button Button(BrowserForm form, string name) => Controls(form).OfType<Button>().Single(button => button.Name == name);
    private static void Check(bool isValid, string message)
    {
        if (!isValid)
            throw new Exception(message);
        passed++;
        Console.WriteLine("PASS " + message);
    }
    private static void Wait(Func<bool> complete)
    {
        var clock = Stopwatch.StartNew();
        while (!complete() && clock.ElapsedMilliseconds < 10000)
        {
            Application.DoEvents();
            Thread.Sleep(3);
        }
        Check(complete(), "page option operation completes within its deadline");
    }
    internal static void Run()
    {
        Application.EnableVisualStyles();
        string folder = Path.Combine(Path.GetTempPath(), "TORB-page-options-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        Exception? failure = null;
        try
        {
            using var host = new Form { WindowState = FormWindowState.Minimized, ShowInTaskbar = false };
            host.Shown += (_, _) => host.BeginInvoke(() => { try { Execute(folder); } catch (Exception error) { failure = error; } finally { host.Close(); } });
            Application.Run(host);
            if (failure != null)
                throw failure;
            Console.WriteLine($"RESULT {passed} CSS/JS toolbar, cancellation and media-isolation checks passed on private desktop");
        }
        finally { Directory.Delete(folder, true); }
    }
    private static void Execute(string folder)
    {
        const string html = "<title>Options</title><style>#article{color:rgb(230,20,40);font-size:24px}</style><p id='article'>ORIGINAL</p><img src='https://images.example/original.png' alt='image'><script>document.getElementById('article').textContent='INLINE-JS';</script>";
        int requests = 0;
        using var socks = new FakeSocks();
        using var transport = new TorWebClient(socks.Port, socks.RootCertificate);
        using var form = new BrowserForm((uri, token, viewport) => { requests++; return Task.FromResult(PageParser.Parse(html, uri.AbsoluteUri)); }, Path.Combine(folder, "bookmarks.json")) { ClientSize = new Size(900, 700) };
        form.PageMediaTransportForTests = transport;
        form.Show();
        var navigate = form.NavigateForTest("https://example.com/options");
        Wait(() => navigate.IsCompleted);
        navigate.GetAwaiter().GetResult();
        Button(form, "SiteToolsTab").PerformClick();
        Check(Button(form, "TogglePageCss").Visible && Button(form, "TogglePageScripts").Visible && Button(form, "TogglePageCss").Text == "CSS OFF" && Button(form, "TogglePageScripts").Text == "JS OFF", "site tab exposes separate initially-OFF CSS and JS controls");
        Button(form, "TogglePageCss").PerformClick();
        Wait(() => !form.IsLoading);
        Check(((TextPage)Field(form, "page")!).IsCssEnabled && form.Reader.Rtf!.Contains("\\red230\\green20\\blue40"), "actual CSS button changes native rendered text color");
        Button(form, "TogglePageScripts").PerformClick();
        Wait(() => !form.IsLoading);
        Check(form.Reader.Text.Contains("INLINE-JS") && ((TextPage)Field(form, "page")!).IsScriptEnabled, "actual JS button executes inline content and displays its result");
        Button(form, "PageToolsTab").PerformClick();
        Button(form, "TogglePageImages").PerformClick();
        Application.DoEvents();
        Check(socks.Requests.Count == 0, "CSS/JS snapshot mode never fetches even original image references through native media controls");
        Button(form, "SiteToolsTab").PerformClick();
        Button(form, "TogglePageScripts").PerformClick();
        Wait(() => !form.IsLoading);
        Check(form.Reader.Text.Contains("ORIGINAL") && Button(form, "TogglePageScripts").Text == "JS OFF", "JS OFF restores the captured original without another page request");
        Button(form, "TogglePageCss").PerformClick();
        Wait(() => !form.IsLoading);
        Check(!((TextPage)Field(form, "page")!).IsCssEnabled && requests == 1, "CSS OFF restores normal rendering without fetching the page");
        for (int index = 0; index < 6; index++)
            Button(form, "TogglePageScripts").PerformClick();
        Wait(() => !form.IsLoading);
        Application.DoEvents();
        Check(Button(form, "TogglePageScripts").Text == "JS OFF" && form.Reader.Text.Contains("ORIGINAL") && !((TextPage)Field(form, "page")!).IsScriptEnabled, "rapid ON/OFF cannot let an older JS result overwrite the final OFF state");
        foreach (int width in new[] { 800, 1164 })
        {
            form.ClientSize = new Size(width, 700);
            Application.DoEvents();
            var header = Controls(form).Single(control => control.Name == "ReaderToolTabs");
            var tools = Controls(form).Single(control => control.Name == "SiteTools");
            Check(header.Controls.Cast<Control>().All(control => header.ClientRectangle.Contains(control.Bounds)) && tools.Height <= 34, "all three tabs and site controls fit compactly at width " + width);
        }
        form.Close();
        using var restarted = new BrowserForm((uri, token, viewport) => Task.FromResult(PageParser.Parse(html, uri.AbsoluteUri)), Path.Combine(folder, "bookmarks.json"));
        Check(!(bool)Field(restarted, "isPageCssEnabled")! && !(bool)Field(restarted, "isPageScriptEnabled")!, "restarting never persists a site script execution permission");
    }
}
