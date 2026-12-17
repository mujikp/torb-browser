namespace TORB;

public static class BrowserInput
{
    public static Uri Search(string query)
    {
        query = query.Trim();
        if (query.Length == 0)
            throw new InvalidDataException("検索する言葉を入力してください。");
        return new Uri("https://lite.duckduckgo.com/lite/?q=" + Uri.EscapeDataString(query));
    }
    public static Uri Resolve(string value)
    {
        value = value.Trim();
        if (value.Length == 0)
            throw new InvalidDataException("URLまたは検索する言葉を入力してください。");
        if (Path.IsPathRooted(value))
            throw new InvalidDataException("ローカルファイルのアドレスは開けません。");
        var forbidden = new[] { "javascript:", "data:", "file:", "mailto:", "about:", "blob:", "chrome:", "edge:" };
        if (forbidden.Any(x => value.StartsWith(x, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("この種類のアドレスは開けません。");
        if (value.Contains("://") || (!value.Any(char.IsWhiteSpace) && value.Contains('.')))
            return UrlPolicy.Parse(value);
        return Search(value);
    }
    public static Uri NormalizeSearchLink(Uri link)
    {
        if ((link.Host == "duckduckgo.com" || link.Host.EndsWith(".duckduckgo.com", StringComparison.OrdinalIgnoreCase)) && link.AbsolutePath == "/l/")
        {
            var destination = System.Web.HttpUtility.ParseQueryString(link.Query)["uddg"];
            if (Uri.TryCreate(destination, UriKind.Absolute, out var actual) && UrlPolicy.Allowed(actual))
                return actual;
        }
        return link;
    }
    public static bool GoogleRequiresJavaScript(TextPage page) => page.Spans.Any(x =>
        Uri.TryCreate(x.Link, UriKind.Absolute, out var link) && link.Host == "www.google.com" && link.AbsolutePath == "/httpservice/retry/enablejs");
}
