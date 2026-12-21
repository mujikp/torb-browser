using Microsoft.UI.Xaml;
using System.Text.Json;
using TORB.Desktop;
namespace TORB.LayoutVerification;
internal static class YahooLayoutTests
{
    internal static async Task<object> Run()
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
        var view = new CssDocumentView(_ => Task.CompletedTask, () => Task.CompletedTask, (_, _) => Task.CompletedTask);
        var host = new Window { Content = view.View };
        host.AppWindow.Resize(new(1366, 768));
        var results = new List<object>();
        try
        {
            foreach (bool js in new[] { false, true, false })
            {
                var page = await PageExecution.PrepareAsync(source, new(true, js), timeout.Token);
                source = page;
                var showing = view.ShowAsync(page, transport, new());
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
                        newsLinks:main.querySelectorAll('a[href*="news.yahoo.co.jp"]').length,
                        links:main.querySelectorAll('a').length,scripts:document.scripts.length};
                    })()
                    """);
                var layout = JsonSerializer.Deserialize<JsonElement>(info);
                if (layout.GetProperty("disabledNotice").GetBoolean() == js)
                    throw new Exception($"Yahoo noscript mismatch JS={js} " + info);
                if (!view.StylesheetSources.Any(url => url.IdnHost == "s.yimg.jp") ||
                    !layout.GetProperty("sideBySide").GetBoolean() || layout.GetProperty("scripts").GetInt32() != 0)
                    throw new Exception("Yahoo layout failed: " + info + " hosts=" + string.Join(",",view.StylesheetSources.Select(url => url.IdnHost)));
                results.Add(new { js, page.ScriptErrors, hosts = view.StylesheetSources.Select(url => url.IdnHost).ToArray(), layout });
            }
            return results;
        }
        finally { await view.DisposeAsync(); host.Close(); }
    }
}
