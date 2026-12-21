using Microsoft.UI.Xaml;
using TORB.Desktop;
using System.Text.Json;
namespace TORB.LayoutVerification;
internal static class CssRenderingTests
{
    internal static async Task<IReadOnlyList<string>> Run()
    {
        var checks = new List<string>(); int links = 0, reloads = 0;
        void Check(bool valid, string name) { if (!valid) throw new Exception(name); checks.Add(name); }
        using var transport = new TorWebClient((int?)null);
        var view = new CssDocumentView(url => { if (url == "https://example.com/target") links++; return Task.CompletedTask; }, () => { reloads++; return Task.CompletedTask; }, (_, _) => Task.CompletedTask);
        // Never activate or show this owned test window; the production control only needs a native parent.
        var host = new Window { Content = view.View };
        host.AppWindow.Resize(new(800, 600));
        try
        {
            const string html = "<style>body{margin:0}.grid{display:grid;grid-template-columns:120px 240px;gap:16px}.item{height:40px;color:rgb(230,20,40);font-size:24px;letter-spacing:2px}.hidden{display:none}a{display:block;width:120px;height:40px} .large{height:2000px}</style><div class='grid'><div id='one' class='item'>One</div><div id='two' class='item'>Two</div></div><p id='hidden' class='hidden'>hidden</p><a id='target' href='/target'>Target</a><div class='large'></div><script>document.body.textContent='BAD';</script><iframe src='https://external.invalid/'></iframe><img src='https://external.invalid/track'>";
            var page = await PageExecution.PrepareAsync(PageParser.Parse(html, "https://example.com/"), new(true, false), CancellationToken.None);
            var showing = view.ShowAsync(page, transport, new());
            view.View.Measure(new(800,600)); view.View.Arrange(new(0,0,800,600));
            await showing.WaitAsync(TimeSpan.FromSeconds(25));
            Check(view.Rendering.Snapshot.Phase == OperationPhase.Done, "production standard CSS renderer completes without a visible window");
            using var layout = JsonDocument.Parse(await view.InspectAsync("(()=>{let a=document.querySelector('#one'),b=document.querySelector('#two'),s=getComputedStyle(a);return {display:getComputedStyle(a.parentElement).display,leftA:a.getBoundingClientRect().left,leftB:b.getBoundingClientRect().left,color:s.color,size:s.fontSize,spacing:s.letterSpacing,hidden:document.querySelector('#hidden').getBoundingClientRect().height,bad:document.body.textContent.includes('BAD'),scripts:document.scripts.length,frames:document.querySelectorAll('iframe').length,images:document.images.length,cookies:document.cookie}})()"));
            var result = layout.RootElement;
            Check(result.GetProperty("display").GetString()=="grid" && Math.Abs(result.GetProperty("leftB").GetDouble()-result.GetProperty("leftA").GetDouble()-136)<1, "actual browser engine lays out CSS grid columns and gaps");
            Check(result.GetProperty("color").GetString()=="rgb(230, 20, 40)" && result.GetProperty("size").GetString()=="24px" && result.GetProperty("spacing").GetString()=="2px", "actual engine applies text color, size and spacing");
            Check(result.GetProperty("hidden").GetDouble()==0, "actual engine removes display:none from layout");
            Check(!result.GetProperty("bad").GetBoolean() && result.GetProperty("scripts").GetInt32()==0 && result.GetProperty("frames").GetInt32()==0 && result.GetProperty("images").GetInt32()==0 && result.GetProperty("cookies").GetString()=="", "page scripts, frames, disabled images and cookies are absent in the real engine");
            await view.InspectAsync("document.querySelector('#target').click()");
            await Task.Delay(100);
            Check(links==1, "standard hyperlink navigation reaches the app handler exactly once");
            checks.AddRange(await CssPointerTests.Run(view, () => links));
            view.View.CoreWebView2.Reload(); await Task.Delay(100);
            Check(reloads==1, "engine reload routes to the production fresh-fetch handler exactly once");
            var colored = PageParser.Parse("<style>body{margin:0;background:white!important}section{height:110px;background:red}</style>" +
                string.Concat(Enumerable.Range(0,60).Select(i => $"<section style='background:blue!important'>Line {i}</section>")), "https://example.com/") with { IsCssEnabled=true };
            await view.ShowAsync(colored, transport, new() { PageTransparency = .6 });
            await view.View.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", """{"width":800,"height":600,"deviceScaleFactor":1,"mobile":false}""");
            Check(view.View.DefaultBackgroundColor.A == 0 && view.View.Opacity == 1 &&
                await view.InspectAsync("getComputedStyle(document.documentElement).backgroundColor") == "\"rgba(255, 255, 255, 0.4)\"" &&
                await view.InspectAsync("getComputedStyle(document.querySelector('section')).backgroundColor") == "\"rgba(0, 0, 0, 0)\"",
                "CSS background transparency overrides site and inline fills without reducing text opacity");
            for (int i = 0; i < 60; i++)
            {
                int y = (i * 347) % 5700;
                if (await view.InspectAsync($"scrollTo(0,{y});scrollY==={y} && [10,250,550].every(y=>document.elementFromPoint(70,y)?.tagName==='SECTION')") != "true")
                    throw new Exception("Empty or stale CSS scroll layout at " + y);
            }
            checks.Add("60 rapid scroll steps retain content at three viewport heights");
            await view.ShowAsync(colored, transport, new() { PreferTransparentBackground = false });
            Check(await view.InspectAsync("getComputedStyle(document.querySelector('section')).backgroundColor") == "\"rgb(0, 0, 255)\"",
                "turning transparency off restores the site fill");
            var old = view.ShowAsync(page, transport, new());
            var latest = PageParser.Parse("<style>p{font-size:30px}</style><p id='latest'>Latest</p>", "https://example.com/latest") with { IsCssEnabled=true };
            await view.ShowAsync(latest, transport, new()).WaitAsync(TimeSpan.FromSeconds(20)); await old;
            Check((await view.InspectAsync("document.body.textContent")).Contains("Latest"), "rapid CSS document changes cannot publish an older result");
            Check(view.View.CoreWebView2.Profile.IsInPrivateModeEnabled && !view.View.CoreWebView2.Settings.IsScriptEnabled, "production controller enforces private mode and disables engine page scripts");
        }
        finally { await view.DisposeAsync(); host.Close(); }
        Check(!view.IsCleanupPending, "closing the production CSS view releases its owned browser profile");
        return checks;
    }
}
