using Microsoft.UI.Xaml;
using System.Text.Json;
using TORB.Desktop;
namespace TORB.LayoutVerification;
internal static class YahooLayoutTests
{
    internal sealed record Report(bool Passed, List<object> Layout, List<string> Errors);
    internal static async Task<Report> Run()
    {
        var directory = Path.Combine(Path.GetTempPath(), "TORB-live-" + Guid.NewGuid().ToString("N"));
        var arguments = Environment.GetCommandLineArgs();
        var grants = new Dictionary<string, bool?>();
        if (arguments.Contains("--allow-yimg")) grants.Add("s.yimg.jp", true);
        if (arguments.Contains("--allow-yads")) grants.Add("yads.c.yimg.jp", true);
        if (arguments.Contains("--allow-news-images"))
        {
            grants.Add("news-pctr.c.yimg.jp", true);
            grants.Add("newsatcl-pctr.c.yimg.jp", true);
        }
        if (arguments.Contains("--allow-yahoo-search")) grants.Add("search.yahoo.co.jp", true);
        try
        {
            await using (var setup = new BrowserRuntime(new BrowserStorage(directory)))
            {
                await setup.SetExecutionAsync(new(true, true));
                setup.SaveExecutionDefaults(setup.Options);
                setup.Storage.Domains.Save(grants);
            }
            await using var runtime = new BrowserRuntime(new BrowserStorage(directory));
            if (runtime.Options != new PageExecutionOptions(true, true) ||
                grants.Keys.Any(host => !runtime.Storage.Domains.Rules.GetValueOrDefault(host))) throw new Exception("Preferences did not reopen");
            return await RunSavedAsync(runtime, grants);
        }
        finally
        {
            await using var restore = new BrowserRuntime(new BrowserStorage(directory));
            restore.SaveExecutionDefaults(new());
            restore.Storage.Domains.Save(grants.Keys.ToDictionary(host => host, _ => (bool?)null));
            await using var check = new BrowserRuntime(new BrowserStorage(directory));
            if (check.Options != new PageExecutionOptions() || check.Storage.Domains.Rules.Count != 0) throw new Exception("Test preferences not reset");
        }
    }
    private static async Task<Report> RunSavedAsync(BrowserRuntime runtime, Dictionary<string, bool?> grants)
    {
        var transport = runtime.CurrentTransport;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        // Review only the exact known references in this isolated test.
        string[] reviewed = ["http://ybb.softbank.jp/support/?adid=sprt_210714_sprt_m_r_o_o_1_004",
            "http://ybb.softbank.jp/support/mysoftbank/?adid=sprt_210714_sprt_m_r_o_o_1_005"];
        runtime.ReviewHttp = (review, _) => Task.FromResult(review.PageUrl == "https://www.yahoo.co.jp/" &&
            review.References.SequenceEqual(reviewed) && review.References.All(url => !UrlPolicy.Allowed(new Uri(url))));
        var routed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var view = new CssDocumentView(url => { routed.TrySetResult(url); return Task.CompletedTask; }, () => Task.CompletedTask, (_, _) => Task.CompletedTask);
        var host = new Window { Content = view.View };
        runtime.ScriptRunner = new BrowserScriptRunner(host.DispatcherQueue).RunAsync;
        host.AppWindow.Resize(new(1366, 768));
        var results = new List<object>();
        var errors = new List<string>();
        async Task CheckPhotoAsync(string path, PageResources resources)
        {
            string domain = path == "/articles/" ? "newsatcl-pctr.c.yimg.jp" : "news-pctr.c.yimg.jp";
            if (!grants.ContainsKey(domain)) return;
            using var original = new AngleSharp.Html.Parser.HtmlParser().ParseDocument(runtime.CurrentPage!.OriginalSourceHtml!);
            string selector = path switch
            {
                "/" => "main picture img",
                "/articles/" => ".article_body picture img",
                _ when original.QuerySelector("#uamods-pickup picture img") != null => "#uamods-pickup picture img",
                _ => "a[href*='/articles/'] picture img"
            };
            string? expected = original.QuerySelector(selector)?.GetAttribute("src");
            if (!Uri.TryCreate(expected, UriKind.Absolute, out var source) || source.IdnHost != domain)
                throw new Exception("No source photograph for " + path);
            var photo = JsonSerializer.Deserialize<JsonElement>(await view.InspectAsync($$"""
                (() => {
                    const img = document.querySelector({{JsonSerializer.Serialize(selector)}});
                    if (!img) return null;
                    const box = img.getBoundingClientRect();
                    return { natural:img.naturalWidth, width:box.width, height:box.height,
                        thumbnails:[...document.querySelectorAll('a[href*="/articles/"] picture img')].filter(other =>
                            other.naturalWidth > 0 && other.offsetWidth > 0 && other.offsetHeight > 0 &&
                            other.checkVisibility({opacityProperty:true,visibilityProperty:true})).length,
                        visible:img.checkVisibility({opacityProperty:true, visibilityProperty:true}) };
                })()
                """));
            string? status = resources.Result(source, "Image");
            results.Add(new { path, domain, selector, photo, status });
            if (status != "Loaded" || photo.ValueKind != JsonValueKind.Object ||
                photo.GetProperty("natural").GetInt32() < 30 || photo.GetProperty("width").GetDouble() < 30 ||
                photo.GetProperty("height").GetDouble() < 30 || !photo.GetProperty("visible").GetBoolean())
                errors.Add(path + ": missing news photo from " + domain);
        }
        try
        {
            await runtime.NavigateAsync("https://www.yahoo.co.jp/").WaitAsync(timeout.Token);
            if (runtime.Navigation.Snapshot.Phase != OperationPhase.Done || runtime.CurrentPage is not { IsCssEnabled: true, IsScriptEnabled: true } source ||
                runtime.ActiveTab.Resources is not { } top) throw new Exception("Top page failed: " + runtime.Navigation.Snapshot.ErrorCode);
            foreach (bool js in new[] { false, true })
            {
                var page = js ? source : await PageExecution.PrepareAsync(source, new(true, false), timeout.Token, top, transport);
                var showing = view.ShowAsync(page, transport, new() { ShowPageImages = top.AutoImages }, resources: top);
                view.View.Measure(new(1366, 768)); view.View.Arrange(new(0, 0, 1366, 768));
                await showing.WaitAsync(timeout.Token);
                if (view.Rendering.Snapshot.Phase != OperationPhase.Done || view.Warning != null)
                    throw new Exception(view.Rendering.Snapshot.ErrorCode ?? view.Warning ?? "Rendering failed");
                await view.View.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", """{"width":1366,"height":768,"deviceScaleFactor":1,"mobile":false}""");
                string info = await view.InspectAsync("""
                    (()=>{
                      const rect=e=>{let {x,y,width,height}=e.getBoundingClientRect();return {x,y,width,height}};
                      const main=document.querySelector('main');
                      const columns=[...main.children].map(rect).filter(r=>r.width>=100&&r.height>=100);
                      const groups=[main,...main.querySelectorAll('div,section')].map(e=>[...e.children].map(rect).filter(r=>r.width>=130&&r.height>=150));
                      const row=groups.find(g=>g.some(a=>g.some(b=>a.x+a.width<=b.x+1 && Math.abs(a.y-b.y)<100)));
                      const sideBySide=!!row;
                      return {rules:[...document.styleSheets].map(s=>s.cssRules.length),width:innerWidth,
                        main:rect(main),display:getComputedStyle(main).display,columns,row,sideBySide,
                        disabledNotice:document.body.innerText.includes('JavaScriptが無効になっています'),
                        environmentNotice:document.body.innerText.includes('下記の環境が必要です'),
                        tall:[...main.querySelectorAll('*')].filter(e=>e.offsetHeight>4000).slice(0,10).map(e=>[e.tagName,e.id,e.offsetHeight,getComputedStyle(e).minHeight]),
                        headlines:[...main.querySelectorAll('a[href^="https://news.yahoo.co.jp/pickup/"]')].filter(a=>a.getBoundingClientRect().height>0).length,
                        newsLinks:main.querySelectorAll('a[href*="news.yahoo.co.jp"]').length,
                        links:main.querySelectorAll('a').length,scripts:document.scripts.length};
                    })()
                    """);
                if (js) await CheckPhotoAsync("/", top);
                var layout = JsonSerializer.Deserialize<JsonElement>(info);
                if (layout.GetProperty("tall").GetArrayLength() != 0 || layout.GetProperty("environmentNotice").GetBoolean() || layout.GetProperty("disabledNotice").GetBoolean() == js || layout.GetProperty("headlines").GetInt32() == 0)
                    throw new Exception($"Yahoo noscript mismatch JS={js} " + info);
                if (!view.StylesheetSources.Any(url => url.IdnHost == "s.yimg.jp") ||
                    !layout.GetProperty("sideBySide").GetBoolean() || layout.GetProperty("scripts").GetInt32() != 0)
                    throw new Exception("Yahoo layout failed: " + info + " hosts=" + string.Join(",",view.StylesheetSources.Select(url => url.IdnHost)));
                if (page.ScriptErrors != 0) errors.Add("top: JS ERRORS " + page.ScriptErrors);
                var scriptHosts = top.Files.Where(f => f.Kind == "JS").Select(f => f.Address.IdnHost).Distinct().ToArray();
                if (js && scriptHosts.Any(host => top.Choice(host) != true)) errors.Add("top: script permissions pending");
                var scripts = top.Files.Where(f => f.Kind == "JS").Select(f => new { host = f.Address.IdnHost,
                    result = top.ScriptResult(f.Address) }).ToArray();
                if (js && scripts.Any(item => item.result != "Executed")) errors.Add("top: not all external scripts ran");
                results.Add(new { js, page.ScriptErrors, scriptHosts, scripts, hosts = view.StylesheetSources.Select(url => url.IdnHost).ToArray(), layout });
            }
            runtime.ReviewHttp = (review, _) => Task.FromResult(
                (review.References.SequenceEqual(new[] { "http://www.weathermap.co.jp/" }) ||
                 review.References.SequenceEqual(new[] { "http://www.tnc.co.jp/news/index" })) &&
                review.PageUrl.StartsWith("https://news.yahoo.co.jp/articles/", StringComparison.Ordinal));
            async Task OpenAsync(string script, string hostName, string path)
            {
                routed = new(TaskCreationOptions.RunContinuationsAsynchronously);
                var action = await view.InspectAsync(script);
                if (action != "true") throw new Exception("Inactive control on " + path + ": " + action);
                var destination = new Uri(await routed.Task.WaitAsync(TimeSpan.FromSeconds(6)));
                if (destination.IdnHost != hostName || !destination.AbsolutePath.StartsWith(path, StringComparison.Ordinal) ||
                    !UrlPolicy.Allowed(destination)) throw new Exception("Unexpected navigation at " + path);
                if (path == "/search" && destination.Query != "?p=" + Uri.EscapeDataString("富士山")) throw new Exception("Query changed");
                await runtime.NavigateAsync(destination.AbsoluteUri);
                if (runtime.Navigation.Snapshot.Phase != OperationPhase.Done || runtime.CurrentPage == null)
                    throw new Exception("Navigation failed " + path + " " + runtime.Navigation.Snapshot.ErrorCode);
                var opened = runtime.CurrentPage!;
                if (path == "/articles/" && new Uri(opened.Url).AbsolutePath.Split('/').Length != 3)
                    throw new Exception("Unexpected article URL");
                if (runtime.Navigation.Snapshot.Phase != OperationPhase.Done || !opened.IsScriptEnabled || !opened.IsCssEnabled) throw new Exception("Preparation failed " + path + " " + runtime.Navigation.Snapshot.ErrorCode);
                var resources = runtime.ActiveTab.Resources!;
                await view.ShowAsync(opened, runtime.CurrentTransport, new() { ShowPageImages = resources.AutoImages }, resources: resources).WaitAsync(timeout.Token);
                if (path != "/search") await CheckPhotoAsync(path, resources);
                if (runtime.ActiveTab.Resources!.Files.Any(file => file.Kind == "JS" && runtime.ActiveTab.Resources.ScriptResult(file.Address) != "Executed"))
                    errors.Add(path + ": scripts pending " + string.Join(",", runtime.ActiveTab.Resources.Files.Where(file => file.Kind == "JS" && runtime.ActiveTab.Resources.ScriptResult(file.Address) != "Executed").Select(file => file.Address.IdnHost + "=" + runtime.ActiveTab.Resources.ScriptResult(file.Address)).Distinct()));
                if (opened.ScriptErrors != 0) errors.Add(path + ": JS ERRORS " + opened.ScriptErrors);
                results.Add(new { path, opened.ScriptErrors, view.Warning, scripts = runtime.ActiveTab.Resources.Files.Where(file => file.Kind == "JS").GroupBy(file => file.Address.IdnHost + "=" + runtime.ActiveTab.Resources.ScriptResult(file.Address)).ToDictionary(group => group.Key, group => group.Count()) });
                if (view.Warning != null) errors.Add(path + ": " + view.Warning);
                if (view.Rendering.Snapshot.Phase != OperationPhase.Done)
                    throw new Exception("Render failed " + path + " " + view.Rendering.Snapshot.ErrorCode);
            }
            await OpenAsync("""
                (()=>{const input=document.querySelector('input[name=p]:enabled');
                  const submit=input?.form?.querySelector('button[type=submit]:enabled');
                  if(!input || !submit || !input.offsetWidth || !submit.offsetWidth)return false;
                  input.value='富士山';submit.click();return true})()
                ""","search.yahoo.co.jp","/search");
            var found = await view.InspectAsync("""
                [...document.querySelectorAll('a[href^="https://"]')].filter(a=>a.innerText.includes("富士山") && a.getBoundingClientRect().height>0 && !a.hostname.endsWith("yahoo.co.jp")).length
                """);
            if (!int.TryParse(found, out int matches) || matches < 1) throw new Exception("No visible search result: " + found);
            results.Add(new { matches, view.Warning, runtime.CurrentPage!.ScriptErrors });
            await view.ShowAsync(source, transport, new(), resources: top);
            await OpenAsync("""
                (()=>{let a=[...document.querySelectorAll('main a[href^="https://news.yahoo.co.jp/pickup/"]')].find(a=>a.offsetHeight>0);
                    if(!a)return false;a.click();return true})()
                ""","news.yahoo.co.jp","/pickup/");
            await OpenAsync("""
                (()=>{let a=[...document.querySelectorAll('a[href^="https://news.yahoo.co.jp/articles/"]')].find(a=>a.offsetHeight>0 && a.innerText.includes('記事全文を読む') && a.pathname.split('/').length===3);
                    if(!a)return false;a.click();return true})()
                ""","news.yahoo.co.jp","/articles/");
            using var original = new AngleSharp.Html.Parser.HtmlParser().ParseDocument(runtime.CurrentPage!.OriginalSourceHtml!);
            var paragraph = original.QuerySelectorAll("article p").Select(p => p.TextContent.Trim()).OrderByDescending(text => text.Length).FirstOrDefault();
            if (paragraph == null || paragraph.Length < 60) throw new Exception("No article paragraph in captured HTML");
            var rendered = await view.InspectAsync("""
                [...document.querySelectorAll('article p')].filter(p=>p.offsetWidth && p.offsetHeight && getComputedStyle(p).visibility==='visible')
                  .map(p=>p.innerText.trim()).sort((a,b)=>b.length-a.length)[0] ?? ""
                """);
            var visibleText = JsonSerializer.Deserialize<string>(rendered) ?? "";
            static string Normalize(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
            if (Normalize(visibleText) != Normalize(paragraph)) throw new Exception($"Article paragraph mismatch {visibleText.Length}/{paragraph.Length}");
            int characters = visibleText.Length;
            var cssHosts = view.StylesheetSources.Select(file => file.IdnHost).Distinct().ToArray();
            if (!cssHosts.Contains("s.yimg.jp")) errors.Add("article: missing CDN stylesheet");
            if (!grants.ContainsKey("s.yimg.jp") && cssHosts.Contains("s.yimg.jp") && runtime.ActiveTab.Resources!.Choice("s.yimg.jp") != null)
                throw new Exception("A top-page grant escaped into the article");
            results.Add(new { characters, originalCharacters = paragraph.Length, view.Warning, cssHosts, runtime.CurrentPage!.ScriptErrors });
            return new(errors.Count == 0, results, errors);
        }
        finally { await view.DisposeAsync(); host.Close(); }
    }
}
