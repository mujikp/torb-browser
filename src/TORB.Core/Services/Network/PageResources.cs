using System.Collections.Concurrent;
using AngleSharp.Html.Parser;
namespace TORB;

internal sealed class PageResources(Uri page, DomainPermissionStore saved)
{
    private readonly ConcurrentDictionary<(Uri Address, string Kind), byte> files = new();
    private volatile Dictionary<string, bool?> temporary = new();
    private long changes;
    private readonly ConcurrentDictionary<(Uri, string), string> results = new();
    internal event Action? StatusChanged;
    internal void Record(Uri address, string kind, string status)
    {
        results[(address, kind)] = status;
        StatusChanged?.Invoke();
    }
    internal string? Result(Uri address, string kind) => results.GetValueOrDefault((address, kind));
    internal bool AutoImages { get; set; }
    internal bool AutoVideos { get; set; }
    internal bool ShowAfterLoad { get; set; }

    internal void Discover(TextPage source, CancellationToken token)
    {
        if (source.SourceHtml == null) return;
        using var html = new HtmlParser(new HtmlParserOptions { IsScripting = true }).ParseDocument(source.OriginalSourceHtml ?? source.SourceHtml);
        var origin = Uri.TryCreate(page, html.QuerySelector("base[href]")?.GetAttribute("href"), out var declared) ? declared : page;
        foreach (var element in html.QuerySelectorAll("script[src],link[rel][href],img,video"))
        {
            token.ThrowIfCancellationRequested();
            if (element.LocalName == "script")
            {
                if (Runner != null && element.HasAttribute("nomodule")) continue;
                if (Uri.TryCreate(origin, element.GetAttribute("src"), out var uri)) Allows(uri, "JS");
            }
            else if (element.LocalName == "link")
            {
                var rel = element.GetAttribute("rel")!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (!element.HasAttribute("disabled") && rel.Contains("stylesheet", StringComparer.OrdinalIgnoreCase) &&
                    !rel.Contains("alternate", StringComparer.OrdinalIgnoreCase) &&
                    Uri.TryCreate(origin, element.GetAttribute("href"), out var uri)) Allows(uri, "CSS");
            }
            else if (HtmlMediaReferences.Read(element, page.AbsoluteUri) is { } reference)
                Allows(new Uri(reference.Url), reference.Kind.ToString());
        }
    }

    internal PageExecutionOptions EnableGranted(PageExecutionOptions options, AppearanceSettings appearance, IEnumerable<string>? selected = null)
    {
        var kinds = Files.Where(file => Choice(file.Address.IdnHost) == true &&
            (selected == null || selected.Contains(file.Address.IdnHost))).Select(file => file.Kind).ToHashSet();
        AutoImages = !appearance.ShowPageImages && (kinds.Contains("Image") || AutoImages && HasGrant("Image"));
        AutoVideos = !appearance.ShowPageVideos && (kinds.Contains("Video") || AutoVideos && HasGrant("Video"));
        return new(options.IsCssEnabled || kinds.Contains("CSS"), options.IsScriptEnabled || kinds.Contains("JS"));
    }

    private bool HasGrant(string kind) => Files.Any(file => file.Kind == kind && Choice(file.Address.IdnHost) == true);
    internal void RecordScript(Uri address, string status) => Record(address, "JS", status);
    internal string? ScriptResult(Uri address) => Result(address, "JS");
    internal (long Saved, long Temporary) Version => (saved.Version, changes);
    internal IReadOnlyList<(Uri Address, string Kind)> Files => files.Keys.ToArray();
    internal ScriptSnapshotRunner? Runner { get; set; }
    internal event Action? Discovered;
    internal HashSet<string> ReviewedHosts { get; } = new(StringComparer.Ordinal);

    internal bool HasTemporaryChoice(string domain) => temporary.ContainsKey(domain);
    internal bool? Choice(string domain) => temporary.TryGetValue(domain, out var once) ? once :
        saved.Rules.TryGetValue(domain, out var stored) ? stored : null;

    internal bool DefaultAllowed(string domain, string kind, bool allowOtherCss) =>
        kind != "JS" && domain == page.IdnHost || kind == "CSS" && (allowOtherCss || page.IdnHost == "www.yahoo.co.jp" && domain == "s.yimg.jp");

    internal bool Allows(Uri address, string kind, bool allowOtherCss = false)
    {
        if (!UrlPolicy.Allowed(address)) return false;
        if (files.Count < 512 && files.TryAdd((address, kind), 0)) Discovered?.Invoke();
        if (kind == "JS" || kind == "Image" && AutoImages || kind == "Video" && AutoVideos)
            return Choice(address.IdnHost) == true;
        return Choice(address.IdnHost) ?? DefaultAllowed(address.IdnHost, kind, allowOtherCss);
    }

    internal void Apply(IReadOnlyDictionary<string, bool?> decisions, bool persist)
    {
        if (persist) saved.Save(decisions);
        var next = new Dictionary<string, bool?>(temporary);
        foreach (var (domain, decision) in decisions)
        {
            if (persist) next.Remove(domain);
            else next[domain] = decision;
        }
        temporary = next;
        changes++;
    }
}
