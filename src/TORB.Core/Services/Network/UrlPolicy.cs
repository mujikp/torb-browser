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

public static class UrlPolicy
{
    public static bool Allowed(Uri uri)
    {
        if (!uri.IsAbsoluteUri || uri.Scheme != "https" || uri.UserInfo.Length != 0 || !uri.IsDefaultPort)
            return false;
        var host = uri.IdnHost.TrimEnd('.');
        // No IP literals or local names. In Tor mode, destination DNS resolution belongs to Tor.
        return host.Contains('.') && !IPAddress.TryParse(host.Trim('[', ']'), out _) &&
            !host.Equals("localhost", StringComparison.OrdinalIgnoreCase) &&
            !new[] { ".localhost", ".local", ".internal", ".lan", ".home", ".test", ".invalid" }.Any(x => host.EndsWith(x, StringComparison.OrdinalIgnoreCase));
    }
    public static Uri Parse(string value)
    {
        value = value.Trim();
        if (!value.Contains("://"))
            value = "https://" + value;
        if (Uri.TryCreate(value, UriKind.Absolute, out var insecure) && insecure.Scheme == "http")
            throw new InvalidDataException("HTTP接続は禁止しています。HTTPSのアドレスを指定してください。");
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !Allowed(uri))
            throw new InvalidDataException("公開サイトのHTTPSアドレスを入力してください。");
        return uri;
    }
}
