using System.Drawing;

namespace TORB;

public record RtfPage(string Rtf, string PlainText, IReadOnlyList<LinkRange> Links, IReadOnlyList<PageMediaRegion>? Media = null);
