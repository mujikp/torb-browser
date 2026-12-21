using Microsoft.UI.Xaml;
using System.Text.Json;
using TORB.Desktop;
namespace TORB.LayoutVerification;
internal static class YahooLayoutTests
{
    internal sealed record Report(bool Passed, List<object> Layout, List<string> Errors);
    internal static async Task<Report> Run()
    {
        using var transport = new TorWebClient((int?)null);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        TextPage source;
        try { source = await transport.GetAsync(new Uri("https://www.yahoo.co.jp/"), timeout.Token); }
        catch (HttpReferenceReviewRequiredException review)
        {
            // Explicit test decision for these two known inert links only. No production approval is stored.
            string[] reviewed = ["http://ybb.softbank.jp/support/?adid=sprt_210714_sprt_m_r_o_o_1_004",
                "http://ybb.softbank.jp/support/mysoftbank/?adid=sprt_210714_sprt_m_r_o_o_1_005"];
            if (!review.References.SequenceEqual(reviewed) || review.References.Any(url => UrlPolicy.Allowed(new Uri(url)))) throw;
            source = review.ApproveCurrentPage();
        }
        var directory = Path.Combine(Path.GetTempPath(), "TORB-live-" + Guid.NewGuid().ToString("N"));
        await using var runtime = new BrowserRuntime(new BrowserStorage(directory));
        var top = new PageResources(new Uri(source.Url), runtime.Storage.Domains);
        var routed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var view = new CssDocumentView(url => { routed.TrySetResult(url); return Task.CompletedTask; }, () => Task.CompletedTask, (_, _) => Task.CompletedTask);
        var host = new Window { Content = view.View };
        host.AppWindow.Resize(new(1366, 768));
        var results = new List<object>();
        var errors = new List<string>();
        var arguments = Environment.GetCommandLineArgs();
        var grants = new Dictionary<string, bool?>();
        if (arguments.Contains("--allow-yimg")) grants.Add("s.yimg.jp", true);
        if (arguments.Contains("--allow-yads")) grants.Add("yads.c.yimg.jp", true);
        if (grants.Count != 0) top.Apply(grants, false);
        try
        {
            foreach (bool js in new[] { false, true })
            {
                var page = await PageExecution.PrepareAsync(source, new(true, js), timeout.Token, top, transport);
                source = page;
                var showing = view.ShowAsync(page, transport, new(), resources: top);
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
                review.References.SequenceEqual(new[] { "http://www.weathermap.co.jp/" }) &&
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
                if (grants.Count > 0) runtime.ActiveTab.Resources!.Apply(grants, false);
                if (!runtime.Options.IsScriptEnabled || grants.Count > 0)
                    await runtime.SetExecutionAsync(new(true, true), refreshScripts: true);
                var opened = runtime.CurrentPage!;
                if (runtime.Navigation.Snapshot.Phase != OperationPhase.Done || !opened.IsScriptEnabled || !opened.IsCssEnabled) throw new Exception("Preparation failed " + path + " " + runtime.Navigation.Snapshot.ErrorCode);
                await view.ShowAsync(opened, runtime.CurrentTransport, new(), resources: runtime.ActiveTab.Resources).WaitAsync(timeout.Token);
                if (runtime.ActiveTab.Resources!.Files.Any(file => file.Kind == "JS" && runtime.ActiveTab.Resources.ScriptResult(file.Address) != "Executed"))
                    errors.Add(path + ": not all external scripts ran");
                if (opened.ScriptErrors != 0) errors.Add(path + ": JS ERRORS " + opened.ScriptErrors);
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
                (()=>{let a=[...document.querySelectorAll('article a[href^="https://news.yahoo.co.jp/articles/"]')].find(a=>a.getBoundingClientRect().height>0);
                    if(!a)return false;a.click();return true})()
                ""","news.yahoo.co.jp","/articles/");
            var body = await view.InspectAsync("document.querySelector('article')?.innerText.trim().length ?? 0");
            if (!int.TryParse(body, out int characters) || characters < 60) throw new Exception("No article body: " + body);
            var pending = runtime.ActiveTab.Resources!.Files.Where(file => file.Kind == "CSS").Select(file => file.Address.IdnHost).Distinct().ToArray();
            if (!grants.ContainsKey("s.yimg.jp") && pending.Contains("s.yimg.jp") && runtime.ActiveTab.Resources.Choice("s.yimg.jp") != null)
                throw new Exception("A top-page grant escaped into the article");
            results.Add(new { characters, view.Warning, pending, runtime.CurrentPage!.ScriptErrors });
            return new(errors.Count == 0, results, errors);
        }
        finally { await view.DisposeAsync(); host.Close(); }
    }
}
