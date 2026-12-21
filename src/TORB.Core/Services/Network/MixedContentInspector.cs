using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using AngleSharp.Css.Values;
using System.Globalization;
using System.Text;

namespace TORB;

public static class MixedContentInspector
{
    public static HashSet<string> InspectHtml(string html, string url, int depth = 0)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        if (depth > 3)
            return found;
        using var doc = new HtmlParser().ParseDocument(html);
        var source = new Uri(url);
        if (Uri.TryCreate(source, doc.QuerySelector("base[href]")?.GetAttribute("href"), out var declared) && declared.Scheme is "http" or "https")
            source = declared;
        foreach (var el in doc.All)
        {
            var attributes = el.LocalName switch
            {
                "img" or "source" => new[] { "src", "data-src", "data-original" },
                "a" or "area" or "base" => ["href"],
                "form" => ["action"],
                "button" or "input" when el.HasAttribute("formaction") => ["formaction"],
                "video" => ["src", "poster", "data-src"],
                "audio" or "script" or "iframe" or "frame" or "embed" or "track" => ["src"],
                "object" => ["data"],
                "image" or "use" => ["href", "xlink:href"],
                "input" when el.GetAttribute("type")?.Equals("image", StringComparison.OrdinalIgnoreCase) == true => ["src"],
                "link" when (el.GetAttribute("rel") ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Any(x => new[] { "stylesheet", "icon", "preload", "modulepreload", "prefetch", "manifest", "apple-touch-icon" }.Contains(x, StringComparer.OrdinalIgnoreCase)) => ["href"],
                "body" or "table" or "td" or "th" => ["background"],
                _ => Array.Empty<string>()
            };
            if (el.LocalName == "meta" && string.Equals(el.GetAttribute("http-equiv"), "refresh", StringComparison.OrdinalIgnoreCase))
            {
                var content = el.GetAttribute("content") ?? "";
                var at = content.IndexOf("url=", StringComparison.OrdinalIgnoreCase);
                if (at >= 0)
                    Add(content[(at + 4)..].Trim().Trim('\'', '"'), source, found);
            }
            foreach (var attribute in attributes)
                Add(el.GetAttribute(attribute), source, found);
            if (el.LocalName is "img" or "source")
            foreach (var candidate in SourceSet(el.GetAttribute("srcset") ?? ""))
                Add(candidate, source, found);
            if (el.GetAttribute("style") is { } inline)
                InspectCss("x{" + inline + "}", source, found);
            if (el.LocalName == "style")
                InspectCss(el.TextContent, source, found);
            if (el.LocalName == "iframe" && el.GetAttribute("srcdoc") is { } nested)
                found.UnionWith(InspectHtml(nested, source.AbsoluteUri, depth + 1));
        }
        return found;
    }
    private static void Add(string? value, Uri source, HashSet<string> found)
    {
        if (!string.IsNullOrWhiteSpace(value) && Uri.TryCreate(source, value.Trim(), out var target) && target.Scheme == "http")
            found.Add(target.AbsoluteUri);
    }
    private static IEnumerable<string> SourceSet(string text)
    {
        // Follow srcset's URL/descriptor separation, preserving commas inside data URLs.
        var i = 0;
        while (i < text.Length)
        {
            while (i < text.Length && (char.IsWhiteSpace(text[i]) || text[i] == ','))
                i++;
            var start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]))
                i++;
            var value = text[start..i];
            if (value.Length == 0)
                break;
            yield return value.TrimEnd(',');
            if (value.EndsWith(','))
                continue;
            while (i < text.Length && text[i] != ',')
                i++;
        }
    }
    public static void InspectCss(string css, Uri source, HashSet<string> found)
    {
        var sheet = new CssParser().ParseStyleSheet(NormalizeUrlEscapes(css));
        void Values(ICssValue? value, int depth)
        {
            if (value == null || depth > 16)
                return;
            if (value is CssUrlValue url)
            {
                Add(url.Path, source, found);
                return;
            }
            if (value is ICssMultipleValue multiple)
            {
                foreach (var child in multiple)
                    Values(child, depth + 1);
                return;
            }
            if (value is ICssFunctionValue function)
            foreach (var child in function.Arguments)
                Values(child, depth + 1);
            if (value is ICssCompositeValue)
            {
                foreach (var property in value.GetType().GetProperties())
                {
                    if (property.GetIndexParameters().Length != 0)
                        continue;
                    if (typeof(ICssValue).IsAssignableFrom(property.PropertyType))
                        Values(property.GetValue(value) as ICssValue, depth + 1);
                    else if (typeof(IEnumerable<ICssValue>).IsAssignableFrom(property.PropertyType) && property.GetValue(value) is IEnumerable<ICssValue> items)
                    foreach (var item in items)
                        Values(item, depth + 1);
                }
            }
        }
        void Declarations(IEnumerable<ICssProperty> declaration)
        {
            foreach (var property in declaration)
                Values(property.RawValue, 0);
        }
        void Rules(ICssRuleList rules, int depth)
        {
            if (depth > 32)
                return;
            foreach (var rule in rules)
            {
                if (rule is ICssImportRule import)
                    Add(import.Href, source, found);
                if (rule is ICssStyleRule style)
                    Declarations(style.Style);
                if (rule is ICssFontFaceRule font)
                    Declarations(font);
                if (rule is ICssGroupingRule group)
                    Rules(group.Rules, depth + 1);
            }
        }
        Rules(sheet.Rules, 0);
    }
    internal static string NormalizeUrlEscapes(string css)
    {
        // AngleSharp.Css 1.5.0 misreads hex escapes in URL values. Normalize only
        // identifier letters and URL-safe separators, keeping CSS structural escapes intact.
        var output = new StringBuilder(css.Length);
        char quote = '\0';
        var inUrl = false;
        var comment = false;
        for (var i = 0; i < css.Length; i++)
        {
            var c = css[i];
            if (comment)
            {
                output.Append(c);
                if (c == '*' && i + 1 < css.Length && css[i + 1] == '/')
                {
                    output.Append('/');
                    i++;
                    comment = false;
                }
                continue;
            }
            if (quote == '\0' && c == '/' && i + 1 < css.Length && css[i + 1] == '*')
            {
                output.Append("/*");
                i++;
                comment = true;
                continue;
            }
            if (c == '\\' && i + 1 < css.Length)
            {
                var end = i + 1;
                while (end < css.Length && end < i + 7 && Uri.IsHexDigit(css[end]))
                    end++;
                var hex = end > i + 1;
                var code = hex ? int.Parse(css.AsSpan(i + 1, end - i - 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture) : css[end++];
                if (hex && end < css.Length && char.IsWhiteSpace(css[end]))
                {
                    if (css[end] == '\r' && end + 1 < css.Length && css[end + 1] == '\n')
                        end++;
                    end++;
                }
                if ((code is >= 'A' and <= 'Z' or >= 'a' and <= 'z') || ((quote != '\0' || inUrl) && code is ':' or '/' or '.'))
                    output.Append((char)code);
                else
                    output.Append(css.AsSpan(i, end - i));
                i = end - 1;
                continue;
            }
            if (quote != '\0')
            {
                if (c == quote)
                    quote = '\0';
            }
            else if (c is '\'' or '"')
                quote = c;
            else if (c == '(')
            {
                var end = output.Length - 1;
                while (end >= 0 && char.IsWhiteSpace(output[end]))
                    end--;
                inUrl = end >= 2 && char.ToLowerInvariant(output[end - 2]) == 'u' && char.ToLowerInvariant(output[end - 1]) == 'r' && char.ToLowerInvariant(output[end]) == 'l' && (end < 3 || !(char.IsLetterOrDigit(output[end - 3]) || output[end - 3] is '-' or '_'));
            }
            else if (c == ')')
                inUrl = false;
            output.Append(c);
        }
        return output.ToString();
    }
}
