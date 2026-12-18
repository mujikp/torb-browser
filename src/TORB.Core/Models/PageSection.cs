using System.Drawing;

namespace TORB;

public sealed record PageSection(string Label, string Selector, int Depth, int SourceStart);
