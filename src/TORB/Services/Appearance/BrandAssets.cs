namespace TORB;

internal static class BrandAssets
{
    internal static Bitmap LoadLogo()
    {
        using var stream = typeof(BrandAssets).Assembly.GetManifestResourceStream("TORB.Brand.Logo.png") ?? throw new InvalidDataException("ロゴ資源がありません。");
        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }
    internal static Icon LoadIcon()
    {
        using var stream = typeof(BrandAssets).Assembly.GetManifestResourceStream("TORB.Brand.App.ico") ?? throw new InvalidDataException("アイコン資源がありません。");
        using var icon = new Icon(stream);
        return (Icon)icon.Clone();
    }
}
