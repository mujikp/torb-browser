using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
namespace TORB;
internal static class CssStylePolicy
{
    internal const int MAX_CSS_BYTES = 2 * 1024 * 1024;
    private const int MAX_RULES = 4096;
    internal static string Sanitize(string css)
    {
        if (css.Length > MAX_CSS_BYTES) throw new InvalidDataException("css.size.limit");
        int rules = 0;
        string FilterRules(IEnumerable<ICssRule> items, int depth)
        {
            if (depth > 8) throw new InvalidDataException("css.depth.limit");
            var accepted = new List<string>();
            foreach (var rule in items)
            {
                if (++rules > MAX_RULES) throw new InvalidDataException("css.rules.limit");
                if (rule is ICssStyleRule style && style.SelectorText.Length < 4096)
                    accepted.Add(style.SelectorText + "{" + Filter(style.Style) + "}");
                else if (rule is ICssGroupingRule group)
                {
                    string prefix = rule.CssText.Split('{', 2)[0].Trim();
                    if (prefix.StartsWith("@media", StringComparison.OrdinalIgnoreCase) || prefix.StartsWith("@supports", StringComparison.OrdinalIgnoreCase))
                        accepted.Add(prefix + "{" + FilterRules(group.Rules, depth + 1) + "}");
                }
            }
            return string.Join("\n", accepted);
        }
        return FilterRules(CreateParser().ParseStyleSheet(css).Rules, 0).Replace("</", @"<\2f ", StringComparison.Ordinal);
    }
    internal static string SanitizeDeclaration(string css, bool clearBackground) => Filter(CreateParser().ParseDeclaration(css), clearBackground);
    private static CssParser CreateParser() => new(new CssParserOptions { IsIncludingUnknownDeclarations = true, IsToleratingInvalidSelectors = true });
    private static string Filter(ICssStyleDeclaration? style, bool clearBackground = false) => style == null ? "" : string.Join(";", style
        .Where(property => !clearBackground || !property.Name.StartsWith("background", StringComparison.OrdinalIgnoreCase))
        .Where(property => property.Name is not ("behavior" or "-moz-binding") && property.Value.Length < 16_384 && !HasResource(property.Value))
        .Select(property => property.Name + ":" + property.Value + (property.IsImportant ? "!important" : "")));
    private static bool HasResource(string value) => value.Contains('\\') || new[] { "url", "image-set", "expression", "paint(", "src(" }.Any(word => value.Contains(word, StringComparison.OrdinalIgnoreCase));
}
