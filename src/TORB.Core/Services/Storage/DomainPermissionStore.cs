using ConvenienceApps;
using System.Text.Json;
namespace TORB;

internal sealed class DomainPermissionStore
{
    private const int MAX_BYTES = 128 * 1024;
    private readonly string path;
    private volatile Dictionary<string, bool> rules = new();
    internal bool LoadFailed { get; }
    internal IReadOnlyDictionary<string, bool> Rules => rules;
    internal long Version { get; private set; }

    internal DomainPermissionStore(string root)
    {
        path = Path.Combine(root, "external-domains.json");
        if (!File.Exists(path)) return;
        try
        {
            if (new FileInfo(path).Length > MAX_BYTES) throw new InvalidDataException();
            var saved = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(path)) ?? throw new InvalidDataException();
            foreach (var host in saved.Keys) Validate(host);
            rules = saved;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or FormatException)
        { LoadFailed = true; }
    }

    private static void Validate(string host)
    {
        if (host.Length is 0 or > 253 || !Uri.TryCreate("https://" + host + "/", UriKind.Absolute, out var uri) ||
            !UrlPolicy.Allowed(uri) || uri.IdnHost != host) throw new InvalidDataException("Invalid external domain.");
    }

    internal void Save(IReadOnlyDictionary<string, bool?> changes)
    {
        if (LoadFailed) throw new InvalidDataException("External domain settings could not be loaded.");
        var updated = new Dictionary<string, bool>(rules);
        foreach (var (host, value) in changes)
        {
            Validate(host);
            if (value.HasValue) updated[host] = value.Value;
            else updated.Remove(host);
        }
        var json = JsonSerializer.Serialize(updated);
        if (json.Length > MAX_BYTES) throw new InvalidDataException("External domain settings exceed the limit.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        AtomicTextFile.WriteAllText(path, json);
        rules = updated;
        Version++;
    }
}
