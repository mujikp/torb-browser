using System.Drawing;

namespace TORB;

public record TextSpan(string Text, int Heading = 0, bool Bold = false, bool Italic = false, string? Link = null, SiteTypography? Site = null, bool Emphasis = false, PageMediaReference? Media = null);
