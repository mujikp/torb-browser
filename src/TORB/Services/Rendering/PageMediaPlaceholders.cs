namespace TORB;

internal static class PageMediaPlaceholders
{
    private static readonly Lazy<InlineImageData> VideoImage = new(PageMediaRaster.VideoPlaceholder);
    internal static InlineImageData Video => VideoImage.Value;
}
