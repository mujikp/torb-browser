using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Dom.Events;
using AngleSharp.Html.Parser;
using AngleSharp.Io;
using AngleSharp.Js;
using Jint;
namespace TORB;

internal static class InlinePageScript
{
    private const int MAX_SCRIPT_LENGTH = 500_000, MAX_SCRIPT_COUNT = 32, MAX_HTML_LENGTH = 2_000_000;
    private const int MAX_EXTERNAL_FILES = 64, MAX_EXTERNAL_BYTES = 8 * 1024 * 1024;
    internal static async Task<(string Html, int Errors)> ExecuteAsync(string html, string url, CancellationToken cancellation, PageResources? resources = null, TorWebClient? transport = null)
    {
        try
        {
            return await ExecuteCoreAsync(html, url, cancellation, resources, transport).ConfigureAwait(false);
        }
        catch (OperationCanceledException error) when (!cancellation.IsCancellationRequested) { throw new InvalidDataException("ページ内JSが実行時間の上限に達しました。", error); }
    }
    private static async Task<(string Html, int Errors)> ExecuteCoreAsync(string html, string url, CancellationToken cancellation, PageResources? resources = null, TorWebClient? transport = null)
    {
        if (html.Length > MAX_HTML_LENGTH)
            throw new InvalidDataException("JSの対象HTMLが大きすぎます。");
        using var originalContext = BrowsingContext.New(Configuration.Default);
        using var inert = await originalContext.OpenAsync(response => response.Address(url).Content(html), cancellation).ConfigureAwait(false);
        // The inert parser exposes fallback children. They must never supply scripts or media in JS mode.
        foreach (var fallback in inert.QuerySelectorAll("noscript")) fallback.TextContent = "";
        var elements = inert.QuerySelectorAll("script").ToArray();
        var scripts = new List<(string Code, Uri? Address)>();
        var captured = new Dictionary<IElement, CapturedScript>();
        var deferred = new List<(string Code, Uri? Address)>();
        var downloads = new Dictionary<Uri, byte[]>();
        var origin = Uri.TryCreate(new Uri(url), inert.QuerySelector("base[href]")?.GetAttribute("href"), out var declared) ? declared : new Uri(url);
        int errors = 0, inlineSize = 0, externalBytes = 0, inlineCount = 0, externalCount = 0;
        foreach (var element in elements)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!element.HasAttribute("src"))
            {
                if (!IsClassicScript(element)) continue;
                inlineSize += element.TextContent.Length;
                if (++inlineCount > MAX_SCRIPT_COUNT || inlineSize > MAX_SCRIPT_LENGTH)
                    throw new InvalidDataException("ページ内JSの容量・件数上限を超えました。");
                scripts.Add((element.TextContent, null));
                captured.Add(element, new(element.TextContent, null));
                continue;
            }
            if (resources?.Runner != null && element.HasAttribute("nomodule")) continue;
            string? src = element.GetAttribute("src");
            if (resources == null || transport == null || string.IsNullOrWhiteSpace(src) ||
                !Uri.TryCreate(origin, src, out var address) || !resources.Allows(address, "JS")) continue;
            if (!IsClassicScript(element))
            {
                if (element.GetAttribute("type") == "module") { resources.RecordScript(address, "Module unsupported"); errors++; }
                continue;
            }
            resources.RecordScript(address, "Loading");
            if (++externalCount > MAX_EXTERNAL_FILES || externalBytes >= MAX_EXTERNAL_BYTES)
            { resources.RecordScript(address, "Size or count limit"); errors++; continue; }
            try
            {
                if (!downloads.TryGetValue(address, out var bytes))
                {
                    bytes = await transport.GetScriptAsync(address, resources, cancellation).ConfigureAwait(false);
                    downloads.Add(address, bytes);
                }
                externalBytes += bytes.Length;
                if (externalBytes > MAX_EXTERNAL_BYTES) { resources.RecordScript(address, "Size or count limit"); errors++; continue; }
                var body = TorWebClient.DecodeScript(bytes, element.GetAttribute("integrity"));
                captured.Add(element, new(body, address));
                (element.HasAttribute("defer") && !element.HasAttribute("async") ? deferred : scripts).Add((body, address));
            }
            catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or ArgumentException)
            { resources.RecordScript(address, "Load failed"); errors++; }
        }
        scripts.AddRange(deferred);
        var permittedMedia = inert.QuerySelectorAll("img,video").Select(element => HtmlMediaReferences.Read(element, inert.BaseUri)).Where(reference => reference != null).ToHashSet();
        var runner = downloads.Count == 0 ? null : resources?.Runner;
        // Hydration compares node positions. Keep inert placeholders until the browser snapshot finishes.
        foreach (var element in inert.QuerySelectorAll("iframe,object,embed,link,meta[http-equiv=refresh]"))
        {
            if (runner != null && element.LocalName == "iframe")
            {
                element.RemoveAttribute("src");
                element.RemoveAttribute("srcdoc");
                element.SetAttribute("sandbox", "");
            }
            else element.Remove();
        }
        foreach (var element in inert.All)
            foreach (var attribute in element.Attributes.Where(attribute => attribute.Name.StartsWith("on", StringComparison.OrdinalIgnoreCase)).ToArray())
                element.RemoveAttribute(attribute.Name);
        var snapshotUrl = "https://torb.invalid" + new Uri(url).PathAndQuery;
        var assetRoot = "https://torb.invalid/" + Guid.NewGuid().ToString("N");
        var supplied = new Dictionary<string, CapturedScript>();
        foreach (var element in elements)
        {
            if (runner != null && captured.TryGetValue(element, out var body))
            {
                var path = assetRoot + "/" + supplied.Count + ".js" + body.Address?.Query;
                supplied.Add(path, body);
                element.TextContent = "";
                element.RemoveAttribute("integrity");
                element.RemoveAttribute("crossorigin");
                element.RemoveAttribute("nonce");
                if (body.Address == null) { element.RemoveAttribute("defer"); element.RemoveAttribute("async"); }
                element.SetAttribute("src", path);
            }
            else if (runner != null && !element.HasAttribute("src") && !IsClassicScript(element)) continue;
            else
            {
                var marker = inert.CreateElement("script");
                marker.SetAttribute("type", "application/octet-stream");
                element.Replace(marker);
            }
        }
        if (runner != null)
        {
            errors += await YahooScriptDependency.AddAsync(captured.Values, supplied, resources!, transport!, cancellation).ConfigureAwait(false);
            var snapshot = await runner(snapshotUrl, "<!doctype html>" + inert.DocumentElement!.OuterHtml, supplied, resources!, cancellation).ConfigureAwait(false);
            if (snapshot.Html.Length > MAX_HTML_LENGTH) throw new InvalidDataException("JSが生成した本文が大きすぎます。");
            using var rendered = new HtmlParser().ParseDocument(snapshot.Html);
            foreach (var element in rendered.QuerySelectorAll("noscript,script,iframe,object,embed,link,meta[http-equiv=refresh]")) element.Remove();
            if (new Uri(url).IdnHost == "news.yahoo.co.jp")
                YahooNewsImages.Restore(inert, rendered);
            foreach (var element in rendered.QuerySelectorAll("img,video").ToArray())
                if (!permittedMedia.Contains(HtmlMediaReferences.Read(element, origin.AbsoluteUri))) element.Remove();
            return (rendered.DocumentElement!.OuterHtml, errors + snapshot.Errors);
        }
        var network = new BlockedPageRequester();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        budget.CancelAfter(TimeSpan.FromSeconds(3));
        var configuration = Configuration.Default.WithOnly<IRequester>(network).WithOnly<ICookieProvider>(new NoPageCookies())
            .With(new EngineCreator((window, options) => new Engine(options.MaxStatements(50_000).TimeoutInterval(TimeSpan.FromMilliseconds(300)).LimitMemory(32 * 1024 * 1024).LimitRecursion(32).CancellationToken(budget.Token))))
            .WithJs(new JsScriptingOptions { MaxCallStackDepth = 32 });
        using var context = BrowsingContext.New(configuration);
        using var document = await context.OpenAsync(response => response.Address(url).Content(inert.DocumentElement!.OuterHtml), budget.Token).ConfigureAwait(false);
        try
        {
            document.ExecuteScript("(() => { const deny = function() { throw new Error('External communication and asynchronous execution are disabled'); }; for (const name of ['setTimeout','setInterval','requestAnimationFrame','queueMicrotask','fetch','XMLHttpRequest','WebSocket','EventSource','Worker','SharedWorker','open']) { Object.defineProperty(globalThis, name, { value: deny, writable: false, configurable: false }); } if (typeof navigator !== 'undefined' && navigator !== null) Object.defineProperty(navigator, 'sendBeacon', { value: deny, writable: false, configurable: false }); })();");
            foreach (var (script, address) in scripts)
            {
                budget.Token.ThrowIfCancellationRequested();
                try
                {
                    document.ExecuteScript(script);
                    if (address != null) resources!.RecordScript(address, "Executed");
                }
                catch (Jint.Runtime.JavaScriptException)
                {
                    // An uncaught page exception ends this script only. Engine limits remain fatal.
                    budget.Token.ThrowIfCancellationRequested();
                    if (address != null) resources!.RecordScript(address, "Execution failed");
                    errors++;
                }
                catch (Exception error) when (error is not OperationCanceledException) { throw new InvalidDataException("ページ内JSを停止しました（エラー、時間、実行量またはメモリの制限）。", error); }
            }
            document.Dispatch(new Event("DOMContentLoaded"));
            document.DefaultView?.Dispatch(new Event("load"));
            budget.Token.ThrowIfCancellationRequested();
            foreach (var element in document.QuerySelectorAll("noscript,script,iframe,object,embed,link,meta[http-equiv=refresh]"))
                element.Remove();
            foreach (var element in document.QuerySelectorAll("img,video").ToArray())
                if (!permittedMedia.Contains(HtmlMediaReferences.Read(element, document.BaseUri)))
                    element.Remove();
            string transformed = document.DocumentElement!.OuterHtml;
            if (transformed.Length > MAX_HTML_LENGTH)
                throw new InvalidDataException("JSが生成した本文が大きすぎます。");
            return (transformed, errors);
        }
        catch (Exception error) when (error is not OperationCanceledException && error is not InvalidDataException)
        {
            cancellation.ThrowIfCancellationRequested();
            throw new InvalidDataException("ページ内JSを停止しました（エラーまたは実行制限）。", error);
        }
        finally { budget.Cancel(); }
    }
    private static bool IsClassicScript(IElement element) => (element.GetAttribute("type") ?? "").Trim().ToLowerInvariant() is "" or "text/javascript" or "application/javascript" or "application/x-javascript" or "text/ecmascript" or "application/ecmascript";
}
