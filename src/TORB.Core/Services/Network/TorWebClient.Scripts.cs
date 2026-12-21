using System.Security.Cryptography;
using System.Text;
namespace TORB;

public sealed partial class TorWebClient
{
    internal async Task<byte[]> GetScriptAsync(Uri address, PageResources resources, CancellationToken token)
    {
        var fetched = await OpenResponseAsync(address, "text/javascript, application/javascript", token,
            target => resources.Allows(target, "JS")).ConfigureAwait(false);
        using var response = fetched.Response;
        if (response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() is not
            ("application/javascript" or "text/javascript" or "application/x-javascript" or "application/ecmascript" or "text/ecmascript"))
            throw new InvalidDataException("script.content_type");
        using var buffer = new MemoryStream();
        await CopyMediaAsync(response, buffer, 4 * 1024 * 1024, token).ConfigureAwait(false);
        return buffer.ToArray();
    }

    internal static string DecodeScript(byte[] content, string? integrity)
    {
        if (!string.IsNullOrWhiteSpace(integrity))
        {
            var entries = integrity.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            string[] priorities = ["sha512-", "sha384-", "sha256-"];
            var algorithm = priorities.FirstOrDefault(prefix => entries.Any(item => item.StartsWith(prefix, StringComparison.Ordinal)));
            byte[] digest = algorithm switch
            {
                "sha512-" => SHA512.HashData(content),
                "sha384-" => SHA384.HashData(content),
                "sha256-" => SHA256.HashData(content),
                _ => throw new InvalidDataException("script.integrity")
            };
            if (!entries.Contains(algorithm + Convert.ToBase64String(digest))) throw new InvalidDataException("script.integrity");
        }
        return new UTF8Encoding(false, true).GetString(content);
    }
}
