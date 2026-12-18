using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using System.Globalization;
namespace TORB;
internal static class CssPageBuilder
{
    internal static IReadOnlyList<Uri> GetStylesheets(TextPage page)
    {
        using var document = new HtmlParser().ParseDocument(page.OriginalSourceHtml ?? page.SourceHtml ?? "");
        return document.QuerySelectorAll("link[rel~='stylesheet'][href]").Select(link => Resolve(page.Url, link.GetAttribute("href")))
            .Where(uri => uri != null && UrlPolicy.Allowed(uri)).Cast<Uri>().Distinct().Take(8).ToArray();
    }
    internal static CssPageSnapshot Build(TextPage page, AppearanceSettings settings, IReadOnlyList<string> sheets, string documentUrl)
    {
        using var document = new HtmlParser().ParseDocument(page.SourceHtml ?? "");
        using var original = new HtmlParser().ParseDocument(page.OriginalSourceHtml ?? page.SourceHtml ?? "");
        var allowed = original.QuerySelectorAll("img,video").Select(element => HtmlMediaReferences.Read(element, page.Url)?.Url).Where(url => url != null).ToHashSet(StringComparer.Ordinal);
        var media = document.QuerySelectorAll("img,video").ToDictionary(element => element, element => HtmlMediaReferences.Read(element, page.Url));
        var references = GetStylesheets(page);
        foreach (var link in document.QuerySelectorAll("link[rel~='stylesheet'][href]"))
        {
            int index = Array.IndexOf(references.ToArray(), Resolve(page.Url, link.GetAttribute("href")));
            if (index < 0 || index >= sheets.Count) continue;
            var style = document.CreateElement("style"); style.TextContent = CssStylePolicy.Sanitize(sheets[index]);
            if (link.GetAttribute("media") is { } mediaQuery) style.SetAttribute("media", mediaQuery);
            link.Replace(style);
        }
        foreach (var element in document.QuerySelectorAll("script,link,base,iframe,frame,object,embed,applet,svg,math,template,meta[http-equiv]")) element.Remove();
        foreach (var style in document.QuerySelectorAll("style")) style.TextContent = CssStylePolicy.Sanitize(style.TextContent);
        foreach (var element in document.All.ToArray())
        {
            foreach (var attribute in element.Attributes.ToArray())
                if (attribute.Name.StartsWith("on", StringComparison.OrdinalIgnoreCase) || attribute.Name is "src" or "srcset" or "action" or "formaction" or "ping" or "background" or "poster" or "target" or "download") element.RemoveAttribute(attribute.Name);
            if (element.HasAttribute("style")) element.SetAttribute("style", CssStylePolicy.SanitizeDeclaration(element.GetAttribute("style")!));
            if (element.LocalName is "input" or "button" or "textarea" or "select") element.SetAttribute("disabled", "");
            if (element.HasAttribute("href"))
            {
                string href = element.GetAttribute("href")!;
                if (!href.StartsWith('#'))
                {
                    var uri = Resolve(page.Url, href);
                    if (uri?.Scheme is "https" or "http") element.SetAttribute("href", BrowserInput.NormalizeSearchLink(uri).AbsoluteUri);
                    else element.RemoveAttribute("href");
                }
            }
        }
        var images = new Dictionary<string, string>(); var videos = new List<PageMediaReference>();
        var renderedImages = document.QuerySelectorAll("img").ToArray();
        for (int index = 0; index < renderedImages.Length; index++)
        {
            var image = renderedImages[index];
            var source = media[image];
            if (!settings.ShowPageImages || source == null || !allowed.Contains(source.Url) || images.Count >= 12) { image.Remove(); continue; }
            string resource = documentUrl + "/image/" + images.Count; images[resource] = source.Url;
            image.SetAttribute("src", resource); image.SetAttribute("loading", "lazy");
        }
        foreach (var video in document.QuerySelectorAll("video,audio,source"))
        {
            if (!settings.ShowPageVideos || video.LocalName != "video" || videos.Count >= 4) { video.Remove(); continue; }
            var reference = media[video];
            if (reference == null || !allowed.Contains(reference.Url)) { video.Remove(); continue; }
            var link = document.CreateElement("a"); link.SetAttribute("href", documentUrl + "/video/" + videos.Count); link.TextContent = "Play video · " + reference.Label;
            videos.Add(reference); video.Replace(link);
        }
        if (page.SelectedSelector is { } selector)
        {
            var section = document.QuerySelector(selector)?.Clone(true);
            document.Body!.TextContent = "";
            if (section != null) document.Body.AppendChild(section);
            else document.Body.TextContent = "The saved element was not found. Choose another section.";
        }
        var policy = document.CreateElement("meta"); policy.SetAttribute("http-equiv", "Content-Security-Policy");
        policy.SetAttribute("content", "default-src 'none'; script-src 'none'; style-src 'unsafe-inline'; img-src 'self' data:; media-src 'none'; font-src 'none'; connect-src 'none'; frame-src 'none'; object-src 'none'; form-action 'none'; base-uri 'none'");
        document.Head!.Prepend(policy);
        var defaults = document.CreateElement("style");
        string color = settings.Mode == "dark" ? "#f0f0f0" : "#191b1e";
        string background = settings.Mode == "dark" ? "#181b20" : settings.Mode == "sepia" ? "#f5ebd2" : "#ffffff";
        defaults.TextContent = "html{color:" + color + ";background:" + background + "}body{margin:24px}img{max-width:100%;height:auto}*,*::before,*::after{animation:none!important;transition:none!important}";
        document.Head.InsertBefore(defaults, document.Head.ChildNodes.Skip(1).FirstOrDefault());
        var overrides = document.CreateElement("style"); overrides.TextContent = CssReadingStyle.Build(settings); document.Head.AppendChild(overrides);
        return new("<!doctype html>" + document.DocumentElement!.OuterHtml, images, videos);
    }
    private static Uri? Resolve(string address, string? value) => Uri.TryCreate(new Uri(address), value, out var uri) ? uri : null;
}
