using TORB;
using System.Text.Json;

internal static class SearchProbe
{
    internal static async Task Timing()
    {
        using var client = new TorWebClient(TorSession.SocksPort);
        for (var run=0;run<2;run++)
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var page=await client.GetAsync(BrowserInput.Search("生成AI 使い方"),default);
            Console.WriteLine(JsonSerializer.Serialize(new {run,totalMs=watch.Elapsed.TotalMilliseconds,characters=page.Spans.Sum(x=>x.Text.Length)}));
        }
    }
    internal static async Task RunChosen()
    {
        using var client = new TorWebClient(TorSession.SocksPort);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        foreach (var query in new[] { "Tor Project", "生成AI 使い方" })
        {
            var page = await client.GetAsync(BrowserInput.Resolve(query),timeout.Token);
            var links = page.Spans.Where(x=>x.Link!=null).Select(x=>new Uri(x.Link!)).Where(x=>x.Scheme=="https" && !x.Host.EndsWith("duckduckgo.com",StringComparison.OrdinalIgnoreCase)).DistinctBy(x=>x.AbsoluteUri).ToArray();
            if (links.Length < 3) throw new Exception("Search results not available under the current Tor connection.");
            Console.WriteLine($"PASS actual default search without JS: {query}; result links={links.Length}");
            if (query == "Tor Project")
            {
                var target = links.First(x=>x.Host=="www.torproject.org" && x.AbsolutePath=="/");
                var destination = await client.GetAsync(target,timeout.Token);
                if (destination.Spans.Sum(x=>x.Text.Length)<100) throw new Exception("Result destination not readable");
                Console.WriteLine("PASS following actual search result opens the destination as readable text through Tor");
            }
        }
    }
    internal static async Task Run(bool japanese = false)
    {
        using var client = new TorWebClient(TorSession.SocksPort);
        var candidates = new[]
        {
            (Name:"DuckDuckGo Lite", Url:"https://lite.duckduckgo.com/lite/?q=Tor%20Project"),
            (Name:"DuckDuckGo HTML", Url:"https://html.duckduckgo.com/html/?q=Tor%20Project"),
            (Name:"Mojeek", Url:"https://www.mojeek.com/search?q=Tor%20Project"),
            (Name:"Brave Search", Url:"https://search.brave.com/search?q=Tor%20Project")
        };
        if (japanese) candidates = candidates.Take(2).Select(x => (x.Name,x.Url.Replace("Tor%20Project",Uri.EscapeDataString("生成AI 使い方")))).ToArray();
        var results = await Task.WhenAll(candidates.Select(async candidate =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var page = await client.GetAsync(new Uri(candidate.Url),timeout.Token);
                var text = string.Concat(page.Spans.Select(x=>x.Text));
                var links = page.Spans.Where(x=>x.Link != null).Select(x=>new Uri(x.Link!)).Select(link =>
                {
                    if (link.Host.EndsWith("duckduckgo.com",StringComparison.OrdinalIgnoreCase))
                    {
                        var target = System.Web.HttpUtility.ParseQueryString(link.Query)["uddg"];
                        if (Uri.TryCreate(target,UriKind.Absolute,out var destination)) return destination;
                    }
                    return link;
                }).ToArray();
                var targets = japanese ? links.Where(x=>x.Scheme=="https" && !x.Host.EndsWith("duckduckgo.com",StringComparison.OrdinalIgnoreCase)).Select(x=>x.AbsoluteUri).Distinct().Count() : links.Where(x=>x.Host=="torproject.org" || x.Host.EndsWith(".torproject.org",StringComparison.OrdinalIgnoreCase)).Select(x=>x.AbsoluteUri).Distinct().Count();
                return new { candidate.Name, candidate.Url, Success=targets>0, ResultLinks=targets, Characters=text.Length, Seconds=Math.Round(watch.Elapsed.TotalSeconds,1), Message=targets>0?"result links retrieved":text[..Math.Min(240,text.Length)].Replace('\n',' ') };
            }
            catch (Exception e) { return new { candidate.Name,candidate.Url,Success=false,ResultLinks=0,Characters=0,Seconds=0d,Message=e is HttpRequestException h ? $"HTTP/network failure: {h.StatusCode}" : e.GetType().Name }; }
        }));
        Console.WriteLine(JsonSerializer.Serialize(results,new JsonSerializerOptions{WriteIndented=true}));
    }
}
