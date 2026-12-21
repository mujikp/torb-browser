using System.Collections.Concurrent;
namespace TORB;

internal sealed class PageResources(Uri page, DomainPermissionStore saved)
{
    private readonly ConcurrentDictionary<(Uri Address, string Kind), byte> files = new();
    private volatile Dictionary<string, bool?> temporary = new();
    private long changes;
    private readonly ConcurrentDictionary<Uri, string> scriptResults = new();
    internal void RecordScript(Uri address, string status) => scriptResults[address] = status;
    internal string? ScriptResult(Uri address) => scriptResults.GetValueOrDefault(address);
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
        if ((kind == "JS" || address.IdnHost != page.IdnHost) && files.Count < 512 && files.TryAdd((address, kind), 0)) Discovered?.Invoke();
        if (kind == "JS") return Choice(address.IdnHost) == true;
        if (address.IdnHost == page.IdnHost) return true;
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
