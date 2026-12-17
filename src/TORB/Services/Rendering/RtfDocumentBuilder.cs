using System.Drawing;
using System.Text;
using static TORB.ReadingRenderer;

namespace TORB;

internal sealed class RtfDocumentBuilder(TextPage page, ReadingStyle style, bool transparentBackground, PageMediaRenderContext? mediaContext)
{
    private readonly List<string> fonts = [];
    private readonly List<Color> colors = [];
    private readonly StringBuilder rtfBody = new("\\viewkind4\\pard ");
    private readonly StringBuilder plainText = new();
    private readonly List<LinkRange> links = [];
    private readonly List<PageMediaRegion> mediaRegions = [];
    private readonly decimal baseSize = page.BodyStyle?.FontSize ?? 12;
    private int mediaIndex;
    private int GetFontIndex(string font)
    {
        var index = fonts.IndexOf(font);
        if (index < 0)
        {
            index = fonts.Count;
            fonts.Add(font);
        }
        return index;
    }
    private int GetColorIndex(Color color)
    {
        var index = colors.FindIndex(c => c.ToArgb() == color.ToArgb());
        if (index < 0)
        {
            index = colors.Count;
            colors.Add(color);
        }
        return index + 1;
    }
    internal void Append(TextSpan span)
    {
        if (span.Media is { } media)
            AppendMedia(span, media);
        else
            AppendText(span);
    }
    private void AppendMedia(TextSpan span, PageMediaReference media)
    {
        int instance = mediaIndex++;
        if (mediaContext == null || (media.Kind == PageMediaKind.Image ? !mediaContext.ShowImages : !mediaContext.ShowVideos))
            return;
        InlineImageData? image = null;
        mediaContext.Images.TryGetValue(media.Kind == PageMediaKind.Video ? media.PosterUrl ?? "" : media.Url, out image);
        if (image == null && media.Kind == PageMediaKind.Video)
            image = PageMediaPlaceholders.Video;
        if (image == null)
            return;
        int width = Math.Max(1, Math.Min(media.Kind == PageMediaKind.Video ? 720 : image.Width, Math.Min(1000, mediaContext.ViewportWidth - 8)));
        int height = Math.Max(1, (int)Math.Round(image.Height * width / (double)image.Width));
        if (media.Kind == PageMediaKind.Video)
            height += 34;
        if (plainText.Length > 0 && plainText[^1] != '\n')
        {
            rtfBody.Append("\\par ");
            plainText.Append('\n');
        }
        rtfBody.Append("\\ul0\\b0\\i0 ").Append(NativeInlineImage.PictureRtf(image, new Size(width, height)));
        mediaRegions.Add(new(media.Url, media.Kind, plainText.Length, width, height, instance));
        if (span.Link != null)
            links.Add(new(plainText.Length, 1, span.Link));
        plainText.Append(' ');
        rtfBody.Append("\\par ");
        plainText.Append('\n');
        return;
    }
    private void AppendText(TextSpan span)
    {
        var site = span.Site ?? new SiteTypography("serif", 12, 0, 1.2m, Color.Black, page.Background ?? Color.White, span.Link != null);
        var selectedColor = span.Link != null ? style.LinkColor : span.Heading > 0 ? style.HeadingColors[span.Heading - 1] : span.Emphasis ? style.StrongColor : style.TextColor;
        var color = GetColorIndex(selectedColor ?? site.Color);
        var background = GetColorIndex(style.Background ?? site.Background);
        var font = GetFontIndex(ResolveFont(style.FontFamily ?? site.FontFamily));
        var size = Math.Clamp(style.FontSize.HasValue ? style.FontSize.Value * site.FontSize / baseSize : site.FontSize, 4, 150);
        var halfPoints = (int)Math.Round(size * 2);
        var lineTwips = (int)Math.Round(size * (style.LineHeight ?? site.LineHeight) * 20);
        rtfBody.Append($"\\f{font}\\cf{color}{(transparentBackground ? "" : $"\\highlight{background}")}\\fs{halfPoints}\\sl{lineTwips}\\slmult0\\expndtw{(int)Math.Round((style.LetterSpacing ?? site.LetterSpacing) * 20)}");
        rtfBody.Append(span.Bold ? "\\b" : "\\b0").Append(span.Italic ? "\\i" : "\\i0").Append(site.Underline ? "\\ul " : "\\ul0 ");
        // RTF is generated exclusively from escaped text, never from page markup.
        var text = span.Text.Replace("\r\n", "\n").Replace("\r", "\n");
        text = new string(text.Where(c => !char.IsControl(c) || c is '\n' or '\t').ToArray());
        rtfBody.Append(Escape(text));
        if (span.Link != null)
            links.Add(new(plainText.Length, text.Length, span.Link, ResolveFont(style.FontFamily ?? site.FontFamily), halfPoints / 2m, style.LineHeight ?? site.LineHeight));
        plainText.Append(text);
    }
    internal RtfPage Build()
    {
        var header = new StringBuilder("{\\rtf1\\ansi\\ansicpg1252\\uc1\\deff0{\\fonttbl");
        if (fonts.Count == 0)
            fonts.Add("Times New Roman");
        for (var i = 0; i < fonts.Count; i++)
            header.Append($"{{\\f{i} ").Append(Escape(fonts[i])).Append(";}");
        header.Append("}{\\colortbl;");
        foreach (var c in colors)
            header.Append($"\\red{c.R}\\green{c.G}\\blue{c.B};");
        return new(header.Append('}').Append(rtfBody).Append("\\par }").ToString(), plainText.ToString(), links, mediaRegions);
    }
}
