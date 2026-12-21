using TORB.Desktop;
using System.Text.Json;
namespace TORB.LayoutVerification;
internal static class CssPointerTests
{
    internal static async Task<IReadOnlyList<string>> Run(CssDocumentView view, Func<int> count)
    {
        var checks = new List<string>();
        var core = view.View.CoreWebView2;
        await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", "{\"width\":800,\"height\":600,\"deviceScaleFactor\":1,\"mobile\":false}");
        foreach (double zoom in new[] { 1d, 1.5d })
        {
            await view.InspectAsync("document.documentElement.style.zoom='" + zoom.ToString(System.Globalization.CultureInfo.InvariantCulture) + "';document.querySelector('#target').scrollIntoView({block:'center'})");
            using var box = JsonDocument.Parse(await view.InspectAsync("(()=>{let r=document.querySelector('#target').getBoundingClientRect();return {x:r.x,y:r.y,w:r.width,h:r.height,cursor:getComputedStyle(document.querySelector('#target')).cursor}})()"));
            var bounds = box.RootElement;
            double x=bounds.GetProperty("x").GetDouble(), y=bounds.GetProperty("y").GetDouble(), width=bounds.GetProperty("w").GetDouble(), height=bounds.GetProperty("h").GetDouble();
            int before=count();
            foreach (var point in new[] { (x+width/2,y+height/2), (x+1,y+height/2), (x+width-1,y+height/2), (x+width/2,y+1), (x+width/2,y+height-1) })
            {
                var hit = await ClickAsync(view, point.Item1, point.Item2);
                if (hit != "\"target\"") throw new Exception($"Unexpected hit at {point}: {hit}");
                // NavigationStarting arrives asynchronously after DOM dispatch returns.
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                while (count() == before && elapsed.Elapsed < TimeSpan.FromSeconds(2)) await Task.Delay(10);
                if (count() != before + 1)
                    throw new Exception($"CSS pointer zoom {zoom}, position {point}, expected {before + 1}, received {count()}");
                before++;
            }
            checks.Add("engine hit test and default click at center, both ends and vertical padding route once after scroll at zoom " + zoom);
            await ClickAsync(view, x+width+4, y+height/2);
            await ClickAsync(view, x+width/2, y+height+4);
            if (count()!=before || bounds.GetProperty("cursor").GetString()!="pointer") throw new Exception("CSS pointer region or cursor mismatch");
            checks.Add("adjacent space does not activate the link and the anchor cursor is pointer at zoom " + zoom);
        }
        await core.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride", "{}");
        return checks;
    }
    private static async Task<string> ClickAsync(CssDocumentView view, double x, double y)
    {
        string point = JsonSerializer.Serialize(new { x, y });
        var hit = await view.InspectAsync("(()=>{let p=" + point + ";let element=document.elementFromPoint(p.x,p.y);element?.dispatchEvent(new MouseEvent('click',{bubbles:true,cancelable:true,clientX:p.x,clientY:p.y,button:0}));return element?.id || [element?.tagName,innerWidth,innerHeight,scrollY,document.querySelector('#target').getBoundingClientRect()]})()");
        await Task.Delay(30);
        return hit;
    }
}
