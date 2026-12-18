using System.Drawing;

namespace TORB;

public record SiteTypography(string FontFamily, decimal FontSize, decimal LetterSpacing, decimal LineHeight, Color Color, Color Background, bool Underline);
