using System.Drawing;
using Color = System.Drawing.Color;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TORB;

internal static class PageMediaRaster
{
    private const long MAX_SOURCE_PIXELS = 20_000_000;
    internal static InlineImageData Decode(byte[] bytes)
    {
        if (!IsRaster(bytes)) throw new InvalidDataException("対応する画像形式ではありません。");
        using var stream = new MemoryStream(bytes, false);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
        var source = decoder.Frames[0];
        if (source.PixelWidth < 1 || source.PixelHeight < 1 || (long)source.PixelWidth * source.PixelHeight > MAX_SOURCE_PIXELS) throw new InvalidDataException("画像の画素数が上限を超えています。");
        double scale = Math.Min(1, Math.Min(1000d / source.PixelWidth, 720d / source.PixelHeight));
        var resized = new TransformedBitmap(source, new ScaleTransform(scale, scale));
        var converted = new FormatConvertedBitmap(resized, PixelFormats.Bgra32, null, 0);
        int width = converted.PixelWidth, height = converted.PixelHeight;
        var pixels = new byte[width * height * 4]; converted.CopyPixels(pixels, width * 4, 0);
        using var image = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var locked = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try { Marshal.Copy(pixels, 0, locked.Scan0, pixels.Length); } finally { image.UnlockBits(locked); }
        return FromBitmap(image);
    }
    internal static InlineImageData FromBitmap(Bitmap image) => new(Convert.ToHexString(NativeInlineImage.EncodeMetafile(image)), image.Width, image.Height);
    private static bool IsRaster(byte[] bytes) => bytes.Length >= 12 &&
        (bytes.AsSpan(0, 8).SequenceEqual(new byte[] {137,80,78,71,13,10,26,10}) ||
        bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255 ||
        bytes[0] == 'G' && bytes[1] == 'I' && bytes[2] == 'F' ||
        bytes[0] == 'B' && bytes[1] == 'M' ||
        bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F' && bytes[8] == 'W' && bytes[9] == 'E' && bytes[10] == 'B' && bytes[11] == 'P');
    internal static InlineImageData VideoPlaceholder()
    {
        using var image = new Bitmap(320, 180);
        using var graphics = Graphics.FromImage(image); graphics.Clear(Color.FromArgb(32, 36, 44));
        TextRenderer.DrawText(graphics, "動画", SystemFonts.MessageBoxFont, new Rectangle(0, 0, 320, 180), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        return FromBitmap(image);
    }
}
