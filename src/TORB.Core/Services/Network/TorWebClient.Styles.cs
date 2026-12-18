namespace TORB;
public sealed partial class TorWebClient
{
    internal async Task<string> GetStylesheetAsync(Uri address, CancellationToken cancellation)
    {
        var fetched = await OpenResponseAsync(address, "text/css", cancellation).ConfigureAwait(false);
        using var response = fetched.Response;
        if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "text/css", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("css.content_type");
        using var bytes = new MemoryStream(); await CopyMediaAsync(response, bytes, CssStylePolicy.MAX_CSS_BYTES, cancellation).ConfigureAwait(false);
        var encoding = System.Text.Encoding.UTF8;
        if (response.Content.Headers.ContentType?.CharSet is { } charset)
            try { encoding = System.Text.Encoding.GetEncoding(charset.Trim('"')); }
            catch (ArgumentException) { throw new InvalidDataException("css.charset"); }
        return encoding.GetString(bytes.ToArray());
    }
}
