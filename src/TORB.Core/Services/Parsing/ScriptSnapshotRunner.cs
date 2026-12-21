namespace TORB;

internal sealed record CapturedScript(string Code, Uri? Address);
internal delegate Task<(string Html, int Errors)> ScriptSnapshotRunner(string url, string html,
    IReadOnlyDictionary<string, CapturedScript> scripts, PageResources resources, CancellationToken token);
