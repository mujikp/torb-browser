namespace TORB;

internal static class OverlayText
{
    internal static void Draw(Control control, Graphics graphics, Rectangle bounds, TextFormatFlags flags)
    {
        var foreground = control.Enabled ? control.ForeColor : SystemColors.GrayText;
        var outline = foreground.GetBrightness() > .5f ? Color.Black : Color.White;
        foreach (var offset in new[] { new Point(-1, 0), new Point(1, 0), new Point(0, -1), new Point(0, 1) })
        {
            var shifted = bounds; shifted.Offset(offset);
            TextRenderer.DrawText(graphics, control.Text, control.Font, shifted, outline, flags | TextFormatFlags.NoPrefix);
        }
        TextRenderer.DrawText(graphics, control.Text, control.Font, bounds, foreground, flags | TextFormatFlags.NoPrefix);
    }
}
