using System.Drawing;
using System.Globalization;
using System.Text;

namespace TORB;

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
    public static RtfPage Render(TextPage page, ReadingStyle style, bool transparentBackground = false, PageMediaRenderContext? mediaContext = null)
    {
        var document = new RtfDocumentBuilder(page, style, transparentBackground, mediaContext);
        foreach (var span in page.Spans) document.Append(span);
        return document.Build();
    }
}
