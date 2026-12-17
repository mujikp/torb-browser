using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using System.Text.RegularExpressions;
using AngleSharp;
using AngleSharp.Css.Dom;
using System.Drawing;
using System.Globalization;
using AngleSharp.Css;
using AngleSharp.Io;

namespace TORB;

public static class PageParser
{
    public static TextPage Parse(string html, string url, bool plain = false, int viewportWidth = 1024, int viewportHeight = 768, string? selector = null, bool allowHttpReferences = false) =>
        ParseCore(html, url, plain, viewportWidth, viewportHeight, selector, allowHttpReferences, false);
    internal static TextPage ParseStyled(string html, string url, bool isCssEnabled, string? selector = null, bool allowHttpReferences = false) =>
        ParseCore(html, url, false, 1024, 768, selector, allowHttpReferences, isCssEnabled);
    private static TextPage ParseCore(string html, string url, bool plain, int viewportWidth, int viewportHeight, string? selector, bool allowHttpReferences, bool isCssEnabled)
    {
        if (plain)
            return new(url, url, [new(html)]);
        var insecure = MixedContentInspector.InspectHtml(html, url);
        if (insecure.Count > 0 && !allowHttpReferences)
            throw new HttpReferenceReviewRequiredException(html, url, selector, insecure);
        // CSS is local and filtered; resource loaders and page scripts are never registered here.
        var configuration = isCssEnabled ? Configuration.Default.WithCss().WithOnly<IRequester>(new BlockedPageRequester()) : Configuration.Default;
        using var context = BrowsingContext.New(configuration);
        using var doc = context.OpenAsync(r => r.Address(url).Content(isCssEnabled ? SafePageCss.Sanitize(html) : html)).GetAwaiter().GetResult();
        var siteBackground = Color.White;
        SiteTypography? bodyStyle = null;
        var spans = new List<TextSpan>();
        var count = 0;
        var lastSpace = true;
        void Add(string text, TextSpan style, bool pre)
        {
            if (!pre)
                text = Regex.Replace(text, @"\s+", " ", RegexOptions.None, TimeSpan.FromSeconds(1));
            if (lastSpace && !pre)
                text = text.TrimStart();
            if (text.Length == 0)
                return;
            count += text.Length;
            if (count > 1_000_000 || spans.Count >= 50_000)
                throw new InvalidDataException("表示できる文字数を超えました。");
            spans.Add(style with
            {
                Text = text
            });
            lastSpace = char.IsWhiteSpace(text[^1]);
        }
        void Break()
        {
            if (spans.Count > 0 && !spans[^1].Text.EndsWith('\n'))
                spans.Add(spans[^1] with
                {
                    Text = "\n",
                    Link = null,
                    Media = null
                });
            lastSpace = true;
        }
        void Walk(INode node, TextSpan style, bool pre, int depth)
        {
            if (depth > 128)
                throw new InvalidDataException("ページの構造が深すぎます。");
            if (node is IText text)
            {
                Add(text.Data, style, pre);
                return;
            }
            if (node is not IElement el)
                return;
            var tag = el.LocalName;
            if (isCssEnabled && el.ComputeCurrentStyle().GetPropertyValue("display") == "none")
                return;
            if (!el.HasAttribute("hidden") && el.GetAttribute("aria-hidden") != "true" && tag is "img" or "video")
            {
                if (spans.Count < 50000 && spans.Count(span => span.Media != null) < 64 && HtmlMediaReferences.Read(el, doc.BaseUri) is { } media)
                    spans.Add(style with
                    {
                        Text = "",
                        Media = media
                    });
                return;
            }
            if (tag is "script" or "style" or "template" or "svg" or "math" or "iframe" or "object" or "embed" or "canvas" or "audio" or "video" or "img" or "source" or "input" or "button" or "select" or "textarea" ||
                el.HasAttribute("hidden") || el.GetAttribute("aria-hidden") == "true")
                return;
            if (tag == "br")
            {
                Break();
                return;
            }
            var heading = tag.Length == 2 && tag[0] == 'h' && tag[1] is >= '1' and <= '6' ? tag[1] - '0' : 0;
            var size = heading switch
            {
                1 => 24m,
                2 => 18m,
                3 => 14m,
                4 => 12m,
                5 => 10m,
                6 => 9m,
                _ => style.Site?.FontSize ?? 12m
            };
            var isLink = tag == "a" && el.HasAttribute("href");
            var site = new SiteTypography("serif", size, 0, 1.2m,
                isLink ? Color.FromArgb(41, 79, 131) : style.Site?.Color ?? Color.FromArgb(36, 35, 45), Color.White, isLink || (style.Site?.Underline ?? false));
            if (isCssEnabled)
                site = SafePageCss.Read(el, site);
            var localCss = isCssEnabled ? el.ComputeCurrentStyle() : null;
            style = style with
            {
                Site = site,
                Bold = localCss == null ? style.Bold || heading > 0 || tag is "strong" or "b" : localCss.GetPropertyValue("font-weight") is "bold" or "bolder" || int.TryParse(localCss.GetPropertyValue("font-weight"), out var weight) && weight >= 600,
                Italic = localCss == null ? style.Italic || tag is "em" or "i" : localCss.GetPropertyValue("font-style") is "italic" or "oblique"
            };
            if (tag == "body")
                bodyStyle = site;
            var block = tag is "p" or "div" or "section" or "article" or "header" or "footer" or "nav" or "main" or "aside" or "ul" or "ol" or "li" or "blockquote" or "pre" or "tr" or "hr" || (tag.Length == 2 && tag[0] == 'h' && tag[1] is >= '1' and <= '6');
            if (block)
                Break();
            if (tag.Length == 2 && tag[0] == 'h' && tag[1] is >= '1' and <= '6')
                style = style with
                {
                    Heading = tag[1] - '0'
                };
            if (tag is "strong" or "b" or "mark" or "em" or "i")
                style = style with
                {
                    Emphasis = true
                };
            if (tag == "a" && !el.HasAttribute("download") && Uri.TryCreate(new Uri(doc.BaseUri), el.GetAttribute("href"), out var href) && href.Scheme is "https" or "http")
                style = style with
                {
                    Link = BrowserInput.NormalizeSearchLink(href).AbsoluteUri
                };
            if (tag == "li")
                Add("• ", style, false);
            foreach (var child in el.ChildNodes)
                Walk(child, style, pre || tag == "pre", depth + 1);
            if (tag is "td" or "th")
                Add("  ", style, true);
            if (block)
                Break();
        }
        var siteName = doc.QuerySelector("meta[property='og:site_name']")?.GetAttribute("content") ?? doc.QuerySelector("meta[name='application-name']")?.GetAttribute("content") ?? new Uri(url).IdnHost;
        siteName = string.Join(" ", siteName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (siteName.Length > 200)
            siteName = siteName[..200];
        var selected = selector == null ? doc.Body : doc.QuerySelector(selector);
        if (selected == null && selector != null)
            return new(url, doc.Title?.Trim() ?? "", [], siteBackground, bodyStyle, BlockedHttpResources: insecure.Count, SourceHtml: html, SelectedSelector: selector, SectionNotice: "指定したタグが見つかりません。タグ目次から選び直してください。", HttpReferencesApproved: allowHttpReferences, SiteName: siteName, SelectedLabel: selector == null ? "ページ全体" : selected == null ? "指定した範囲が見つかりません" : PageSections.DescribeElement(selected), IsCssEnabled: isCssEnabled);
        if (selected is { } body)
            Walk(body, new(""), false, 0);
        return new(url, doc.Title?.Trim() ?? "", spans, siteBackground, bodyStyle, BlockedHttpResources: insecure.Count, SourceHtml: html, SelectedSelector: selector, HttpReferencesApproved: allowHttpReferences, SiteName: siteName, SelectedLabel: selector == null ? "ページ全体" : selected == null ? "指定した範囲が見つかりません" : PageSections.DescribeElement(selected), IsCssEnabled: isCssEnabled);
    }
    internal static decimal CssPixels(string value, decimal fallback)
    {
        if (decimal.TryParse(value.Trim().TrimEnd('p', 'x'), NumberStyles.Float, CultureInfo.InvariantCulture, out var px))
            return px;
        return fallback;
    }
    internal static Color CssColor(string value, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(value) || value is "transparent" or "initial" or "inherit" || value == "rgba(0, 0, 0, 0)")
            return fallback;
        var numbers = Regex.Matches(value, @"[\d.]+", RegexOptions.None, TimeSpan.FromSeconds(1));
        if (value.StartsWith("rgb") && numbers.Count >= 3)
        {
            var red = Math.Clamp((int)decimal.Parse(numbers[0].Value, CultureInfo.InvariantCulture), 0, 255);
            var green = Math.Clamp((int)decimal.Parse(numbers[1].Value, CultureInfo.InvariantCulture), 0, 255);
            var blue = Math.Clamp((int)decimal.Parse(numbers[2].Value, CultureInfo.InvariantCulture), 0, 255);
            var alpha = numbers.Count >= 4 ? Math.Clamp(decimal.Parse(numbers[3].Value, CultureInfo.InvariantCulture), 0, 1) : 1;
            return Color.FromArgb((int)(red * alpha + fallback.R * (1 - alpha)), (int)(green * alpha + fallback.G * (1 - alpha)), (int)(blue * alpha + fallback.B * (1 - alpha)));
        }
        try
        {
            return ColorTranslator.FromHtml(value);
        }
        catch (ArgumentException) { return fallback; }
    }
}
