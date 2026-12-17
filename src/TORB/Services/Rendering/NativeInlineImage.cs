using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TORB;

internal static class NativeInlineImage
{
    [DllImport("gdiplus.dll")] private static extern uint GdipEmfToWmfBits(IntPtr metafile, uint size, byte[]? bits, int mappingMode, uint flags);
    [DllImport("gdi32.dll")] private static extern bool DeleteEnhMetaFile(IntPtr metafile);
    internal static byte[] EncodeMetafile(Bitmap image)
    {
        using var reference = new Bitmap(1, 1);
        using var device = Graphics.FromImage(reference);
        var dc = device.GetHdc();
        try
        {
            using var data = new MemoryStream();
            using var metafile = new Metafile(data, dc, new Rectangle(0, 0, image.Width, image.Height), MetafileFrameUnit.Pixel, EmfType.EmfOnly);
            using (var drawing = Graphics.FromImage(metafile)) drawing.DrawImage(image, new Rectangle(0, 0, image.Width, image.Height));
            var handle = metafile.GetHenhmetafile();
            try
            {
                var count = GdipEmfToWmfBits(handle, 0, null, 8, 0);
                if (count == 0 || count > 16 * 1024 * 1024) throw new InvalidDataException("画像を表示用の形式へ変換できません。");
                var pixels = new byte[count];
                if (GdipEmfToWmfBits(handle, count, pixels, 8, 0) != count) throw new InvalidDataException("画像の表示データが不完全です。");
                return pixels;
            }
            finally { DeleteEnhMetaFile(handle); }
        }
        finally { device.ReleaseHdc(dc); }
    }
    internal static string PictureRtf(InlineImageData image, Size display)
    {
        int width = (int)Math.Round(image.Width * 2540d / 96), height = (int)Math.Round(image.Height * 2540d / 96);
        return $"{{\\pict\\wmetafile8\\picw{width}\\pich{height}\\picwgoal{display.Width * 15}\\pichgoal{display.Height * 15} " + image.MetafileHex + "}";
    }
    internal static string PictureRtf(byte[] metafile, Size pixels)
    {
        int width = (int)Math.Round(pixels.Width * 2540d / 96), height = (int)Math.Round(pixels.Height * 2540d / 96);
        return $"{{\\pict\\wmetafile8\\picw{width}\\pich{height}\\picwgoal{pixels.Width * 15}\\pichgoal{pixels.Height * 15} " + Convert.ToHexString(metafile) + "}";
    }
}
