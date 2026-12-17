using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using System.Drawing;
using System.Globalization;
namespace TORB;

internal static class SafePageCss
{
    private static readonly HashSet<string> ALLOWED_PROPERTIES = new(StringComparer.OrdinalIgnoreCase) { "font-family", "font-size", "font-weight", "font-style", "color", "background-color", "text-decoration", "line-height", "letter-spacing", "white-space", "display" };
    internal static string Sanitize(string html)
    {
        using var document = new HtmlParser().ParseDocument(html);
        foreach (var link in document.QuerySelectorAll("link"))
            link.Remove();
        var parser = new CssParser();
        int rules = 0;
        foreach (var element in document.QuerySelectorAll("style"))
        {
            if (element.TextContent.Length > 128_000)
                throw new InvalidDataException("ページ内CSSが大きすぎます。");
            var sheet = parser.ParseStyleSheet(element.TextContent);
            var safe = new List<string>();
            foreach (var rule in sheet.Rules.OfType<ICssStyleRule>())
            {
                if (++rules > 128)
                    throw new InvalidDataException("ページ内CSSのルール数が上限を超えました。");
                string selector = rule.SelectorText;
                if (selector.Length > 128 || selector.Contains(":has", StringComparison.OrdinalIgnoreCase) || selector.Count(character => character is ' ' or '>' or '+' or '~') > 8)
                    continue;
                safe.Add(selector + "{" + Filter(rule.Style) + "}");
            }
            element.TextContent = string.Join("\n", safe);
        }
        foreach (var element in document.QuerySelectorAll("[style]"))
            element.SetAttribute("style", Filter(parser.ParseDeclaration(element.GetAttribute("style") ?? "")));
        return document.DocumentElement!.OuterHtml;
    }
    private static string Filter(ICssStyleDeclaration? declaration) => declaration == null ? "" : string.Join(";", declaration.Where(property => ALLOWED_PROPERTIES.Contains(property.Name) && property.Value.Length < 256 && !property.Value.Contains("url", StringComparison.OrdinalIgnoreCase) && !property.Value.Contains("expression", StringComparison.OrdinalIgnoreCase)).Select(property => property.Name + ":" + property.Value + (property.IsImportant ? "!important" : "")));
    internal static SiteTypography Read(IElement element, SiteTypography fallback)
    {
        var css = element.ComputeCurrentStyle();
        decimal pixels = PageParser.CssPixels(css.GetPropertyValue("font-size"), fallback.FontSize / .75m);
        decimal size = Math.Clamp(pixels * .75m, 8, 48);
        string height = css.GetPropertyValue("line-height");
        decimal line = decimal.TryParse(height, NumberStyles.Float, CultureInfo.InvariantCulture, out var multiplier) ? multiplier : height.EndsWith("px") ? PageParser.CssPixels(height, pixels * 1.2m) / Math.Max(1, pixels) : fallback.LineHeight;
        string family = css.GetPropertyValue("font-family");
        return new(string.IsNullOrWhiteSpace(family) ? fallback.FontFamily : family, size,
            Math.Clamp(PageParser.CssPixels(css.GetPropertyValue("letter-spacing"), 0) * .75m, -1, 10), Math.Clamp(line, 1, 4),
            PageParser.CssColor(css.GetPropertyValue("color"), fallback.Color), PageParser.CssColor(css.GetPropertyValue("background-color"), fallback.Background), css.GetPropertyValue("text-decoration").Contains("underline") || fallback.Underline);
    }
}
