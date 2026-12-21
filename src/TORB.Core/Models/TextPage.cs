using System.Drawing;

namespace TORB;

public record TextPage(string Url, string Title, IReadOnlyList<TextSpan> Spans, Color? Background = null, SiteTypography? BodyStyle = null, int BlockedHttpResources = 0, string? SourceHtml = null, string? SelectedSelector = null, string? SectionNotice = null, bool HttpReferencesApproved = false, string? SiteName = null, string? SelectedLabel = null, bool IsCssEnabled = false, bool IsScriptEnabled = false, string? OriginalSourceHtml = null, int ScriptErrors = 0);
