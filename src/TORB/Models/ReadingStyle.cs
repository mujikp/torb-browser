using System.Drawing;

namespace TORB;

public sealed class ReadingStyle
{
    public string? FontFamily
    {
        get; set;
    }
    public decimal? FontSize
    {
        get; set;
    }
    public decimal? LetterSpacing
    {
        get; set;
    }
    public decimal? LineHeight
    {
        get; set;
    }
    public Color? TextColor
    {
        get; set;
    }
    public Color? Background
    {
        get; set;
    }
    public Color? StrongColor
    {
        get; set;
    }
    public Color? LinkColor
    {
        get; set;
    }
    public Color?[] HeadingColors { get; } = new Color?[6];
}
