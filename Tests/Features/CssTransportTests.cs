using TORB;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
internal static class CssTransportTests
{
    internal static async Task Run()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=fixture.example.com", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
        var name = new SubjectAlternativeNameBuilder(); name.AddDnsName("fixture.example.com"); request.CertificateExtensions.Add(name.Build());
        using var issued = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(20));
        using var certificate = X509CertificateLoader.LoadPkcs12(issued.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.UserKeySet);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        var headers = new List<string>();
        try
        {
            var serving = ServeAsync(listener, certificate, headers, deadline.Token);
            using var transport = new TorWebClient(((IPEndPoint)listener.LocalEndpoint).Port, certificate);
            var address = new Uri("https://fixture.example.com/site.css");
            var pageHost = new Uri("https://portal.example.com/");
            var permissions = new PageResources(pageHost, new DomainPermissionStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
            var loader = new StylesheetLoader(pageHost, false, transport, permissions);
            if (loader.Allows(address)) throw new Exception("External stylesheet accepted before permission");
            permissions.Apply(new Dictionary<string, bool?> { [address.IdnHost] = true }, false);
            for (int index = 0; index < 6; index++)
            {
                if (index is 0 or 4)
                {
                    if (!((await transport.GetStylesheetAsync(address, loader.Allows, deadline.Token)).Css.Contains("display:grid"))) throw new Exception("CSS body was not fetched through production SOCKS/TLS transport");
                }
                else
                {
                    bool wasRejected = false;
                    try { await transport.GetStylesheetAsync(address, loader.Allows, deadline.Token); }
                    catch (InvalidDataException) { wasRejected = true; }
                    if (!wasRejected) throw new Exception("Unsafe stylesheet response accepted: " + index);
                }
            }
            var page = PageParser.Parse("""
                <style>p{color:red}</style><link rel="stylesheet" media="screen" href="https://fixture.example.com/start.css">
                <style>p{color:blue}</style><p>test</p><script>document.head.innerHTML=''</script>
                """, pageHost.AbsoluteUri);
            var prepared = await PageExecution.PrepareAsync(page, new(true, true), deadline.Token);
            var sheets = await loader.LoadAsync(prepared, deadline.Token);
            await serving;
            if (!permissions.Files.Any(file => file.Address.AbsolutePath == "/other.css") ||
                !permissions.Files.Any(file => file.Address.AbsolutePath == "/deny.css"))
                throw new Exception("Redirect or imported stylesheet missing in permission list");
            if (sheets.Count != 3 || sheets[1].Media != "screen" || !sheets[1].Css.Contains("@media print") ||
                !sheets[1].Css.Contains("display:grid") || !headers.Last().StartsWith("GET /styles/child.css ") ||
                loader.Warning != "css.host.blocked") throw new Exception("Redirect, import scope, media or cascade mismatch");
            Console.WriteLine("PASS original stylesheet order, media and relative import after redirect survive JS head replacement");
            var yahoo = new StylesheetLoader(new("https://www.yahoo.co.jp/"), false, transport);
            if (!yahoo.Allows(new("https://s.yimg.jp/main.css")) || loader.Allows(new("https://s.yimg.jp/main.css")) ||
                yahoo.Allows(new("https://s.yimg.jp.other.com/")) || yahoo.Allows(new("https://news.yahoo.co.jp/")) ||
                yahoo.Allows(new("http://s.yimg.jp/"))) throw new Exception("Stylesheet permission scope mismatch");
            Console.WriteLine("PASS exact host exception and cross-host redirect refusal");
            if (headers.Count != 9 || headers.Any(header => header.Contains("\r\nCookie:", StringComparison.OrdinalIgnoreCase) || header.Contains("\r\nReferer:", StringComparison.OrdinalIgnoreCase) || header.Contains("\r\nOrigin:", StringComparison.OrdinalIgnoreCase) || !header.Contains("Accept: text/css", StringComparison.OrdinalIgnoreCase))) throw new Exception("CSS transport leaked context headers or used an incorrect media type");
            Console.WriteLine("PASS production stylesheet fetch traverses actual local SOCKS and TLS without destination DNS");
            Console.WriteLine("PASS stylesheet transport rejects wrong MIME type, excess length and HTTP redirects");
            Console.WriteLine("PASS repeated stylesheet responses cannot enable cookies, Referer or Origin");
            Console.WriteLine("RESULT 5 stylesheet transport checks passed; no external connection or trust-store changes");
        }
        finally { deadline.Cancel(); listener.Stop(); }
    }
    private static async Task ServeAsync(TcpListener listener, X509Certificate2 certificate, List<string> headers, CancellationToken token)
    {
        for (int index = 0; index < 9; index++)
        {
            using var client = await listener.AcceptTcpClientAsync(token);
            var stream = client.GetStream(); var prefix = new byte[2]; await stream.ReadExactlyAsync(prefix, token);
            var methods = new byte[prefix[1]]; await stream.ReadExactlyAsync(methods, token); await stream.WriteAsync(new byte[] { 5, 0 }, token);
            var connect = new byte[4]; await stream.ReadExactlyAsync(connect, token);
            if (connect[3] != 3) throw new Exception("SOCKS destination must stay a domain name");
            var length = new byte[1]; await stream.ReadExactlyAsync(length, token);
            var domain = new byte[length[0]]; await stream.ReadExactlyAsync(domain, token); var port = new byte[2]; await stream.ReadExactlyAsync(port, token);
            if (Encoding.ASCII.GetString(domain) != "fixture.example.com" || port[0] * 256 + port[1] != 443) throw new Exception("Incorrect stylesheet destination");
            await stream.WriteAsync(new byte[] { 5, 0, 0, 1, 127, 0, 0, 1, 0, 0 }, token);
            using var tls = new SslStream(stream);
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate, EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 }, token);
            var header = new StringBuilder(); var next = new byte[1];
            while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                await tls.ReadExactlyAsync(next, token); header.Append((char)next[0]);
                if (header.Length > 8192) throw new Exception("Oversized fixture request");
            }
            headers.Add(header.ToString());
            string body = index == 7 ? "@import 'child.css' print; @import 'https://cdn.example.com/deny.css'; p{display:flex}" : "main{display:grid}";
            string response = index switch
            {
                1 => "HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: 0\r\n",
                2 => "HTTP/1.1 200 OK\r\nContent-Type: text/css\r\nContent-Length: 3000000\r\n",
                3 => "HTTP/1.1 302 Found\r\nLocation: http://fixture.example.com/unsafe.css\r\nContent-Length: 0\r\n",
                5 => "HTTP/1.1 302 Found\r\nLocation: https://cdn.example.com/other.css\r\nContent-Length: 0\r\n",
                6 => "HTTP/1.1 302 Found\r\nLocation: /styles/site.css\r\nContent-Length: 0\r\n",
                _ => "HTTP/1.1 200 OK\r\nContent-Type: text/css; charset=utf-8\r\nSet-Cookie: secret=blocked\r\nContent-Length: " + Encoding.UTF8.GetByteCount(body) + "\r\n"
            };
            await tls.WriteAsync(Encoding.UTF8.GetBytes(response + "Connection: close\r\n\r\n" + (index is 0 or 4 or 7 or 8 ? body : "")), token);
        }
    }
}
