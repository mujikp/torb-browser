using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using System.Text.Json;
using ConvenienceApps;
namespace TORB;

public sealed class SiteRuleStore
{
    private readonly string path;
    public IReadOnlyList<SiteRule> Items { get; private set; } = [];
    public bool LoadFailed
    {
        get;
    }
    public SiteRuleStore(string? path = null)
    {
        this.path = path ?? Path.Combine(Path.GetDirectoryName(AppearanceStore.DefaultDirectory)!, "site-rules.json");
        if (!File.Exists(this.path))
            return;
        try
        {
            if (new FileInfo(this.path).Length > 256 * 1024)
                throw new InvalidDataException();
            var items = JsonSerializer.Deserialize<List<SiteRule>>(File.ReadAllText(this.path)) ?? throw new InvalidDataException();
            foreach (var item in items)
                Validate(item);
            Items = items.DistinctBy(x => x.Domain).ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or FormatException) { LoadFailed = true; }
    }
    private static void Validate(SiteRule item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Domain) || string.IsNullOrWhiteSpace(item.Selector)) throw new InvalidDataException("タグ指定が不正です。");
        if (item.Domain.Length > 253 || !UrlPolicy.Allowed(new Uri("https://" + item.Domain + "/")) || item.Domain != new Uri("https://" + item.Domain + "/").IdnHost || string.IsNullOrWhiteSpace(item.Selector) || item.Selector.Length > 4096)
            throw new InvalidDataException("タグ指定が不正です。");
        using var doc = new HtmlParser().ParseDocument("<body></body>");
        try
        {
            doc.QuerySelector(item.Selector);
        }
        catch { throw new InvalidDataException("タグ指定を読み込めません。"); }
    }
    public void Save(Uri uri, string selector)
    {
        var rule = new SiteRule(uri.IdnHost, selector);
        Validate(rule);
        Write(Items.Where(x => x.Domain != rule.Domain).Append(rule).ToArray());
    }
    public void Remove(string domain) => Write(Items.Where(x => x.Domain != domain).ToArray());
    private void Write(IReadOnlyList<SiteRule> updated)
    {
        if (LoadFailed)
            throw new InvalidDataException("タグ設定の原本を保持しています。");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(updated);
        if (json.Length > 128 * 1024)
            throw new InvalidDataException("タグ設定の保存容量を超えました。");
        AtomicTextFile.WriteAllText(path, json);
        Items = updated;
    }
}
