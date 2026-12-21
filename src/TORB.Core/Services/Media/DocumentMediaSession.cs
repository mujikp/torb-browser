namespace TORB;
internal sealed class DocumentMediaSession
{
    private readonly TorWebClient transport;
    private readonly VideoAssetCache videoCache;
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim slots = new(2);
    private readonly List<Task> tasks = [];
    private readonly object gate = new();
    private long imageBytes;
    private Task? closing;
    private readonly PageResources? resources;
    internal DocumentMediaSession(TorWebClient transport, PageResources? resources = null)
    { this.transport = transport; this.resources = resources; videoCache = new(transport, resources); }
    internal Task<RasterImageData> GetImageAsync(string source, CancellationToken cancellation)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closing != null, this);
            var task = LoadImageAsync(source, cancellation);
            tasks.Add(task);
            return task;
        }
    }
    private async Task<RasterImageData> LoadImageAsync(string source, CancellationToken cancellation)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        await slots.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            resources?.Record(new Uri(source), "Image", "Loading");
            var bytes = await transport.GetImageBytesAsync(new Uri(source), deadline.Token, uri => resources?.Allows(uri, "Image") ?? true).ConfigureAwait(false);
            var image = await Task.Run(() => SafeRasterDecoder.DecodePage(bytes), deadline.Token).ConfigureAwait(false);
            if (Interlocked.Add(ref imageBytes, image.Png.Length) > 24 * 1024 * 1024)
                throw new InvalidDataException("Page images exceed the memory budget.");
            resources?.Record(new Uri(source), "Image", "Loaded");
            return image;
        }
        catch (Exception error)
        {
            resources?.Record(new Uri(source), "Image", error is OperationCanceledException ? "Stopped" : "Load failed");
            throw;
        }
        finally { slots.Release(); }
    }
    internal Task<string> GetVideoAsync(string source, CancellationToken cancellation) => videoCache.GetVideoAsync(source, cancellation);
    internal Task ClearVideosAsync() => videoCache.ClearVideosAsync();
    internal void Cancel() { lifetime.Cancel(); videoCache.Cancel(); }
    internal Task CloseAsync()
    {
        lock (gate) return closing ??= CloseCoreAsync();
    }
    private async Task CloseCoreAsync()
    {
        lifetime.Cancel();
        Task[] pending; lock (gate) pending = tasks.ToArray();
        try { await Task.WhenAll(pending).ConfigureAwait(false); }
        catch (Exception error) when (error is OperationCanceledException || pending.Any(task => task.IsFaulted))
        { ObservedFailures = pending.Count(task => task.IsFaulted); }
        await videoCache.CloseAsync().ConfigureAwait(false);
        slots.Dispose(); lifetime.Dispose();
    }
    internal int ObservedFailures { get; private set; }
}
