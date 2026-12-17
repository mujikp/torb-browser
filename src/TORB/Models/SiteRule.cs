using System.Drawing;

namespace TORB;

public sealed record SiteRule(string Domain, string Selector, string? SiteName = null, string? TargetLabel = null);
