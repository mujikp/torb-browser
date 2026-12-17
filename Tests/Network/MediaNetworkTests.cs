using TORB;
using System.Drawing.Imaging;

internal static class MediaNetworkTests
{
    private static int passed;
    private static void Check(bool success, string label)
    {
        if (!success)
            throw new Exception(label);
        passed++;
        Console.WriteLine("PASS " + label);
    }
    private static async Task Reject(Func<Task> action, string label)
    {
        try
        {
            await action();
            throw new Exception(label + " was accepted");
        }
        catch (Exception error) when (error is InvalidDataException or HttpRequestException or NotSupportedException or OperationCanceledException) { Check(true, label); }
    }
    internal static async Task Run()
    {
        using var fake = new FakeSocks();
        byte[] png;
        using (var image = new Bitmap(100, 50))
        {
            using (var drawing = Graphics.FromImage(image))
                drawing.Clear(Color.CornflowerBlue);
            using var bytes = new MemoryStream();
            image.Save(bytes, ImageFormat.Png);
            png = bytes.ToArray();
        }
        string fixtures = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Tests/Fixtures"));
        byte[] mp4 = File.ReadAllBytes(Path.Combine(fixtures, "01-red.mp4"));
        fake.MediaResponse = path => path switch
        {
            "/media.png" => new("image/png", png, "Set-Cookie: secret=value\r\n"),
            "/bad.png" => new("image/png", new byte[32]),
            "/script.svg" => new("image/svg+xml", "<svg/>"u8.ToArray()),
            "/large.png" => new("image/png", [], DeclaredLength: TorWebClient.MAX_IMAGE_BYTES + 1L),
            "/media.mp4" => new("video/mp4", mp4),
            "/large.mp4" => new("video/mp4", [], DeclaredLength: TorWebClient.MAX_VIDEO_BYTES + 1L),
            _ => null
        };
        using var client = new TorWebClient(fake.Port, fake.RootCertificate);
        var encoded = await client.GetImageBytesAsync(new Uri("https://example.com/media.png"), default);
        var raster = PageMediaRaster.Decode(encoded);
        Check(raster.Width == 100 && raster.Height == 50 && raster.MetafileHex.Length > 50, "HTTPS raster is decoded then encoded as a generated native inline image");
        await Reject(() => client.GetImageBytesAsync(new Uri("https://example.com/large.png"), default), "image response size limit enforced before buffering");
        await Reject(() => client.GetImageBytesAsync(new Uri("https://example.com/script.svg"), default), "active SVG content rejected as page image");
        await Reject(() => Task.Run(() => PageMediaRaster.Decode(new byte[32])), "malformed raster rejected before native RTF insertion");
        await Reject(() => client.GetImageBytesAsync(new Uri("https://example.com/downgrade"), default), "image HTTPS to HTTP redirect blocked");
        await Reject(() => client.GetImageBytesAsync(new Uri("https://example.com/local"), default), "image redirect to local address blocked");
        await Reject(() => client.GetImageBytesAsync(new Uri("https://example.com/attachment"), default), "image attachment response blocked");
        await Reject(() => client.GetImageBytesAsync(new Uri("https://wrong.example.com/media.png"), default), "image hostname certificate mismatch blocked");
        int before = fake.Requests.Count;
        await Reject(() => client.GetImageBytesAsync(new Uri("http://example.com/media.png"), default), "image HTTP URL rejected before network request");
        Check(fake.Requests.Count == before, "HTTP rejection sent no proxy request");

        string root = Path.Combine(Path.GetTempPath(), "TORB-media-network-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string local = Path.Combine(root, "fixture.mp4");
            await client.GetVideoFileAsync(new Uri("https://example.com/media.mp4"), local, default);
            Mp4Safety.ValidateLocalPlayback(local);
            Check(File.ReadAllBytes(local).SequenceEqual(mp4), "HTTPS MP4 transfer preserves valid self-contained fixture");
            await Reject(() => client.GetVideoFileAsync(new Uri("https://example.com/large.mp4"), Path.Combine(root, "oversize.mp4"), default), "video size limit enforced");
            string invalid = Path.Combine(root, "external.mp4");
            File.WriteAllBytes(invalid, Box("ftyp", "isom0000"u8.ToArray()).Concat(Box("moov", Box("dinf", Box("dref", new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 }.Concat(Box("url ", new byte[] { 0, 0, 0, 0 }.Concat("https://external.example/stream"u8.ToArray()).ToArray())).ToArray())))).ToArray());
            await Reject(() => Task.Run(() => Mp4Safety.ValidateLocalPlayback(invalid)), "MP4 external data reference rejected before native player");
            File.WriteAllBytes(invalid, Box("ftyp", "isom0000"u8.ToArray()).Concat(Box("moov", Box("pssh", []))).ToArray());
            await Reject(() => Task.Run(() => Mp4Safety.ValidateLocalPlayback(invalid)), "protected MP4 rejected before native player");

            var session = new PageMediaSession(client);
            await session.LoadImagesAsync(new[] { "https://example.com/media.png", "https://example.com/bad.png" }, default);
            Check(session.Images.Count == 1 && session.FailedImages == 1, "optional image failure keeps the successful image without failing article");
            string cached = await session.GetVideoAsync("https://example.com/media.mp4", default);
            Check(File.Exists(cached), "session owns downloaded video file");
            await session.ClearVideosAsync();
            Check(!File.Exists(cached) && session.Images.Count == 1, "clearing videos removes only video files and retains page images");
            cached = await session.GetVideoAsync("https://example.com/media.mp4", default);
            var pendingImage = session.LoadImagesAsync(new[] { "https://example.com/bad.png" }, default);
            var clearing = session.ClearVideosAsync();
            var replacement = await session.GetVideoAsync("https://example.com/media.mp4", default);
            await clearing;
            await pendingImage;
            Check(replacement != cached && File.Exists(replacement) && !File.Exists(cached), "rapid video OFF/ON keeps the new generation while retiring old files");
            cached = replacement;
            string cacheRoot = Path.GetDirectoryName(cached)!;
            await session.CloseAsync();
            Check(!Directory.Exists(cacheRoot) && session.CleanupFailures == 0, "closing session removes all owned media files and directory");
            Check(session.CloseAsync().IsCompletedSuccessfully, "session close is idempotent");
        }
        finally { Directory.Delete(root, true); }
        Check(fake.Hosts.All(host => host is "example.com" or "wrong.example.com"), "all media use authenticated SOCKS remote DNS destinations");
        Check(fake.Requests.All(request => !new[] { "Cookie:", "Referer:", "Origin:" }.Any(header => request.Contains(header, StringComparison.OrdinalIgnoreCase))), "media requests send no cookies, referer or origin even after Set-Cookie");
        var direct = new TorWebClient((int?)null);
        var handler = (System.Net.Http.SocketsHttpHandler)typeof(HttpMessageInvoker).GetField("_handler", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(direct.ClientFor(new Uri("https://example.com/")))!;
        Check(!handler.UseProxy && !handler.UseCookies && !handler.AllowAutoRedirect, "direct media transport keeps existing explicit proxy/cookie/redirect policy");
        direct.Dispose();
        Console.WriteLine($"RESULT {passed} media transport checks passed using isolated local TLS/SOCKS fixtures");
    }
    private static byte[] Box(string type, byte[] content)
    {
        var result = new byte[content.Length + 8];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(result, (uint)result.Length);
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(result, 4);
        content.CopyTo(result, 8);
        return result;
    }
}
