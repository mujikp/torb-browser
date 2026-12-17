using System.Drawing;
using System.Globalization;
using System.Text;

namespace LegacyRendering;

using TORB;

public sealed class ReadingStyle
{
    public string? FontFamily
    {
        get; set;
    }
    public decimal? FontSize
    {
        get; set;
    }
    public decimal? LetterSpacing
    {
        get; set;
    }
    public decimal? LineHeight
    {
        get; set;
    }
    public Color? TextColor
    {
        get; set;
    }
    public Color? Background
    {
        get; set;
    }
    public Color? StrongColor
    {
        get; set;
    }
    public Color? LinkColor
    {
        get; set;
    }
    public Color?[] HeadingColors { get; } = new Color?[6];
}
public record LinkRange(int Start, int Length, string Url);
public record RtfPage(string Rtf, string PlainText, IReadOnlyList<LinkRange> Links);

public static class ReadingRenderer
{
    private static readonly Lazy<HashSet<string>> InstalledFonts = new(() =>
    {
        using var installed = new System.Drawing.Text.InstalledFontCollection();
        return installed.Families.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    });
    public static string ResolveFont(string? families)
    {
        foreach (var raw in (families ?? "serif").Split(','))
        {
            var font = raw.Trim().Trim('\'', '"');
            var generic = font.ToLowerInvariant() switch
            {
                "serif" => "Times New Roman",
                "sans-serif" => "Arial",
                "monospace" => "Courier New",
                "system-ui" or "ui-sans-serif" => SystemFonts.MessageBoxFont!.FontFamily.Name,
                "ui-serif" => "Times New Roman",
                "ui-monospace" => "Consolas",
                _ => font
            };
            if (InstalledFonts.Value.Contains(generic))
                return generic;
        }
        return "Times New Roman";
    }
    public static string Escape(string value)
    {
        var b = new StringBuilder();
        foreach (var c in value)
        {
            if (c is '\\' or '{' or '}')
                b.Append('\\').Append(c);
            else if (c == '\n')
                b.Append("\\par\n");
            else if (c == '\t')
                b.Append("\\tab ");
            else if (c == '\r' || (char.IsControl(c) && c != '\t'))
            {
            }
            else if (c > 127)
                b.Append("\\u").Append(unchecked((short)c).ToString(CultureInfo.InvariantCulture)).Append('?');
            else
                b.Append(c);
        }
        return b.ToString();
    }
    public static RtfPage Render(TextPage page, ReadingStyle style)
    {
        var fonts = new List<string>();
        var colors = new List<Color>();
        int FontIndex(string font)
        {
            var index = fonts.IndexOf(font);
            if (index < 0)
            {
                index = fonts.Count;
                fonts.Add(font);
            }
            return index;
        }
        int ColorIndex(Color color)
        {
            var index = colors.FindIndex(c => c.ToArgb() == color.ToArgb());
            if (index < 0)
            {
                index = colors.Count;
                colors.Add(color);
            }
            return index + 1;
        }
        var b = new StringBuilder("\\viewkind4\\pard ");
        var plain = new StringBuilder();
        var links = new List<LinkRange>();
        var baseSize = page.BodyStyle?.FontSize ?? 12;
        foreach (var span in page.Spans)
        {
            var site = span.Site ?? new SiteTypography("serif", 12, 0, 1.2m, Color.Black, page.Background ?? Color.White, span.Link != null);
            var selectedColor = span.Link != null ? style.LinkColor : span.Heading > 0 ? style.HeadingColors[span.Heading - 1] : span.Emphasis ? style.StrongColor : style.TextColor;
            var color = ColorIndex(selectedColor ?? site.Color);
            var background = ColorIndex(style.Background ?? site.Background);
            var font = FontIndex(ResolveFont(style.FontFamily ?? site.FontFamily));
            var size = Math.Clamp(style.FontSize.HasValue ? style.FontSize.Value * site.FontSize / baseSize : site.FontSize, 4, 150);
            var halfPoints = (int)Math.Round(size * 2);
            var lineTwips = (int)Math.Round(size * (style.LineHeight ?? site.LineHeight) * 20);
            b.Append($"\\f{font}\\cf{color}\\highlight{background}\\fs{halfPoints}\\sl{lineTwips}\\slmult0\\expndtw{(int)Math.Round((style.LetterSpacing ?? site.LetterSpacing) * 20)}");
            b.Append(span.Bold ? "\\b" : "\\b0").Append(span.Italic ? "\\i" : "\\i0").Append(site.Underline ? "\\ul " : "\\ul0 ");
            // RTF is generated exclusively from escaped text, never from page markup.
            b.Append(Escape(span.Text));
            if (span.Link != null)
                links.Add(new(plain.Length, span.Text.Length, span.Link));
            plain.Append(span.Text);
        }
        var header = new StringBuilder("{\\rtf1\\ansi\\ansicpg1252\\uc1\\deff0{\\fonttbl");
        if (fonts.Count == 0)
            fonts.Add("Times New Roman");
        for (var i = 0; i < fonts.Count; i++)
            header.Append($"{{\\f{i} ").Append(Escape(fonts[i])).Append(";}");
        header.Append("}{\\colortbl;");
        foreach (var c in colors)
            header.Append($"\\red{c.R}\\green{c.G}\\blue{c.B};");
        return new(header.Append('}').Append(b).Append('}').ToString(), plain.ToString(), links);
    }
}
