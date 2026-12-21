using System.Net.Http;
using System.Drawing;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using AngleSharp.Html.Parser;
using AngleSharp.Css.Parser;
using AngleSharp.Css.Dom;
using AngleSharp.Dom;
using System.Collections.Concurrent;
using System.Security.Authentication;
using System.Security.Cryptography;

namespace TORB;

public sealed partial class TorWebClient : IDisposable
{
    // A fixed compatibility string avoids sending the installed runtime build or a per-device identifier.
    private const string YAHOO_DESKTOP_AGENT = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/159.0.0.0 Safari/537.36 Edg/159.0.0.0 TORB/0.3";
    public const int MaxBytes = 4 * 1024 * 1024;
    private readonly ConcurrentDictionary<string, HttpClient> clients = new(StringComparer.OrdinalIgnoreCase);
    private readonly int? port;
    private readonly SslClientAuthenticationOptions ssl;
    public TorWebClient(int port) : this((int?)port, null) { }
    public TorWebClient(int? port) : this(port, null) { }
    internal TorWebClient(int port, X509Certificate2? testRoot) : this((int?)port, testRoot) { }
    internal TorWebClient(int? port, X509Certificate2? testRoot)
    {
        this.port = port;
        ssl = OfflineCertificatePolicy();
        if (testRoot != null)
        {
            ssl.CertificateChainPolicy!.CustomTrustStore.Clear();
            ssl.CertificateChainPolicy.CustomTrustStore.Add(testRoot);
        }
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }
    internal HttpClient ClientFor(Uri uri) => clients.GetOrAdd(uri.IdnHost, _ =>
    {
        var handler = new SocketsHttpHandler
        {
            Proxy = port.HasValue ? new WebProxy($"socks5://127.0.0.1:{port}") { BypassProxyOnLocal = false, Credentials = new NetworkCredential(Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N")) } : null,
            UseProxy = port.HasValue,
            UseCookies = false,
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(30),
            MaxResponseHeadersLength = 32,
            Credentials = null,
            PreAuthenticate = false,
            SslOptions = ssl
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(90), MaxResponseContentBufferSize = MaxBytes };
    });
    private static SslClientAuthenticationOptions OfflineCertificatePolicy()
    {
        // Certificate validation must not trigger AIA/OCSP/CRL/root-update HTTP outside Tor.
        var policy = new X509ChainPolicy
        {
            DisableCertificateDownloads = true,
            RevocationMode = X509RevocationMode.NoCheck,
            TrustMode = X509ChainTrustMode.CustomRootTrust
        };
        foreach (var location in new[] { StoreLocation.CurrentUser, StoreLocation.LocalMachine })
        {
            using var roots = new X509Store(StoreName.Root, location);
            roots.Open(OpenFlags.ReadOnly);
            policy.CustomTrustStore.AddRange(roots.Certificates);
            using var intermediates = new X509Store(StoreName.CertificateAuthority, location);
            intermediates.Open(OpenFlags.ReadOnly);
            policy.ExtraStore.AddRange(intermediates.Certificates);
        }
        policy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1")); // TLS server authentication EKU.
        return new SslClientAuthenticationOptions { CertificateChainPolicy = policy, EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 };
    }
    public async Task<TextPage> GetAsync(Uri uri, CancellationToken ct, Size? viewport = null)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));
        ct = deadline.Token;
        var resource = await FetchAsync(uri, ct).ConfigureAwait(false);
        if (resource.Media == "text/plain")
            return PageParser.Parse(resource.Text, resource.Url, true);
        return await Task.Run(() => PageParser.Parse(resource.Text, resource.Url), ct).ConfigureAwait(false);
    }
    private sealed record Resource(string Text, string Url, string Media);
    private async Task<Resource> FetchAsync(Uri address, CancellationToken ct)
    {
        var fetched = await OpenResponseAsync(address, "text/html, text/plain;q=0.9", ct).ConfigureAwait(false);
        using var response = fetched.Response;
        var uri = fetched.Url;
        var media = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
        if (media is not ("text/html" or "application/xhtml+xml" or "text/plain"))
            throw new InvalidDataException("許可されたテキスト形式ではありません。");
        var maxBytes = MaxBytes;
        if (response.Content.Headers.ContentLength > maxBytes)
            throw new InvalidDataException("ページの容量が上限を超えています。");
        using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) != 0)
        {
            if (buffer.Length + read > maxBytes)
                throw new InvalidDataException("ページの容量が上限を超えています。");
            buffer.Write(chunk, 0, read);
        }
        var bytes = buffer.ToArray();
        var encoding = Encoding.UTF8;
        var charset = response.Content.Headers.ContentType?.CharSet?.Trim('"', '\'');
        if (string.IsNullOrWhiteSpace(charset))
        {
            var prefix = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 4096));
            var match = System.Text.RegularExpressions.Regex.Match(prefix, "charset\\s*=\\s*[\"']?([a-zA-Z0-9_-]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
            if (match.Success)
                charset = match.Groups[1].Value;
        }
        if (!string.IsNullOrWhiteSpace(charset))
            try
            {
                encoding = Encoding.GetEncoding(charset);
            }
            catch (ArgumentException) { }
        using var reader = new StreamReader(new MemoryStream(bytes), encoding, detectEncodingFromByteOrderMarks: true);
        var text = await reader.ReadToEndAsync(ct);
        return new(text, uri.AbsoluteUri, media!);
    }
    private async Task<(HttpResponseMessage Response, Uri Url)> OpenResponseAsync(Uri uri, string accept, CancellationToken ct, Func<Uri, bool>? allowTarget = null)
    {
        for (int redirects = 0; redirects <= 8; redirects++)
        {
            if (!UrlPolicy.Allowed(uri) || allowTarget?.Invoke(uri) == false) throw new InvalidDataException("このアドレスへの接続は禁止しています。");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.ParseAdd(accept);
            if (accept.StartsWith("text/html", StringComparison.Ordinal) && uri.IdnHost is "www.yahoo.co.jp" or "search.yahoo.co.jp" or "news.yahoo.co.jp")
                request.Headers.UserAgent.ParseAdd(YAHOO_DESKTOP_AGENT);
            request.Headers.CacheControl = new() { NoCache = true, NoStore = true };
            var response = await ClientFor(uri).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and <= 399 && response.Headers.Location is { } next)
            {
                var target = next.IsAbsoluteUri ? next : new Uri(uri, next);
                response.Dispose();
                if (target.Scheme != "https") throw new InvalidDataException("HTTPSから暗号化されていない接続への転送を拒否しました。");
                uri = target; continue;
            }
            try
            {
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentDisposition is { } disposition && (disposition.DispositionType.Equals("attachment", StringComparison.OrdinalIgnoreCase) || disposition.FileName != null || disposition.FileNameStar != null)) throw new InvalidDataException("添付ファイルのダウンロードは禁止しています。");
                return (response, uri);
            }
            catch { response.Dispose(); throw; }
        }
        throw new InvalidDataException("転送回数が上限を超えました。");
    }
    public void Dispose()
    {
        foreach (var client in clients.Values)
            client.Dispose();
        clients.Clear();
    }
}
