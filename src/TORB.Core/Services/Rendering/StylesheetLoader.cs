using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
namespace TORB;

internal sealed class StylesheetLoader(Uri page, bool allowOtherHosts, TorWebClient transport, PageResources? resources = null)
{
    private const int MAX_FILES = 8, MAX_DEPTH = 4, MAX_TOTAL = 2 * CssStylePolicy.MAX_CSS_BYTES;
    private readonly Dictionary<Uri, (string Css, Uri Url)> files = [];
    private int total, requests;
    private readonly HashSet<Uri> importing = [];
    internal string? Warning { get; private set; }
    internal IEnumerable<Uri> Sources => files.Values.Select(file => file.Url);
    internal bool Allows(Uri target) => resources?.Allows(target, "CSS", allowOtherHosts) ?? UrlPolicy.Allowed(target) &&
        (allowOtherHosts || page.IdnHost.Equals(target.IdnHost, StringComparison.OrdinalIgnoreCase) ||
         page.IdnHost == "www.yahoo.co.jp" && target.IdnHost == "s.yimg.jp");

    internal async Task<List<(string Css, string? Media)>> LoadAsync(TextPage source, CancellationToken token)
    {
        // Only the captured HTML may select network resources, even after a script replaces the entire head.
        using var html = new HtmlParser(new HtmlParserOptions { IsScripting = source.IsScriptEnabled }).ParseDocument(source.OriginalSourceHtml ?? source.SourceHtml ?? "");
        var origin = Uri.TryCreate(page, html.QuerySelector("base[href]")?.GetAttribute("href"), out var declared) ? declared : page;
        if (resources != null)
            foreach (var element in html.QuerySelectorAll("script[src]"))
                if (!(resources.Runner != null && element.HasAttribute("nomodule")) && Uri.TryCreate(origin, element.GetAttribute("src"), out var script)) resources.Allows(script, "JS");
        var result = new List<(string, string?)>();
        foreach (var element in html.QuerySelectorAll("style,link[rel][href]"))
        {
            token.ThrowIfCancellationRequested();
            if (element.HasAttribute("disabled") || element.GetAttribute("type") is { Length: > 0 } type &&
                !type.Equals("text/css", StringComparison.OrdinalIgnoreCase)) continue;
            string css;
            if (element.LocalName == "link")
            {
                var rel = element.GetAttribute("rel")!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (!rel.Contains("stylesheet", StringComparer.OrdinalIgnoreCase) || rel.Contains("alternate", StringComparer.OrdinalIgnoreCase)) continue;
                css = await FetchAsync(origin, element.GetAttribute("href"), 0, token).ConfigureAwait(false);
            }
            else css = await ExpandAsync(element.TextContent, origin, 0, token).ConfigureAwait(false);
            if (css.Length > 0) result.Add((css, element.GetAttribute("media")));
        }
        return result;
    }

    private async Task<string> FetchAsync(Uri origin, string? href, int depth, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(href) || !Uri.TryCreate(origin, href, out var address) || !Allows(address))
        { Warning ??= "css.host.blocked"; return ""; }
        if (depth > MAX_DEPTH || ++requests > MAX_FILES)
        { Warning = "css.limit"; return ""; }
        if (!importing.Add(address)) { Warning = "css.import.cycle"; return ""; }
        try
        {
            if (!files.TryGetValue(address, out var file))
            {
                resources?.Record(address, "CSS", "Loading");
                file = await transport.GetStylesheetAsync(address, Allows, token).ConfigureAwait(false);
                files.Add(address, file);
                resources?.Record(address, "CSS", "Loaded");
                if (address != file.Url) resources?.Record(file.Url, "CSS", "Loaded");
            }
            total += file.Css.Length;
            if (total > MAX_TOTAL) throw new InvalidDataException("css.total.limit");
            return await ExpandAsync(file.Css, file.Url, depth, token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException)
        { resources?.Record(address, "CSS", "Load failed"); Warning = "css.stylesheet.unavailable"; return ""; }
        finally { importing.Remove(address); }
    }

    private async Task<string> ExpandAsync(string css, Uri origin, int depth, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!css.Contains('@')) return CssStylePolicy.Sanitize(css);
        var rules = new CssParser().ParseStyleSheet(css).Rules;
        var output = new System.Text.StringBuilder();
        foreach (var rule in rules)
        {
            if (rule is ICssCharsetRule) continue;
            if (rule is not ICssImportRule import) break;
            string imported = await FetchAsync(origin, import.Href, depth + 1, token).ConfigureAwait(false);
            if (imported.Length == 0) continue;
            string media = import.Media.MediaText;
            if (string.IsNullOrWhiteSpace(media)) output.AppendLine(imported);
            else output.Append("@media ").Append(media).Append('{').Append(imported).AppendLine("}");
        }
        // Sanitization drops the original import rules, remote fonts and other URL-bearing declarations.
        return output.Append(CssStylePolicy.Sanitize(css)).ToString().Replace("</", @"<\2f ", StringComparison.Ordinal);
    }
}
