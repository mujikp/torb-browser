namespace TORB;

internal sealed class BrowserTab
{
    internal List<string> History { get; } = [];
    internal int HistoryIndex { get; set; } = -1;
    internal PageResources? Resources { get; set; }
    internal TextPage? Prepared { get; set; }
    internal TextPage? Page { get; set; }
    internal PageExecutionOptions? BeforePermission { get; set; }
    internal PageExecutionOptions Options { get; set; } = new(false, false);
    internal double ScrollOffset { get; set; }
    internal float Zoom { get; set; } = 1;
}
