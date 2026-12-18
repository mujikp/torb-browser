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
                await ClickAsync(view, point.Item1, point.Item2);
                if (count()!=++before) throw new Exception("CSS pointer hit does not route exactly once at zoom " + zoom);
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
    private static async Task ClickAsync(CssDocumentView view, double x, double y)
    {
        string point = JsonSerializer.Serialize(new { x, y });
        await view.InspectAsync("(()=>{let p=" + point + ";let element=document.elementFromPoint(p.x,p.y);element?.dispatchEvent(new MouseEvent('click',{bubbles:true,cancelable:true,clientX:p.x,clientY:p.y,button:0}));})()");
        await Task.Delay(30);
    }
}
