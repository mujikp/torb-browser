namespace TORB;

internal static class YahooScriptDependency
{
    // Resolve only a static version declared by the captured loader. No runtime-generated request or query is forwarded.
    internal static async Task<int> AddAsync(IEnumerable<CapturedScript> files, Dictionary<string, CapturedScript> supplied,
        PageResources resources, TorWebClient transport, CancellationToken cancellation)
    {
        int errors = 0;
        foreach (var capturedFile in files)
        {
            if (capturedFile.Address is not { } address || address.IdnHost != "s.yimg.jp" ||
                address.AbsolutePath != "/images/ds/managed/1/managed-ual.min.js") continue;
            const string pattern = @"const ([A-Za-z_$][A-Za-z0-9_$]*)=""([0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3})""";
            var versions = System.Text.RegularExpressions.Regex.Matches(capturedFile.Code, pattern,
                System.Text.RegularExpressions.RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(100));
            foreach (System.Text.RegularExpressions.Match version in versions)
            {
                const string prefix = "https://s.yimg.jp/images/ds/yas/tmual-";
                if (!capturedFile.Code.Contains(prefix + "${" + version.Groups[1].Value + "}.min.js", StringComparison.Ordinal)) continue;
                var child = new Uri(prefix + version.Groups[2].Value + ".min.js");
                if (!supplied.ContainsKey(child.AbsoluteUri) && resources.Allows(child, "JS"))
                {
                    try
                    {
                        var bytes = await transport.GetScriptAsync(child, resources, cancellation).ConfigureAwait(false);
                        supplied.Add(child.AbsoluteUri, new(TorWebClient.DecodeScript(bytes, null), child));
                    }
                    catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or ArgumentException)
                    { resources.RecordScript(child, "Load failed"); errors++; }
                }
                break;
            }
        }
        return errors;
    }
}
