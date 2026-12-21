using TORB;
using System.Diagnostics;

internal static class BrowserRuntimeTests
{
    private static int passed;
    private static void Check(bool valid, string name)
    {
        if (!valid) throw new Exception(name);
        Console.WriteLine("PASS " + name); passed++;
    }
    private static TextPage Page(string name) => PageParser.Parse($"<title>{name}</title><nav>MENU</nav><main id='content'><p>{name}</p></main>", "https://example.com/" + name);
    internal static async Task Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "TORB-runtime-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await VerifyNavigation(root);
            await VerifyTabs(root);
            await VerifyPermissions(Path.Combine(root, "permissions"));
            await VerifyDeadline(Path.Combine(root, "deadline"));
            await VerifyReview(Path.Combine(root, "review"));
            await VerifyPreparationErrors(Path.Combine(root, "preparation-errors"));
            await VerifyExecution(Path.Combine(root, "execution"));
            await VerifyConnection(Path.Combine(root, "connection"));
            await VerifyConnectionRace(Path.Combine(root, "connection-race"));
            Check(!Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Any(file => Path.GetExtension(file) is ".html" or ".htm"), "runtime never stores page HTML");
            Console.WriteLine($"RESULT {passed} browser runtime integration checks passed");
        }
        finally { Directory.Delete(root, true); }
    }
    private static async Task VerifyPermissions(string root)
    {
        const string html = """
            <link rel="stylesheet" href="/main.css"><img src="/first.png">
            <script src="https://static.example.com/app.js"></script><video src="/movie.mp4"></video>
            """;
        await using var runtime = new BrowserRuntime(new BrowserStorage(root), (uri, _) =>
            Task.FromResult(PageParser.Parse(uri.AbsolutePath == "/content" ? html : "<p>Other page</p>", uri.AbsoluteUri)));
        await runtime.NavigateAsync("https://example.com/content");
        var resources = runtime.ActiveTab.Resources!;
        Check(resources.Files.Count == 4 && runtime.Options == new PageExecutionOptions(),
            "OFF still discovers script, stylesheet, image and video without fetching resource files");
        var grant = new Dictionary<string, bool?> { ["example.com"] = true };
        resources.Apply(grant, false);
        var enabled = resources.EnableGranted(runtime.Options, runtime.Storage.Appearance.Current, grant.Keys);
        await runtime.SetExecutionAsync(enabled, fromPermission: true);
        Check(runtime.Options == new PageExecutionOptions(true, false) && resources.AutoImages && resources.AutoVideos &&
            !resources.Allows(new Uri("https://static.example.com/app.js"), "JS"),
            "permission activates only requested types and leaves unapproved scripts off");
        await runtime.NavigateAsync("https://example.com/other");
        Check(runtime.Options == new PageExecutionOptions() && runtime.ActiveTab.Resources!.Choice("example.com") == null,
            "one-page loading never changes the next page's switches or grants");
        runtime.Storage.Domains.Save(grant);
        await runtime.NavigateAsync("https://example.com/content");
        Check(runtime.Options == new PageExecutionOptions(true, false) && runtime.ActiveTab.Resources!.AutoImages,
            "saved permission loads matching files even when startup preferences are OFF");
        await runtime.SetExecutionAsync(new(false, false));
        Check(runtime.Options == new PageExecutionOptions(), "manual OFF still works on the permitted page");
        await runtime.NavigateAsync("https://example.com/other");
        Check(runtime.Options == new PageExecutionOptions() && !runtime.ActiveTab.Resources!.AutoImages,
            "saved grant does not activate features where the document has no matching resources");
    }
    private static async Task VerifyTabs(string root)
    {
        var late = new TaskCompletionSource<TextPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var runtime = new BrowserRuntime(new BrowserStorage(root), (uri, _) =>
            uri.AbsolutePath == "/slow" ? late.Task : Task.FromResult(Page(uri.AbsolutePath[1..])));
        var first = runtime.ActiveTab;
        await runtime.NavigateAsync("https://example.com/first");
        await runtime.NavigateAsync("https://example.com/second");
        await runtime.SetExecutionAsync(new(true, true));
        runtime.SelectSection("#content");
        first.ScrollOffset = 450;
        var pending = runtime.NavigateAsync("https://example.com/slow");
        runtime.AddTab();
        var second = runtime.ActiveTab;
        Check(!runtime.CanGoBack && runtime.CurrentPage == null && !runtime.Options.IsCssEnabled, "new tab starts with separate history and options");
        await runtime.NavigateAsync("https://example.com/third");
        late.SetResult(Page("late"));
        await pending;
        Check(runtime.CurrentPage?.Title == "third" && !runtime.CanGoBack, "old response cannot overwrite a different tab");
        runtime.SwitchTab(first);
        Check(runtime.CurrentPage?.SelectedSelector == "#content" && runtime.ActiveTab.ScrollOffset == 450 && runtime.Options.IsScriptEnabled, "tab preserves section, scroll and script state");
        await runtime.GoBackAsync();
        runtime.SwitchTab(second);
        Check(runtime.CurrentPage?.Title == "third" && !runtime.CanGoForward, "history navigation stays in its tab");
        runtime.CloseTab(second);
        Check(runtime.ActiveTab == first && runtime.CanGoForward, "closing active tab returns to retained history");
        runtime.CloseTab(first);
        Check(runtime.Tabs.Count == 1 && runtime.CurrentPage == null, "closing last tab leaves an empty page");
    }
    private static async Task VerifyPreparationErrors(string root)
    {
        string nested = string.Concat(Enumerable.Repeat("<div>", 150)) + "text" + string.Concat(Enumerable.Repeat("</div>", 150));
        await using var runtime = new BrowserRuntime(new BrowserStorage(root), (uri, token) => Task.FromResult(new TextPage(uri.AbsoluteUri, "Limits", [new("text")], SourceHtml: nested)));
        await runtime.NavigateAsync("https://example.com/limits");
        await runtime.SetExecutionAsync(new(true, false));
        Check(runtime.Navigation.Snapshot.Phase == OperationPhase.Error && runtime.Navigation.Snapshot.ErrorCode == "page.parse.InvalidDataException", "CSS preparation failure identifies HTML parsing instead of falsely reporting a script failure");
        Check(!runtime.RequestedOptions.IsCssEnabled && !runtime.RequestedOptions.IsScriptEnabled, "failed preparation restores the last committed CSS/JS buttons");
        await using var scripts = new BrowserRuntime(new BrowserStorage(root + "-script"), (uri, token) => Task.FromResult(PageParser.Parse("<p>safe</p><script>while(true){}</script>", uri.AbsoluteUri)));
        await scripts.NavigateAsync("https://example.com/script");
        await scripts.SetExecutionAsync(new(false, true));
        Check(scripts.Navigation.Snapshot.ErrorCode == "script.execute.InvalidDataException", "bounded inline-script failure reports the script stage and exception type");
    }
    private static async Task VerifyNavigation(string root)
    {
        var slow = new TaskCompletionSource<TextPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        await using var runtime = new BrowserRuntime(new BrowserStorage(root), (uri, token) =>
        {
            calls++;
            return uri.AbsolutePath == "/slow" ? slow.Task : Task.FromResult(Page(uri.AbsolutePath.Trim('/')));
        });
        await runtime.ReloadAsync();
        Check(!runtime.CanReload && calls == 0, "reload before the first page does not start a request");
        Check(runtime.IsReady && !runtime.IsUsingTor && calls == 0, "startup is direct and does not fetch or force Tor");
        var older = runtime.NavigateAsync("https://example.com/slow");
        await runtime.NavigateAsync("https://example.com/new");
        slow.SetResult(Page("old")); await older;
        Check(runtime.CurrentPage?.Title == "new" && runtime.Navigation.Snapshot.Phase == OperationPhase.Done, "late page completion cannot overwrite a newer navigation");
        Check(runtime.CanGoBack == false, "superseded navigation is not added to history");
        runtime.SelectSection("#content");
        Check(!string.Concat(runtime.CurrentPage!.Spans.Select(span => span.Text)).Contains("MENU"), "selected DOM section is used by the same runtime document path");
        Check(runtime.Storage.Sections.Items.Count == 0, "selection alone does not save a site rule");
        runtime.Storage.Sections.Save(new Uri(runtime.CurrentPage.Url), "#content", "Example", "Article");
        await runtime.NavigateAsync("https://example.com/next");
        Check(runtime.CurrentPage?.SelectedSelector == "#content" && runtime.CanGoBack, "explicit saved section applies to the next page on that domain");
        await runtime.GoBackAsync();
        Check(runtime.CurrentPage?.Title == "new" && runtime.CanGoForward, "history uses the same validated navigation entry point");
        int beforeReload = calls; long version = runtime.DocumentVersion;
        await runtime.ReloadAsync();
        Check(calls == beforeReload + 1 && runtime.DocumentVersion > version && runtime.CurrentPage?.SelectedSelector == "#content", "reload actually fetches the current HTTPS page and preserves its selected reading section");
        Check(runtime.CanGoForward && !runtime.CanGoBack, "reload replaces the current history entry without deleting forward history");
    }
    private static async Task VerifyDeadline(string root)
    {
        var hanging = new TaskCompletionSource<TextPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var runtime = new BrowserRuntime(new BrowserStorage(root), (uri, token) => uri.AbsolutePath == "/hang" ? hanging.Task : Task.FromResult(Page("stable")),
            limits: new RuntimeLimits { Navigation = TimeSpan.FromMilliseconds(50) });
        await runtime.NavigateAsync("https://example.com/stable");
        long document = runtime.DocumentVersion;
        var clock = Stopwatch.StartNew();
        await runtime.NavigateAsync("https://example.com/hang");
        Check(clock.Elapsed < TimeSpan.FromSeconds(2) && runtime.Navigation.Snapshot.Phase == OperationPhase.TimedOut, "hung provider cannot leave the navigation spinner active");
        hanging.SetResult(Page("late")); await Task.Delay(10);
        Check(runtime.CurrentPage?.Title == "stable" && runtime.DocumentVersion == document, "timeout retains the visible page and rejects its late replacement");
        await runtime.NavigateAsync("http://example.com/");
        Check(runtime.Navigation.Snapshot.Phase == OperationPhase.Blocked && runtime.CurrentPage?.Title == "stable", "HTTP address fails closed without replacing the page");
    }
    private static async Task VerifyReview(string root)
    {
        int requests = 0;
        await using var runtime = new BrowserRuntime(new BrowserStorage(root), (uri, token) =>
        {
            requests++;
            return Task.FromResult(PageParser.Parse("<title>review</title><a href='http://insecure.example/path'>HTTP support link</a>", uri.AbsoluteUri));
        });
        await runtime.NavigateAsync("https://example.com/review");
        Check(runtime.CurrentPage == null && runtime.Navigation.Snapshot.Phase == OperationPhase.Blocked, "HTTP-reference review is denied by default");
        runtime.ReviewHttp = (_, _) => Task.FromResult(true);
        await runtime.NavigateAsync("https://example.com/review");
        Check(runtime.CurrentPage?.HttpReferencesApproved == true && requests == 2, "one-time approval uses the captured HTTPS body without refetch");
    }
    private static async Task VerifyExecution(string root)
    {
        int requests = 0;
        await using var runtime = new BrowserRuntime(new BrowserStorage(root), (uri, token) =>
        {
            requests++;
            return Task.FromResult(PageParser.Parse("<title>execution</title><p id='reader'>original</p><script>document.getElementById('reader').textContent='inline result';</script>", uri.AbsoluteUri));
        });
        await runtime.NavigateAsync("https://example.com/execution");
        Check(!runtime.Options.IsCssEnabled && !runtime.Options.IsScriptEnabled, "CSS and inline JS permissions start OFF");
        await runtime.SetExecutionAsync(new(false, true));
        Check(string.Concat(runtime.CurrentPage!.Spans.Select(span => span.Text)).Contains("inline result"), "restricted inline result enters the rebuilt document runtime");
        var on = runtime.SetExecutionAsync(new(true, false));
        var off = runtime.SetExecutionAsync(new(false, false));
        await Task.WhenAll(on, off);
        Check(!runtime.Options.IsCssEnabled && !runtime.Options.IsScriptEnabled && !runtime.RequestedOptions.IsScriptEnabled && requests == 1,
            "rapid option changes preserve the final command without network refetch");
        Check(string.Concat(runtime.CurrentPage!.Spans.Select(span => span.Text)).Contains("original"), "turning JS OFF restores captured original HTML");
    }
    private static async Task VerifyConnection(string root)
    {
        int calls = 0;
        await using var runtime = new BrowserRuntime(new BrowserStorage(root), (uri, token) => { calls++; return Task.FromResult(Page("direct")); },
            (_, _) => Task.FromException(new IOException("synthetic Tor failure")));
        await runtime.SetConnectionAsync(true);
        await runtime.NavigateAsync("https://example.com/");
        Check(runtime.IsUsingTor && !runtime.IsReady && calls == 0 && runtime.Connection.Snapshot.Phase == OperationPhase.Error,
            "Tor preparation failure never falls back to direct navigation");
        await runtime.SetConnectionAsync(false);
        await runtime.NavigateAsync("https://example.com/");
        Check(runtime.IsReady && !runtime.IsUsingTor && calls == 1, "direct access resumes only after explicit connection selection");
    }
    private static async Task VerifyConnectionRace(string root)
    {
        int preparations = 0;
        var older = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var runtime = new BrowserRuntime(new BrowserStorage(root), (_, _) => Task.FromResult(Page("new")),
            (_, _) => ++preparations == 1 ? older.Task : Task.CompletedTask);
        var pending = runtime.SetConnectionAsync(true);
        await runtime.SetConnectionAsync(false);
        await runtime.SetConnectionAsync(true);
        older.SetException(new IOException("late connection failure"));
        await pending;
        Check(runtime.IsUsingTor && runtime.IsReady && runtime.Connection.Snapshot.Phase == OperationPhase.Done,
            "superseded Tor preparation cannot overwrite the newer connection");
        await runtime.NavigateAsync("https://example.com/new");
        runtime.ClearPage();
        Check(runtime.CurrentPage == null && !runtime.CanGoBack && !runtime.Options.IsCssEnabled && runtime.Navigation.Snapshot.Phase == OperationPhase.Ready,
            "clear removes in-memory page, history and execution permissions");
    }
}
