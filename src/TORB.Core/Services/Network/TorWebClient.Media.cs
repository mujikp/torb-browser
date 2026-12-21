namespace TORB;

public sealed partial class TorWebClient
{
    internal const int MAX_IMAGE_BYTES = 12 * 1024 * 1024;
    internal const int MAX_VIDEO_BYTES = 64 * 1024 * 1024;
    internal async Task<byte[]> GetImageBytesAsync(Uri uri, CancellationToken cancellation, Func<Uri, bool>? allowTarget = null)
    {
        var fetched = await OpenResponseAsync(uri, "image/png, image/jpeg, image/webp, image/gif, image/bmp", cancellation, allowTarget).ConfigureAwait(false);
        using var response = fetched.Response;
        var mime = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
        if (mime is not ("image/png" or "image/jpeg" or "image/webp" or "image/gif" or "image/bmp" or "image/x-ms-bmp")) throw new InvalidDataException("対応する画像形式ではありません。");
        using var bytes = new MemoryStream();
        await CopyMediaAsync(response, bytes, MAX_IMAGE_BYTES, cancellation).ConfigureAwait(false);
        return bytes.ToArray();
    }
    internal async Task GetVideoFileAsync(Uri uri, string path, CancellationToken cancellation, Func<Uri, bool>? allowTarget = null)
    {
        var fetched = await OpenResponseAsync(uri, "video/mp4, video/quicktime, application/mp4", cancellation, allowTarget).ConfigureAwait(false);
        using var response = fetched.Response;
        var mime = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
        if (mime is not ("video/mp4" or "video/quicktime" or "video/x-m4v" or "application/mp4") && !(mime == "application/octet-stream" && Path.GetExtension(uri.AbsolutePath).Equals(".mp4", StringComparison.OrdinalIgnoreCase))) throw new InvalidDataException("ページ内動画はMP4形式に対応しています。");
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous);
        await CopyMediaAsync(response, file, MAX_VIDEO_BYTES, cancellation).ConfigureAwait(false);
    }
    private static async Task CopyMediaAsync(HttpResponseMessage response, Stream destination, int maximum, CancellationToken cancellation)
    {
        if (response.Content.Headers.ContentLength > maximum) throw new InvalidDataException("メディアの容量が表示上限を超えています。");
        await using var source = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
        var chunk = new byte[65536]; long total = 0; int read;
        while ((read = await source.ReadAsync(chunk, cancellation).ConfigureAwait(false)) != 0)
        {
            total += read;
            if (total > maximum) throw new InvalidDataException("メディアの容量が表示上限を超えています。");
            await destination.WriteAsync(chunk.AsMemory(0, read), cancellation).ConfigureAwait(false);
        }
    }
}
