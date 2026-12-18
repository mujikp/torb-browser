using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TORB;

internal static class SafeRasterDecoder
{
    private static bool HasRasterHeader(byte[] bytes) => bytes.Length >= 12 &&
        (bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
         bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255 ||
         bytes[0] == 'G' && bytes[1] == 'I' && bytes[2] == 'F' ||
         bytes[0] == 'B' && bytes[1] == 'M' ||
         bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F' && bytes[8] == 'W' && bytes[9] == 'E' && bytes[10] == 'B' && bytes[11] == 'P');
    internal static RasterImageData DecodePage(byte[] bytes)
    {
        if (bytes.Length > TorWebClient.MAX_IMAGE_BYTES || !HasRasterHeader(bytes))
            throw new InvalidDataException("Unsupported or oversized raster image.");
        var source = Decode(bytes, 20_000_000, 1000, 720);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var encoded = new MemoryStream();
        encoder.Save(encoded);
        if (encoded.Length > 12 * 1024 * 1024) throw new InvalidDataException("Decoded image exceeds its memory budget.");
        return new(encoded.ToArray(), source.PixelWidth, source.PixelHeight);
    }
    internal static BitmapSource DecodeBackground(string file)
    {
        if (new FileInfo(file).Length > 20 * 1024 * 1024)
            throw new InvalidDataException("Background images must be at most 20 MB.");
        byte[] bytes = File.ReadAllBytes(file);
        bool isPng = bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        bool isJpeg = bytes.Length >= 3 && bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255;
        if (!isPng && !isJpeg) throw new InvalidDataException("Choose a PNG or JPEG background.");
        return Decode(bytes, 40_000_000, 2560, 2560);
    }
    internal static byte[] EncodeBackground(string file)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(DecodeBackground(file)));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }
    internal static BitmapSource DecodeTrustedPng(RasterImageData image) => Decode(image.Png, 20_000_000, 1000, 720);
    private static BitmapSource Decode(byte[] bytes, long maximumPixels, int maximumWidth, int maximumHeight)
    {
        using var stream = new MemoryStream(bytes, false);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
        var source = decoder.Frames[0];
        if (source.PixelWidth < 1 || source.PixelHeight < 1 || (long)source.PixelWidth * source.PixelHeight > maximumPixels)
            throw new InvalidDataException("Image dimensions exceed the pixel budget.");
        double scale = Math.Min(1, Math.Min(maximumWidth / (double)source.PixelWidth, maximumHeight / (double)source.PixelHeight));
        BitmapSource resized = scale < 1 ? new TransformedBitmap(source, new ScaleTransform(scale, scale)) : source;
        var converted = new FormatConvertedBitmap(resized, PixelFormats.Pbgra32, null, 0);
        int stride = checked(converted.PixelWidth * 4);
        var pixels = new byte[checked(stride * converted.PixelHeight)];
        converted.CopyPixels(pixels, stride, 0);
        var result = BitmapSource.Create(converted.PixelWidth, converted.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        result.Freeze();
        return result;
    }
}
