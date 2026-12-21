using AngleSharp.Dom;
namespace TORB;

internal static class YahooNewsImages
{
    // Yahoo can replace an entire picture with a fallback img during offline script execution.
    // Match on the article link, never the position in the list or a script-provided image URL.
    internal static void Restore(IDocument original, IDocument rendered)
    {
        var photos = new Dictionary<string, IElement?>(StringComparer.Ordinal);
        foreach (var image in original.QuerySelectorAll("a[href] picture > img"))
        {
            var link = image.Closest("a[href]")!.GetAttribute("href");
            if (string.IsNullOrWhiteSpace(link) || !Uri.TryCreate(image.GetAttribute("src"), UriKind.Absolute, out var source) ||
                !UrlPolicy.Allowed(source) || source.IdnHost is not ("news-pctr.c.yimg.jp" or "newsatcl-pctr.c.yimg.jp")) continue;
            if (!photos.TryAdd(link, image)) photos[link] = null;
        }
        foreach (var link in rendered.QuerySelectorAll("a[href]"))
        {
            if (!photos.TryGetValue(link.GetAttribute("href")!, out var originalImage) || originalImage == null) continue;
            var images = link.QuerySelectorAll("img");
            if (images.Length != 1 || images[0].ParentElement?.LocalName == "picture") continue;
            var picture = rendered.CreateElement("picture");
            picture.AppendChild(originalImage.Clone(false));
            images[0].Replace(picture);
        }
    }
}
