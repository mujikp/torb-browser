using System.Text.Json;
using ConvenienceApps;

namespace TORB;

public sealed class BookmarkStore
{
    private readonly string path;
    private List<Bookmark> items = [];
    public IReadOnlyList<Bookmark> Items => items.AsReadOnly();
    public bool LoadFailed
    {
        get;
    }
    public BookmarkStore(string path)
    {
        this.path = Path.GetFullPath(path);
        if (!File.Exists(this.path))
            return;
        try
        {
            if (new FileInfo(this.path).Length > 1024 * 1024)
                throw new InvalidDataException();
            var loaded = JsonSerializer.Deserialize<List<Bookmark>>(File.ReadAllText(this.path)) ?? throw new InvalidDataException();
            if (loaded.Any(x => x == null || x.Title == null || !Uri.TryCreate(x.Url, UriKind.Absolute, out var uri) || !UrlPolicy.Allowed(uri)))
                throw new InvalidDataException();
            items = loaded.DistinctBy(x => x.Url, StringComparer.Ordinal).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { LoadFailed = true; }
    }
    public void Add(string title, Uri uri)
    {
        if (!UrlPolicy.Allowed(uri))
            throw new InvalidDataException("HTTPSのページだけを登録できます。");
        title = string.IsNullOrWhiteSpace(title) ? uri.Host : title.Trim();
        var updated = items.Where(x => x.Url != uri.AbsoluteUri).Append(new Bookmark(title, uri.AbsoluteUri)).ToList();
        Save(updated);
    }
    public void Remove(string url) => Save(items.Where(x => x.Url != url).ToList());
    private void Save(List<Bookmark> updated)
    {
        if (LoadFailed)
            throw new InvalidDataException("お気に入りを読み込めません。元のファイルは保持しています。");
        var json = JsonSerializer.Serialize(updated, new JsonSerializerOptions { WriteIndented = true });
        if (System.Text.Encoding.UTF8.GetByteCount(json) > 1024 * 1024)
            throw new InvalidDataException("お気に入りの保存容量を超えています。");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        AtomicTextFile.WriteAllText(path, json);
        items = updated;
    }
}
