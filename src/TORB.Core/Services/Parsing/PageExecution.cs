namespace TORB;

internal static class PageExecution
{
    internal static async Task<TextPage> PrepareAsync(TextPage source, PageExecutionOptions options, CancellationToken cancellation)
    {
        if (source.SourceHtml == null || !options.IsCssEnabled && !options.IsScriptEnabled && !source.IsCssEnabled && !source.IsScriptEnabled)
            return source;
        string original = source.OriginalSourceHtml ?? source.SourceHtml;
        string html = options.IsScriptEnabled
            ? source.IsScriptEnabled ? source.SourceHtml : await InlinePageScript.ExecuteAsync(original, source.Url, cancellation).ConfigureAwait(false)
            : original;
        cancellation.ThrowIfCancellationRequested();
        var approvedReferences = source.HttpReferencesApproved ? MixedContentInspector.InspectHtml(source.SourceHtml, source.Url) : [];
        bool canReuseApproval = source.HttpReferencesApproved && !MixedContentInspector.InspectHtml(html, source.Url).Except(approvedReferences, StringComparer.Ordinal).Any();
        return PageParser.Parse(html, source.Url, selector: source.SelectedSelector, allowHttpReferences: canReuseApproval)
            with
        {
            OriginalSourceHtml = original,
            IsCssEnabled = options.IsCssEnabled,
            IsScriptEnabled = options.IsScriptEnabled
        };
    }
    internal static TextPage ApplyReviewed(TextPage approved, TextPage original, PageExecutionOptions options) =>
        PageParser.Parse(approved.SourceHtml!, approved.Url, selector: approved.SelectedSelector, allowHttpReferences: true)
            with
        {
            OriginalSourceHtml = original.OriginalSourceHtml ?? original.SourceHtml,
            IsCssEnabled = options.IsCssEnabled,
            IsScriptEnabled = options.IsScriptEnabled
        };
}
