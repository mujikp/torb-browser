using AngleSharp.Dom;
namespace TORB;

internal sealed class YahooSearch
{
    private const int MAX_QUERY_LENGTH = 1024;
    private readonly IElement form;
    private readonly Uri endpoint;
    private readonly string initialValue;
    private YahooSearch(IElement form, Uri endpoint, string initialValue)
    {
        this.form = form;
        this.endpoint = endpoint;
        this.initialValue = initialValue;
    }

    internal static YahooSearch? Find(string url, IDocument original, IDocument rendered)
    {
        var source = new Uri(url);
        if (!UrlPolicy.Allowed(source)) return null;
        var target = source.IdnHost switch
        {
            "www.yahoo.co.jp" or "search.yahoo.co.jp" => new Uri("https://search.yahoo.co.jp/search"),
            "news.yahoo.co.jp" => new Uri("https://news.yahoo.co.jp/search"),
            _ => null
        };
        if (target == null) return null;
        bool IsSearch(IElement candidate) =>
            (candidate.GetAttribute("method") ?? "get").Equals("get", StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(source, candidate.GetAttribute("action"), out var action) && action == target &&
            candidate.QuerySelector("input[name=p][type=search],input[name=p][type=text]") != null;
        var captured = original.QuerySelectorAll("form[action]").FirstOrDefault(IsSearch);
        var current = rendered.QuerySelectorAll("form[action]").FirstOrDefault(IsSearch);
        if (captured == null || current == null) return null;
        string initial = captured.QuerySelector("input[name=p]")?.GetAttribute("value") ?? "";
        return new(current, target, initial);
    }

    internal Uri? Enable(string documentUrl)
    {
        // The snapshot builder has disabled every form control and removed every action.
        // Keep only the visible search input and submit button. Never forward hidden fields.
        var input = form.QuerySelector("input[name=p][type=search],input[name=p][type=text]");
        var button = form.QuerySelector("button[type=submit],button:not([type]),input[type=submit]");
        if (input == null || button == null || !form.IsConnected()) return null;
        form.SetAttribute("action", documentUrl + "/search");
        form.SetAttribute("method", "get");
        form.SetAttribute("autocomplete", "off");
        form.SetAttribute("accept-charset", "UTF-8");
        foreach (var control in new[] { input, button })
        {
            foreach (var attribute in new[] { "disabled", "form", "formmethod", "formtarget", "formenctype", "name", "dirname" })
                control.RemoveAttribute(attribute);
        }
        input.SetAttribute("name", "p");
        input.SetAttribute("value", initialValue);
        input.SetAttribute("maxlength", MAX_QUERY_LENGTH.ToString(System.Globalization.CultureInfo.InvariantCulture));
        input.SetAttribute("required", "");
        button.SetAttribute("type", "submit");
        return endpoint;
    }

    internal static string? Resolve(Uri? endpoint, string documentUrl, string request)
    {
        if (endpoint == null || !request.StartsWith(documentUrl + "/search?", StringComparison.Ordinal)) return null;
        var fields = System.Web.HttpUtility.ParseQueryString(new Uri(request).Query);
        var values = fields.GetValues("p");
        if (fields.Count != 1 || values is not { Length: 1 }) return null;
        var query = values[0].Trim();
        if (query.Length is 0 or > MAX_QUERY_LENGTH || query.Any(char.IsControl)) return null;
        return endpoint.AbsoluteUri + "?p=" + Uri.EscapeDataString(query);
    }
}
