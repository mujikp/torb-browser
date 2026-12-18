namespace TORB;

internal static class BrandAssets
{
    internal static byte[] LogoBytes()
    {
        using var stream = typeof(BrandAssets).Assembly.GetManifestResourceStream("TORB.Brand.Logo.png") ?? throw new InvalidDataException("Missing brand image.");
        using var output = new MemoryStream(); stream.CopyTo(output); return output.ToArray();
    }
}
