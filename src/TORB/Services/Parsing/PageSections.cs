using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using System.Text.Json;
using ConvenienceApps;
namespace TORB;

public static class PageSections
{
    public static IReadOnlyList<PageSection> Outline(string html)
    {
        using var doc = new HtmlParser(new HtmlParserOptions { IsKeepingSourceReferences = true }).ParseDocument(html);
        var result = new List<PageSection>();
        foreach (var el in doc.Body?.QuerySelectorAll("main,article,section,nav,aside,header,footer,div,ul,ol,table,pre,p,h1,h2,h3,h4,h5,h6").AsEnumerable() ?? Enumerable.Empty<IElement>())
        {
            if (result.Count >= 2000)
                break;
            if (string.IsNullOrWhiteSpace(el.TextContent) || el.HasAttribute("hidden") || el.Closest("[aria-hidden='true']") != null)
                continue;
            var depth = 0;
            for (var p = el.ParentElement; p != null && p != doc.Body; p = p.ParentElement)
                depth++;
            var label = el.LocalName + (string.IsNullOrEmpty(el.Id) ? "" : "#" + el.Id);
            if (string.IsNullOrEmpty(el.Id) && el.ClassList.Length > 0)
                label += "." + el.ClassList[0];
            var sample = string.Join(" ", el.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (sample.Length > 35)
                sample = sample[..35] + "…";
            result.Add(new(label + " · " + sample, Selector(el, doc), depth, el.SourceReference?.Position.Index ?? -1));
        }
        return result;
    }
    private static string Selector(IElement element, IDocument doc)
    {
        var parts = new List<string>();
        for (var el = element; el != null && el.LocalName != "html"; el = el.ParentElement)
        {
            if (!string.IsNullOrEmpty(el.Id))
            {
                var escaped = string.Concat(el.Id.Select(c => "\\" + ((int)c).ToString("x") + " "));
                var id = el.LocalName + "[id=\"" + escaped + "\"]";
                if (doc.QuerySelectorAll(id).Length == 1)
                {
                    parts.Insert(0, id);
                    break;
                }
            }
            var at = el.ParentElement?.Children.Where(x => x.LocalName == el.LocalName).TakeWhile(x => x != el).Count() + 1 ?? 1;
            parts.Insert(0, el.LocalName + ":nth-of-type(" + at + ")");
        }
        return string.Join(" > ", parts);
    }
    internal static string DescribeElement(IElement element)
    {
        string Describe(IElement current) => current.LocalName + (string.IsNullOrWhiteSpace(current.Id) ? "" : "#" + current.Id);
        var role = element.LocalName switch
        {
            "main" => "本文",
            "article" => "記事",
            "nav" => "ナビゲーション",
            "aside" => "補足欄",
            "header" => "ヘッダー",
            "footer" => "フッター",
            _ => "選択した範囲"
        };
        var context = element.Closest("main,article,[role='main']");
        var label = role + "（" + Describe(element) + "）";
        if (context != null && context != element)
            label = Describe(context) + " 内の " + label;
        return label.Length > 300 ? label[..300] : label;
    }
    public static TextPage Select(TextPage page, string? selector) => page.SourceHtml is { } html ? PageParser.ParseStyled(html, page.Url, selector: selector, allowHttpReferences: page.HttpReferencesApproved, isCssEnabled: page.IsCssEnabled) with { IsScriptEnabled = page.IsScriptEnabled, OriginalSourceHtml = page.OriginalSourceHtml } : page;
    public static TextPage ApplySaved(TextPage page, SiteRuleStore rules) => rules.Items.FirstOrDefault(x => x.Domain == new Uri(page.Url).IdnHost) is { } rule ? Select(page, rule.Selector) : page;
    public static PageSection? FromSourceSelection(string html, int start, int length)
    {
        if (html.Length == 0 || start < 0 || start >= html.Length)
            return null;
        while (start < html.Length && char.IsWhiteSpace(html[start]))
            start++;
        if (start >= html.Length)
            return null;
        var opening = html.LastIndexOf('<', start);
        if (opening < 0 || opening + 1 >= html.Length || html[opening + 1] is '/' or '!' or '?')
            return null;
        var end = html.IndexOf('>', opening);
        if (end < start)
            return null;
        using var doc = new HtmlParser(new HtmlParserOptions { IsKeepingSourceReferences = true }).ParseDocument(html);
        var element = doc.All.FirstOrDefault(x => x.SourceReference is { } reference && reference.Position.Index >= opening && reference.Position.Index <= opening + 1);
        if (element == null)
            return null;
        var depth = 0;
        for (var parent = element.ParentElement; parent != null; parent = parent.ParentElement)
            depth++;
        return new PageSection(element.LocalName, Selector(element, doc), depth, opening);
    }

}
