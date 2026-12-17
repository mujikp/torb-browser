using AngleSharp.Dom;

namespace TORB;

internal static class HtmlMediaReferences
{
    internal static PageMediaReference? Read(IElement element, string pageUrl)
    {
        string? Resolve(string? value) => string.IsNullOrWhiteSpace(value) ? null : Uri.TryCreate(new Uri(pageUrl), value.Trim(), out var uri) && uri.Scheme is "https" or "http" ? uri.AbsoluteUri : null;
        string Label() { var value = element.GetAttribute("alt") ?? element.GetAttribute("aria-label") ?? element.GetAttribute("title") ?? ""; return value.Length > 160 ? value[..160] : value; }
        if (element.LocalName == "img")
        {
            if (int.TryParse(element.GetAttribute("width"), out var width) && int.TryParse(element.GetAttribute("height"), out var height) && width <= 2 && height <= 2) return null;
            var source = element.GetAttribute("data-src") ?? element.GetAttribute("data-original") ?? element.GetAttribute("src");
            if (string.IsNullOrWhiteSpace(source)) source = (element.GetAttribute("srcset") ?? "").Split(',').FirstOrDefault()?.Trim().Split(' ')[0];
            return Resolve(source) is { } url ? new(url, PageMediaKind.Image, Label()) : null;
        }
        if (element.LocalName == "video")
        {
            var source = element.GetAttribute("src") ?? element.GetAttribute("data-src");
            if (string.IsNullOrWhiteSpace(source)) source = element.QuerySelector("source[type='video/mp4']")?.GetAttribute("src") ?? element.QuerySelector("source[src]")?.GetAttribute("src");
            return Resolve(source) is { } url ? new(url, PageMediaKind.Video, Label(), Resolve(element.GetAttribute("poster")), element.HasAttribute("loop")) : null;
        }
        return null;
    }
}
