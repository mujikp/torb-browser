namespace TORB;
internal sealed record CssPageSnapshot(string Html, IReadOnlyDictionary<string, string> Images, IReadOnlyList<PageMediaReference> Videos, Uri? SearchEndpoint);
