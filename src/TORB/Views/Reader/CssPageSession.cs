namespace TORB.Desktop;
internal sealed class CssPageSession : IAsyncDisposable
{
    internal string Url { get; } = "https://torb.invalid/" + Guid.NewGuid().ToString("N");
    internal CssPageSnapshot? Snapshot { get; set; }
    private readonly CancellationTokenSource lifetime = new();
    internal CancellationToken Token { get; }
    internal bool IsHostNavigationPending { get; set; }
    private readonly DocumentMediaSession media;
    private readonly Dictionary<string, Task<RasterImageData>> images = [];
    private readonly List<IDisposable> streams = [];
    private bool isDisposed;
    internal CssPageSession(TorWebClient transport, PageResources? resources = null) { media = new(transport, resources); Token = lifetime.Token; }
    internal Task<RasterImageData> GetImageAsync(string source)
    {
        ObjectDisposedException.ThrowIf(isDisposed, this);
        if (!images.TryGetValue(source, out var loading)) images[source] = loading = media.GetImageAsync(source, Token);
        return loading;
    }
    internal bool Own(IDisposable stream)
    {
        if (isDisposed) { stream.Dispose(); return false; }
        streams.Add(stream); return true;
    }
    internal void Stop() { if (!isDisposed) { lifetime.Cancel(); media.Cancel(); } }
    public async ValueTask DisposeAsync()
    {
        if (isDisposed) return;
        Stop(); isDisposed = true; await media.CloseAsync();
        foreach (var stream in streams) stream.Dispose(); streams.Clear(); images.Clear(); Snapshot = null; lifetime.Dispose();
    }
}
