namespace TORB;

public sealed class HttpReferenceReviewRequiredException : Exception
{
    internal int ScriptErrors { get; set; }
    private readonly string html;
    private readonly string? selector;
    public string PageUrl
    {
        get;
    }
    public IReadOnlyList<string> References
    {
        get;
    }

    internal HttpReferenceReviewRequiredException(string html, string url, string? selector, IEnumerable<string> references)
        : base("HTTP参照を検出しました。表示前に確認が必要です。")
    {
        this.html = html;
        this.selector = selector;
        PageUrl = url;
        References = references.OrderBy(value => value, StringComparer.Ordinal).ToArray();
    }

    public TextPage ApproveCurrentPage() => PageParser.Parse(html, PageUrl, selector: selector, allowHttpReferences: true) with { ScriptErrors = this.ScriptErrors };
}
