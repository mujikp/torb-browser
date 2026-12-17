using System.Collections.Concurrent;

namespace TORB;

internal sealed class PageMediaSession
{
    private readonly TorWebClient transport;
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim downloadSlots = new(2);
    private readonly object gate = new();
    private readonly List<Task> operations = [];
    private readonly HashSet<string> ownedFiles = [];
    private readonly ConcurrentDictionary<string, string> videos = new(StringComparer.Ordinal);
    internal readonly ConcurrentDictionary<string, InlineImageData> Images = new(StringComparer.Ordinal);
    private string? cacheDirectory;
    private bool isClosing;
    private int videoGeneration;
    private Task? closingTask;
    internal int ObservedTaskFailures { get; private set; }
    private long rasterBytes;
    internal int FailedImages { get; private set; }
    internal int CleanupFailures { get; private set; }
    internal bool HasOperations { get { lock (gate) return operations.Any(task => !task.IsCompleted); } }
    internal PageMediaSession(TorWebClient transport) => this.transport = transport;
    internal Task LoadImagesAsync(IEnumerable<string> sources, CancellationToken cancellation)
    {
        var task = LoadImagesCoreAsync(sources.Distinct(StringComparer.Ordinal).Take(12).ToArray(), cancellation);
        Track(task); return task;
    }
    private async Task LoadImagesCoreAsync(string[] sources, CancellationToken cancellation)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, cancellation); deadline.CancelAfter(TimeSpan.FromSeconds(25));
        var results = await Task.WhenAll(sources.Select(source => LoadImageAsync(source, deadline.Token))).ConfigureAwait(false);
        stop.Token.ThrowIfCancellationRequested(); cancellation.ThrowIfCancellationRequested();
        foreach (var result in results)
        {
            if (result.Image != null && Interlocked.Add(ref rasterBytes, result.Image.MetafileHex.Length / 2) <= 24 * 1024 * 1024) Images.TryAdd(result.Source, result.Image);
            else FailedImages++;
        }
    }
    private async Task<(string Source, InlineImageData? Image)> LoadImageAsync(string source, CancellationToken cancellation)
    {
        bool entered = false;
        try
        {
            await downloadSlots.WaitAsync(cancellation).ConfigureAwait(false); entered = true;
            var bytes = await transport.GetImageBytesAsync(new Uri(source), cancellation).ConfigureAwait(false);
            var image = await Task.Run(() => PageMediaRaster.Decode(bytes), cancellation).ConfigureAwait(false);
            return (source, image);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or NotSupportedException or FormatException or OperationCanceledException or System.Runtime.InteropServices.COMException or ArgumentException) { return (source, null); }
        finally { if (entered) downloadSlots.Release(); }
    }
    internal Task<string> GetVideoAsync(string source, CancellationToken cancellation)
    {
        var task = GetVideoCoreAsync(source, cancellation); Track(task); return task;
    }
    private async Task<string> GetVideoCoreAsync(string source, CancellationToken cancellation)
    {
        if (videos.TryGetValue(source, out var cached) && File.Exists(cached)) return cached;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, cancellation); deadline.CancelAfter(TimeSpan.FromSeconds(90));
        string path; int generation;
        lock (gate)
        {
            if (isClosing) throw new OperationCanceledException();
            generation = videoGeneration;
            if (ownedFiles.Count >= 4) throw new InvalidDataException("このページの動画キャッシュは4件までです。");
            cacheDirectory ??= Path.Combine(Path.GetTempPath(), "TORB-media-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(cacheDirectory);
            path = Path.Combine(cacheDirectory, Guid.NewGuid().ToString("N") + ".mp4"); ownedFiles.Add(path);
        }
        bool complete = false;
        try
        {
            await transport.GetVideoFileAsync(new Uri(source), path, deadline.Token).ConfigureAwait(false);
            await Task.Run(() => Mp4Safety.ValidateLocalPlayback(path), deadline.Token).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();
            lock (gate)
            {
                if (isClosing || generation != videoGeneration) throw new OperationCanceledException();
                videos[source] = path; complete = true;
            }
            return path;
        }
        finally { if (!complete) DeleteOwnedFile(path); }
    }
    private void Track(Task operation) { lock (gate) operations.Add(operation); }
    internal Task ClearVideosAsync()
    {
        Task[] pending; string[] files;
        lock (gate)
        {
            ++videoGeneration;
            pending = operations.ToArray(); files = ownedFiles.ToArray();
            foreach (var source in videos.Where(pair => files.Contains(pair.Value)).Select(pair => pair.Key).ToArray()) videos.TryRemove(source, out _);
        }
        var task = ClearVideosCoreAsync(pending, files); Track(task); return task;
    }
    private async Task ClearVideosCoreAsync(Task[] pending, string[] files)
    {
        try { await Task.WhenAll(pending).ConfigureAwait(false); }
        catch (Exception error) when (error is OperationCanceledException || pending.Any(task => task.IsFaulted)) { ObservedTaskFailures += pending.Count(task => task.IsFaulted); }
        foreach (var source in videos.Where(pair => files.Contains(pair.Value)).Select(pair => pair.Key).ToArray()) videos.TryRemove(source, out _);
        foreach (var path in files) DeleteOwnedFile(path);
    }
    internal void Cancel() => stop.Cancel();
    internal Task CloseAsync() { lock (gate) return closingTask ??= CloseCoreAsync(); }
    private async Task CloseCoreAsync()
    {
        lock (gate) isClosing = true;
        stop.Cancel();
        Task[] pending; lock (gate) pending = operations.ToArray();
        try { await Task.WhenAll(pending).ConfigureAwait(false); }
        catch (Exception error) when (error is OperationCanceledException || pending.Any(task => task.IsFaulted)) { ObservedTaskFailures += pending.Count(task => task.IsFaulted); }
        string[] files; lock (gate) files = ownedFiles.ToArray();
        foreach (var path in files) DeleteOwnedFile(path);
        Images.Clear(); videos.Clear();
        stop.Dispose(); downloadSlots.Dispose();
        if (cacheDirectory != null)
        {
            try { if (!Directory.EnumerateFileSystemEntries(cacheDirectory).Any()) Directory.Delete(cacheDirectory, false); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { CleanupFailures++; }
        }
    }
    private void DeleteOwnedFile(string path)
    {
        if (cacheDirectory == null || Path.GetDirectoryName(Path.GetFullPath(path)) != Path.GetFullPath(cacheDirectory)) throw new InvalidDataException("一時動画の保存範囲が不正です。");
        for (int attempt = 0; attempt < 4; attempt++)
        {
            try { File.Delete(path); lock (gate) ownedFiles.Remove(path); return; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (attempt == 3) { CleanupFailures++; return; }
                Thread.Sleep(40 * (attempt + 1));
            }
        }
    }
}
