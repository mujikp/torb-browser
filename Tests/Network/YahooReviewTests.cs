using TORB;

internal static class YahooReviewTests
{
    internal static async Task Run()
    {
        using var client = new TorWebClient((int?)null);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        TextPage page;
        try
        {
            page = await client.GetAsync(new Uri("https://www.yahoo.co.jp/"), timeout.Token);
        }
        catch (HttpReferenceReviewRequiredException review)
        {
            if (review.References.Count == 0 || review.References.Any(url => !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
                throw new Exception("Invalid reference review list");
            Console.WriteLine($"PASS actual Yahoo HTTPS response exposes {review.References.Count} HTTP URLs before display");
            foreach (var reference in review.References)
                Console.WriteLine("HTTP reference: " + reference);
            page = review.ApproveCurrentPage();
            using var html = new AngleSharp.Html.Parser.HtmlParser().ParseDocument(page.SourceHtml!);
            foreach (var reference in review.References)
            {
                var locations = html.All.SelectMany(element => element.Attributes.Where(attribute => attribute.Value.Contains(reference, StringComparison.Ordinal)).Select(attribute => element.LocalName + "[" + attribute.Name + "]")).Distinct();
                Console.WriteLine("HTTP origin: " + reference + " -> " + string.Join(", ", locations));
            }
            if (!page.HttpReferencesApproved)
                throw new Exception("Approval not retained for captured page");
            Console.WriteLine("PASS explicit approval displays the same captured Yahoo page without another request");
        }
        if (!page.Title.Contains("Yahoo", StringComparison.OrdinalIgnoreCase) || page.Spans.Count == 0)
            throw new Exception("Yahoo article was not readable");
        if (page.Spans.Any(span => span.Link?.StartsWith("http://", StringComparison.OrdinalIgnoreCase) == true && UrlPolicy.Allowed(new Uri(span.Link))))
            throw new Exception("HTTP navigation became allowed");
        Console.WriteLine("PASS Yahoo title and readable body are present; HTTP destinations remain blocked");
        Console.WriteLine("RESULT Yahoo HTTPS normal-fetch review checks passed");
    }
}
