using System.Drawing;

namespace TORB;

internal static class GlyphCompositor
{
    internal static (int[] Glyphs, int[] Shadow) Compose(int[] darkPixels, int[] lightPixels, Size size, double shadowOpacity)
    {
        var glyphPixels = new int[darkPixels.Length];
        var shadowPixels = new int[darkPixels.Length];
        for (int i = 0; i < darkPixels.Length; i++)
        {
            int dark = darkPixels[i], light = lightPixels[i];
            if ((dark & 0x00ffffff) == 0 && (light & 0x00ffffff) == 0x00ffffff)
                continue;
            int Difference(int shift) => Math.Clamp(((light >> shift) & 255) - ((dark >> shift) & 255), 0, 255);
            int alpha = 255 - (Difference(0) + Difference(8) + Difference(16)) / 3;
            if (alpha <= 2)
                continue;
            int Channel(int shift) => Math.Min(255, ((dark >> shift) & 255) * 255 / alpha);
            int red = Channel(16), green = Channel(8), blue = Channel(0);
            // Store premultiplied alpha once, rather than converting the full text layer on every video frame.
            glyphPixels[i] = (alpha << 24) | (red * alpha / 255 << 16) | (green * alpha / 255 << 8) | blue * alpha / 255;
            int shadowAlpha = (int)(alpha * Math.Clamp(shadowOpacity, 0, 1));
            int shadowColor = red * 299 + green * 587 + blue * 114 > 128000 ? 0 : (shadowAlpha << 16) | (shadowAlpha << 8) | shadowAlpha;
            int x = i % size.Width, y = i / size.Width;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int adjacentX = x + dx, adjacentY = y + dy;
                if (adjacentX < 0 || adjacentX >= size.Width || adjacentY < 0 || adjacentY >= size.Height)
                    continue;
                int at = adjacentY * size.Width + adjacentX;
                if ((uint)shadowPixels[at] >> 24 < shadowAlpha)
                    shadowPixels[at] = (shadowAlpha << 24) | shadowColor;
            }
        }
        return (glyphPixels, shadowPixels);
    }
}
