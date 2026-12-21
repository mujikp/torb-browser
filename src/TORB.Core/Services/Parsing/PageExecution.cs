namespace TORB;

internal static class PageExecution
{
    internal static async Task<TextPage> PrepareAsync(TextPage source, PageExecutionOptions options, CancellationToken cancellation, PageResources? resources = null, TorWebClient? transport = null, bool refreshScripts = false)
    {
        if (source.SourceHtml == null || !options.IsCssEnabled && !options.IsScriptEnabled && !source.IsCssEnabled && !source.IsScriptEnabled)
            return source;
        string original = source.OriginalSourceHtml ?? source.SourceHtml;
        (string html, int errors) = options.IsScriptEnabled
            ? source.IsScriptEnabled && !refreshScripts ? (source.SourceHtml, source.ScriptErrors) : await ExecuteScriptAsync(original, source.Url, cancellation, resources, transport).ConfigureAwait(false)
            : (original, 0);
        cancellation.ThrowIfCancellationRequested();
        var approvedReferences = source.HttpReferencesApproved ? MixedContentInspector.InspectHtml(source.SourceHtml, source.Url) : [];
        bool canReuseApproval = source.HttpReferencesApproved && !MixedContentInspector.InspectHtml(html, source.Url).Except(approvedReferences, StringComparer.Ordinal).Any();
        TextPage parsed;
        try { parsed = ParsePage(html, source.Url, source.SelectedSelector, canReuseApproval); }
        catch (HttpReferenceReviewRequiredException review)
        {
            review.ScriptErrors = errors;
            throw;
        }
        return parsed with
        {
            OriginalSourceHtml = original,
            ScriptErrors = errors,
            IsCssEnabled = options.IsCssEnabled,
            IsScriptEnabled = options.IsScriptEnabled
        };
    }
    internal static TextPage ApplyReviewed(TextPage approved, TextPage original, PageExecutionOptions options) =>
        ParsePage(approved.SourceHtml!, approved.Url, approved.SelectedSelector, true)
            with
        {
            ScriptErrors = approved.ScriptErrors,
            OriginalSourceHtml = original.OriginalSourceHtml ?? original.SourceHtml,
            IsCssEnabled = options.IsCssEnabled,
            IsScriptEnabled = options.IsScriptEnabled
        };
    private static async Task<(string Html, int Errors)> ExecuteScriptAsync(string html, string address, CancellationToken token, PageResources? resources, TorWebClient? transport)
    {
        try { return await InlinePageScript.ExecuteAsync(html, address, token, resources, transport).ConfigureAwait(false); }
        catch (Exception error) when (error is InvalidDataException or IOException or ArgumentException or NotSupportedException)
        { throw new PagePreparationException("script.execute", error); }
    }
    private static TextPage ParsePage(string html, string address, string? selector, bool canAllowHttp)
    {
        try { return PageParser.Parse(html, address, selector: selector, allowHttpReferences: canAllowHttp); }
        catch (HttpReferenceReviewRequiredException) { throw; }
        catch (Exception error) when (error is InvalidDataException or IOException or ArgumentException or NotSupportedException)
        { throw new PagePreparationException("page.parse", error); }
    }
}
