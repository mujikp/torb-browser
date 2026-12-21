using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using TORB.Desktop;
namespace TORB.LayoutVerification;
internal static class BrowserWindowTests
{
    private static bool Red(Control control) =>
        control.Background is Microsoft.UI.Xaml.Media.SolidColorBrush { Color: { A: 255, R: 153, G: 75, B: 76 } } &&
        control.Foreground is Microsoft.UI.Xaml.Media.SolidColorBrush { Color: { A: 255, R: 255, G: 255, B: 255 } };

    internal static async Task<IReadOnlyList<string>> Run()
    {
        string directory=Path.Combine(Path.GetTempPath(), "TORB-window-"+Guid.NewGuid().ToString("N"));
        var checks=new List<string>(); int fetches=0;
        var runtime=new BrowserRuntime(new BrowserStorage(directory), (uri, token) =>
        { fetches++;
            if (uri.AbsolutePath == "/script-permissions")
                return Task.FromResult(PageParser.Parse("<title>Scripts</title><p>Safe</p><script src='https://scripts.example.com/site.js'></script>", uri.AbsoluteUri));
            if (uri.AbsolutePath == "/permissions")
                return Task.FromResult(PageParser.Parse("<link rel=stylesheet href='https://assets.example.com/one.css'><link rel=stylesheet href='https://assets.example.com/two.css'><p>Permissions</p>", uri.AbsoluteUri));
            return Task.FromResult(PageParser.Parse("<title>Tab test</title><style>main{height:2400px;display:grid;grid-template-columns:100px 200px}</style><main><p>First</p><p>Second</p></main><script>missing.start()</script><script>document.querySelector('p').textContent='Updated'</script>",uri.AbsoluteUri)); });
        var window=new BrowserWindow(runtime);
        var root=(Grid)window.Content;
        var all=Walk(root).ToArray();
        Button Find(string name)=>all.OfType<Button>().First(button=>button.Content as string==name);
        void Check(bool value,string name) { if(!value)throw new Exception(name);checks.Add(name); }
        void Invoke(Button button)=>((IInvokeProvider)new ButtonAutomationPeer(button)).Invoke();
        async Task Until(Func<bool> condition)
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while(!condition() && watch.Elapsed<TimeSpan.FromSeconds(20))await Task.Delay(20);
            if(!condition())throw new Exception("production window command/status timeout");
        }
        try
        {
            var chrome = (StackPanel)root.Children[1];
            var rows = chrome.Children.Cast<FrameworkElement>().ToArray();
            var address = rows.Single(row => Walk(row).OfType<TextBox>().Any());
            var pageTab = rows.Single(row => Walk(row).OfType<Microsoft.UI.Xaml.Controls.Primitives.ToggleButton>().Any());
            var bookmark = rows.Single(row => Walk(row).Contains(Find("☆ Bookmark this page")));
            // Non-activated WinUI windows may leave every layout slot at zero.
            // Check the actual vertical StackPanel and its direct children, independent of window activation.
            Check(chrome.Orientation == Orientation.Vertical && rows[0] == address && rows[1] == pageTab && rows[2] == bookmark &&
                rows.Take(3).All(row => row.Visibility == Visibility.Visible),
                "toolbar order in the production window: address, page tabs, bookmarks");
            bool Both(string label, bool red)
            {
                var pair = all.OfType<Button>().Where(button => button.Content as string == label).ToArray();
                return pair.Length == 2 && pair.All(button => Red(button) == red);
            }
            Check(Both("CSS OFF", false) && Both("JS OFF", false) && !Red(Find("Settings")) &&
                Red(Find("Clear page and history")) && Red(Find("Reset reading style")) &&
                Red(all.OfType<ComboBox>().Single(box => box.Items.Contains("Direct"))),
                "red direct connection and destructive actions, normal settings and OFF buttons");
            Invoke(Find("CSS OFF")); await Until(() => runtime.Options.IsCssEnabled);
            await Until(() => Both("CSS ON", true));
            Check(Both("JS OFF", false), "CSS is red on both toolbars while JS stays neutral");
            Invoke(Find("JS OFF")); await Until(() => runtime.Options.IsScriptEnabled);
            await Until(() => Both("JS ON", true));
            Check(Both("CSS ON", true) && Red(Find("Save CSS and JS defaults")), "CSS, JS and saving enabled defaults are red");
            Invoke(Find("Save CSS and JS defaults"));
            await Until(() => runtime.Storage.Appearance.Current.DefaultScriptEnabled);
            await using (var reopened = new BrowserRuntime(new BrowserStorage(directory)))
            {
                reopened.AddTab();
                Check(reopened.Options == new PageExecutionOptions(true, true), "saved CSS and JS choices reopen in a new browser and a new tab");
            }
            Invoke(Find("Reset CSS and JS defaults"));
            await Until(() => !runtime.Storage.Appearance.Current.DefaultScriptEnabled);
            await using (var reopened = new BrowserRuntime(new BrowserStorage(directory)))
                Check(reopened.Options == new PageExecutionOptions(), "reset restores CSS and JS OFF after reopening");
            await runtime.SetExecutionAsync(new(false, false));
            await Until(() => Both("CSS OFF", false) && Both("JS OFF", false));
            Check(!Red(Find("Save CSS and JS defaults")), "turning off both features restores normal colors");
            var isolated = new PageResources(new Uri("https://example.com/"), runtime.Storage.Domains);
            const string snapshot = "https://torb.invalid/snapshot";
            var scriptUrl = new Uri("https://assets.example.com/test.js");
            var captured = new Dictionary<string, CapturedScript>
            {
                [snapshot + "/test.js"] = new("""
                    document.cookie = "blocked=1";
                    const paragraph = document.querySelector('p');
                    paragraph.textContent = document.cookie === '' && typeof cookieStore === 'undefined' && !navigator.sendBeacon('https://external.invalid/')
                        ? 'cookie-free' : 'unexpected';
                    fetch("https://external.invalid/").then(() => paragraph.textContent='unexpected', () => paragraph.textContent+='-blocked');
                    """, scriptUrl)
            };
            const string fixture = "<p>before</p><script src='https://torb.invalid/snapshot/test.js'></script>";
            var rendered = await runtime.ScriptRunner!(snapshot, fixture, captured, isolated, CancellationToken.None);
            Check(rendered.Errors == 0 && rendered.Html.Contains("cookie-free-blocked") && isolated.ScriptResult(scriptUrl) == "Executed",
                "isolated renderer executes captured script, blocks fetch and beacon and rejects cookies");
            captured[snapshot + "/test.js"] = new("throw new Error('deliberate test failure')", scriptUrl);
            var failed = await runtime.ScriptRunner!(snapshot, fixture, captured, isolated, CancellationToken.None);
            Check(failed.Errors == 1 && isolated.ScriptResult(scriptUrl) == "Execution failed",
                "an actual unhandled browser script error fails the corresponding file");
            var reload=Find("Reload");
            Check(!reload.IsEnabled && Find("Settings")!=null, "normal main window exposes Reload and Settings; Reload is disabled before a page exists");
            await runtime.NavigateAsync("https://example.com/page");
            await Until(()=>reload.IsEnabled);
            Invoke(reload); await Until(()=>fetches==2 && runtime.Navigation.Snapshot.Phase==OperationPhase.Done);
            Check(fetches==2 && !runtime.CanGoBack, "actual toolbar Reload invokes the current-URL fetch without appending history");
            var css=Find("CSS OFF"); Invoke(css);
            var view=all.OfType<WebView2>().Single();
            await Until(()=>view.CoreWebView2!=null && runtime.CurrentPage?.IsCssEnabled==true);
            await Until(()=>all.OfType<TextBlock>().Any(text=>text.Text.StartsWith("DONE") && !text.Text.Contains("CSS LOADING")) && view.Visibility==Visibility.Visible);
            Check((await view.CoreWebView2.ExecuteScriptAsync("getComputedStyle(document.querySelector('main')).display"))=="\"grid\"", "actual Page-tab CSS button reaches the standard engine in the normal main window");
            Check(css.Content as string=="CSS ON" && all.OfType<TextBlock>().Any(text=>text.Text=="DONE"), "main-window CSS completion clears loading and synchronizes its button state");
            var js = Find("JS OFF");
            // Runtime completion is posted before the new document is displayed.
            var oldDocument = view.CoreWebView2.Source;
            bool HasNewDocument() => view.Opacity == 1 && view.CoreWebView2.Source != oldDocument &&
                view.CoreWebView2.Source.StartsWith("https://torb.invalid/", StringComparison.Ordinal);
            Invoke(js);
            await Until(() => HasNewDocument() && runtime.CurrentPage?.IsScriptEnabled == true && all.OfType<TextBlock>().Any(text => text.Text.Contains("JS ERRORS 1") && !text.Text.Contains("LOADING")));
            Check(js.Content as string == "JS ON" && await view.CoreWebView2.ExecuteScriptAsync("document.querySelector('p').textContent") == "\"Updated\"", "JS button keeps CSS layout and applies later scripts after a missing dependency");
            oldDocument = view.CoreWebView2.Source;
            Invoke(js);
            await Until(() => HasNewDocument() && runtime.CurrentPage?.IsScriptEnabled == false && all.OfType<TextBlock>().Any(text => text.Text == "DONE"));
            Check(js.Content as string == "JS OFF" && await view.CoreWebView2.ExecuteScriptAsync("document.querySelector('p').textContent") == "\"First\"", "JS OFF restores original DOM and clears the warning");
            await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", """{"width":800,"height":600,"deviceScaleFactor":1,"mobile":false}""");
            await view.CoreWebView2.ExecuteScriptAsync("window.scrollTo(0,540)");
            var first = runtime.ActiveTab;
            Invoke(Find("☆ Bookmark this page"));
            await Until(() => runtime.Storage.Bookmarks.Items.Count == 1);
            Invoke(Find("+"));
            await Until(() => runtime.Tabs.Count == 2 && !reload.IsEnabled);
            Check(first.ScrollOffset == 540, "adding a tab records the actual CSS scroll offset");
            var saved = Walk(root).OfType<Button>().First(button => button.Content is TextBlock { Text: "Tab test" });
            Invoke(saved);
            await Until(() => runtime.CurrentPage?.Title == "Tab test" && reload.IsEnabled);
            Check(fetches == 3 && !runtime.Options.IsCssEnabled, "persistent bookmark bar opens in the active tab");
            Invoke(Walk(root).OfType<Button>().Last(button => button.Content as string == "×"));
            await Until(() => runtime.ActiveTab == first && view.Visibility == Visibility.Visible && view.Opacity == 1);
            Check(await view.CoreWebView2.ExecuteScriptAsync("window.scrollY") == "540" && fetches == 3, "closing a tab restores the CSS page and scroll without fetching HTML again");
            Invoke(css); await Until(()=>runtime.CurrentPage?.IsCssEnabled==false && view.Visibility==Visibility.Collapsed);
            Check(css.Content as string=="CSS OFF" && fetches==3, "actual CSS OFF returns to the native reader without another page fetch");
            await runtime.NavigateAsync("https://example.com/permissions");
            await runtime.SetExecutionAsync(new(true, false));
            var pane = root.Children.OfType<Grid>().Single(grid => Grid.GetRow(grid) == 2 && grid.HorizontalAlignment == HorizontalAlignment.Right);
            await Until(() => pane.Visibility == Visibility.Visible && Walk(pane).OfType<ComboBox>().Any());
            Check(Walk(pane).OfType<TextBlock>().Any(text => text.Text.Contains("assets.example.com")) &&
                Walk(pane).OfType<TextBlock>().Count(text => text.Text.Contains(".css")) == 2, "right pane groups files under one host");
            Button PaneButton(string label) => Walk(pane).OfType<Button>().Single(button => button.Content as string == label);
            Check(Red(PaneButton("Allow and load")) && !Red(PaneButton("Close")), "red immediate grant, neutral close");
            var choice = Walk(pane).OfType<ComboBox>().Single();
            choice.SelectedIndex = 2;
            Check(!Red(choice) && !Red(PaneButton("Save and apply")), "blocking a host stays neutral");
            Invoke(Walk(pane).OfType<Button>().Single(button => button.Content as string == "Save and apply"));
            await Until(() => pane.Visibility == Visibility.Collapsed && runtime.Storage.Domains.Rules.ContainsKey("assets.example.com"));
            Check(new BrowserStorage(directory).Domains.Rules["assets.example.com"] == false, "Save and apply persists the host denial to a new browser storage instance");
            var previous = runtime.ActiveTab.Resources;
            await runtime.ReloadAsync();
            await Until(() => runtime.ActiveTab.Resources != previous && runtime.ActiveTab.Resources?.Files.Count == 2 && view.Opacity == 1);
            Check(pane.Visibility == Visibility.Collapsed, "saved decisions suppress the next prompt");
            Invoke(Find("External files"));
            await Until(() => pane.Visibility == Visibility.Visible);
            Check(Walk(pane).OfType<ComboBox>().Single().SelectedIndex == 2, "manual reopening shows the saved decision");
            Invoke(Walk(pane).OfType<Button>().Single(button => button.Content as string == "Close"));
            await Until(() => pane.Visibility == Visibility.Collapsed);
            await runtime.SetExecutionAsync(new(false, false));
            await runtime.NavigateAsync("https://example.com/page");
            await Until(() => view.Visibility == Visibility.Collapsed && window.Title == "Tab test · TORB");
            Invoke(Find("External files"));
            await Until(() => pane.Visibility == Visibility.Visible);
            Walk(pane).OfType<ComboBox>().Single().SelectedIndex = 1;
            Check(Red(Walk(pane).OfType<ComboBox>().Single()) && Red(PaneButton("Apply once")) && Red(PaneButton("Save and apply")),
                "domain permission and grant buttons turn red together");
            Invoke(Walk(pane).OfType<Button>().Single(button => button.Content as string == "Apply once"));
            await Until(() => runtime.ActiveTab.Resources?.Choice("assets.example.com") == true);
            Check(!new BrowserStorage(directory).Domains.Rules["assets.example.com"], "a temporary permission leaves the saved rule unchanged");
            Invoke(Find("External files"));
            await Until(() => pane.Visibility == Visibility.Visible);
            Invoke(Walk(pane).OfType<Button>().Single(button => button.Content as string == "Save and apply"));
            await Until(() => runtime.Storage.Domains.Rules["assets.example.com"]);
            Check(new BrowserStorage(directory).Domains.Rules["assets.example.com"], "the same permission can be saved for future pages");
            await runtime.NavigateAsync("https://example.com/script-permissions");
            await runtime.SetExecutionAsync(new(false, true));
            await Until(() => pane.Visibility == Visibility.Visible && Walk(pane).OfType<TextBlock>().Any(text => text.Text.Contains("site.js")));
            Check(Walk(pane).OfType<ComboBox>().Count() == 2 && runtime.ActiveTab.Resources?.Choice("scripts.example.com") == null,
                "JS-only domain is listed and selectable without CSS and before permission");
            Walk(pane).OfType<ComboBox>().First().SelectedIndex = 2;
            Invoke(Walk(pane).OfType<Button>().Single(button => button.Content as string == "Save and apply"));
            await Until(() => runtime.Storage.Domains.Rules.ContainsKey("scripts.example.com") && runtime.Navigation.Snapshot.Phase == OperationPhase.Done);
            Check(!new BrowserStorage(directory).Domains.Rules["scripts.example.com"], "JS-only denial survives reopen");
        }
        finally { await window.CloseResourcesAsync(); window.Close(); if(Directory.Exists(directory))Directory.Delete(directory,true); }
        return checks;
    }

    private static IEnumerable<DependencyObject> Walk(DependencyObject node)
    {
        yield return node;
        var children=node switch { ScrollViewer viewer when viewer.Content is DependencyObject nested => new[]{nested}, Panel panel => panel.Children.Cast<DependencyObject>(), Pivot pivot => pivot.Items.Cast<DependencyObject>(), PivotItem item when item.Content is DependencyObject child => new[]{child}, _ => [] };
        foreach(var child in children) foreach(var descendant in Walk(child)) yield return descendant;
    }
    internal static async Task<object> RunYahooPaneAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), "TORB-pane-" + Guid.NewGuid().ToString("N"));
        var runtime = new BrowserRuntime(new BrowserStorage(directory));
        var window = new BrowserWindow(runtime);
        var root = (Grid)window.Content;
        var view = Walk(root).OfType<WebView2>().Single();
        var pane = root.Children.OfType<Grid>().Single(grid => Grid.GetRow(grid) == 2 && grid.HorizontalAlignment == HorizontalAlignment.Right);
        const string photoHost = "news-pctr.c.yimg.jp";
        string[] hosts = ["s.yimg.jp", "yads.c.yimg.jp", photoHost];
        runtime.ReviewHttp = (review, _) => Task.FromResult(review.PageUrl == "https://www.yahoo.co.jp/" &&
            review.References.SequenceEqual(new[] { "http://ybb.softbank.jp/support/?adid=sprt_210714_sprt_m_r_o_o_1_004",
                "http://ybb.softbank.jp/support/mysoftbank/?adid=sprt_210714_sprt_m_r_o_o_1_005" }));
        async Task WaitFor(Func<bool> ready, string step)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!ready() && watch.Elapsed < TimeSpan.FromSeconds(35)) await Task.Delay(40);
            if (!ready()) throw new Exception(step + " " + runtime.Navigation.Snapshot.ErrorCode);
        }
        void Press(Button button) => ((IInvokeProvider)new ButtonAutomationPeer(button)).Invoke();
        bool HasText(string value) => Walk(pane).OfType<TextBlock>().Any(line => line.Text.Contains(value));
        try
        {
            await runtime.NavigateAsync("https://www.yahoo.co.jp/");
            await WaitFor(() => pane.Visibility == Visibility.Visible && hosts.All(HasText), "No permission pane while OFF");
            if (runtime.Options != new PageExecutionOptions() || runtime.Storage.Appearance.Current.ShowPageImages ||
                runtime.Storage.Domains.Rules.Count != 0) throw new Exception("Expected clean defaults");
            var page = runtime.ActiveTab.Resources!;
            foreach (string host in hosts)
            {
                var row = Walk(pane).OfType<StackPanel>().Single(group => group.Children.OfType<TextBlock>()
                    .Any(line => line.Text.StartsWith(host + "  ")));
                var old = view.Source;
                if (host == photoHost && (page.Files.Any(f => f.Address.IdnHost == host && page.Result(f.Address, "Image") != null) ||
                    !row.Children.OfType<TextBlock>().Any(text => text.Text.Contains("Image 1"))))
                    throw new Exception("Expected a separate, unrequested news photo");
                Press(row.Children.OfType<Button>().Single(button => button.Content as string == "Allow and load"));
                await WaitFor(() => view.Source != old && page.Choice(host) == true &&
                    pane.Visibility == Visibility.Visible && HasText("JS (Executed)") && HasText("CSS (Loaded)") &&
                    view.Opacity == 1 && runtime.ActiveTab.Resources == page, "Immediate load failed on " + host);
            }
            if (runtime.Options != new PageExecutionOptions(true, true) || !page.AutoImages ||
                runtime.CurrentPage!.ScriptErrors != 0 || runtime.Storage.Domains.Rules.Count != 0 ||
                page.Files.Any(file => file.Kind == "JS" && page.ScriptResult(file.Address) != "Executed"))
                throw new Exception("Page switches or script execution incorrect after granting hosts");
            if (Walk(root).OfType<Button>().Count(button => button.Content is "CSS ON" or "JS ON" or "Image ON" && Red(button)) != 5)
                throw new Exception("Automatic permissions did not color the page and site buttons");
            await WaitFor(() => HasText("Image (Loaded)"), "No decoded images");
            string layout = await view.CoreWebView2.ExecuteScriptAsync("""
                (()=>{const main=document.querySelector("main");
                return {columns:[...main.children].filter(e=>e.offsetWidth>100).length,
                    images:[...document.images].filter(img=>img.naturalWidth>0&&img.offsetWidth>0).length,
                    news:[...main.querySelectorAll('picture img')].some(img=>img.naturalWidth>30&&img.offsetWidth>30&&img.offsetHeight>30&&
                        img.checkVisibility({opacityProperty:true,visibilityProperty:true})),
                    grid:getComputedStyle(main).display,search:!!document.querySelector('input[name=p]:enabled')}})()
                """);
            using var result = System.Text.Json.JsonDocument.Parse(layout);
            var info = result.RootElement;
            if (!info.GetProperty("news").GetBoolean() || !page.Files.Any(f => f.Address.IdnHost == photoHost && page.Result(f.Address, "Image") == "Loaded"))
                throw new Exception("Missing news photograph after image-only grant");
            if (info.GetProperty("columns").GetInt32() < 3 || info.GetProperty("images").GetInt32() < 1 ||
                info.GetProperty("grid").GetString() != "flex" || !info.GetProperty("search").GetBoolean())
                throw new Exception("Permission pane render mismatch: " + layout);
            Press(Walk(pane).OfType<Button>().Single(button => button.Content as string == "Save and apply"));
            await WaitFor(() => runtime.Storage.Domains.Rules.Count == hosts.Length, "Save did not retain all domains");
            await using var reopened = new BrowserRuntime(new BrowserStorage(directory));
            if (reopened.Options != new PageExecutionOptions() || reopened.Storage.Appearance.Current.ShowPageImages ||
                !hosts.All(host => reopened.Storage.Domains.Rules.GetValueOrDefault(host))) throw new Exception("Global settings changed");
            await runtime.ReloadAsync();
            await WaitFor(() => runtime.ActiveTab.Resources != page && runtime.Options == new PageExecutionOptions(true, true) &&
                runtime.ActiveTab.Resources?.AutoImages == true && runtime.CurrentPage?.ScriptErrors == 0 && view.Opacity == 1 &&
                runtime.ActiveTab.Resources.Files.Any(f => f.Address.IdnHost == photoHost && f.Kind == "Image" && runtime.ActiveTab.Resources.Result(f.Address, "Image") == "Loaded"),
                "Saved grants failed on reload");
            return new { layout, scriptErrors = runtime.CurrentPage!.ScriptErrors, grants = runtime.Storage.Domains.Rules.Count };
        }
        finally
        {
            runtime.Storage.Domains.Save(hosts.ToDictionary(host => host, _ => (bool?)null));
            await window.CloseResourcesAsync(); window.Close();
            await using var verify = new BrowserRuntime(new BrowserStorage(directory));
            if (verify.Options != new PageExecutionOptions() || verify.Storage.Domains.Rules.Count != 0 ||
                verify.Storage.Appearance.Current.ShowPageImages) throw new Exception("Pane defaults not restored");
        }
    }
}
