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
    internal static async Task<(string Html, int Errors)> ExecuteAsync(string html, string url, CancellationToken cancellation)
    {
        try
        {
            return await ExecuteCoreAsync(html, url, cancellation).ConfigureAwait(false);
        }
        catch (OperationCanceledException error) when (!cancellation.IsCancellationRequested) { throw new InvalidDataException("ページ内JSが実行時間の上限に達しました。", error); }
    }
    private static async Task<(string Html, int Errors)> ExecuteCoreAsync(string html, string url, CancellationToken cancellation)
    {
        if (html.Length > MAX_HTML_LENGTH)
            throw new InvalidDataException("JSの対象HTMLが大きすぎます。");
        using var originalContext = BrowsingContext.New(Configuration.Default);
        using var inert = await originalContext.OpenAsync(response => response.Address(url).Content(html), cancellation).ConfigureAwait(false);
        // The inert parser exposes fallback children. They must never supply scripts or media in JS mode.
        foreach (var fallback in inert.QuerySelectorAll("noscript")) fallback.Remove();
        var scripts = inert.QuerySelectorAll("script").Where(element => !element.HasAttribute("src") && IsClassicScript(element)).Select(element => element.TextContent).ToArray();
        if (scripts.Length > MAX_SCRIPT_COUNT || scripts.Sum(script => script.Length) > MAX_SCRIPT_LENGTH)
            throw new InvalidDataException("ページ内JSの容量・件数上限を超えました。");
        var permittedMedia = inert.QuerySelectorAll("img,video").Select(element => HtmlMediaReferences.Read(element, inert.BaseUri)).Where(reference => reference != null).ToHashSet();
        foreach (var element in inert.QuerySelectorAll("script,iframe,object,embed,link,meta[http-equiv=refresh]"))
            element.Remove();
        foreach (var element in inert.All)
            foreach (var attribute in element.Attributes.Where(attribute => attribute.Name.StartsWith("on", StringComparison.OrdinalIgnoreCase)).ToArray())
                element.RemoveAttribute(attribute.Name);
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
            int errors = 0;
            foreach (var script in scripts)
            {
                budget.Token.ThrowIfCancellationRequested();
                try
                {
                    document.ExecuteScript(script);
                }
                catch (Jint.Runtime.JavaScriptException)
                {
                    // An uncaught page exception ends this script only. Engine limits remain fatal.
                    budget.Token.ThrowIfCancellationRequested();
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
    private static bool IsClassicScript(IElement element) => (element.GetAttribute("type") ?? "").Trim().ToLowerInvariant() is "" or "text/javascript" or "application/javascript";
}
