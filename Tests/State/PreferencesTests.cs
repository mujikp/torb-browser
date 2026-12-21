using TORB;
using System.Text.Json;
internal static class PreferencesTests
{
    private static int passed;
    private static void Check(bool valid, string label)
    { if (!valid) throw new Exception(label); passed++; Console.WriteLine("PASS " + label); }
    internal static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "TORB-preferences-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var domains = new DomainPermissionStore(root);
            var current = new PageResources(new("https://news.yahoo.co.jp/"), domains);
            var css = new Uri("https://s.yimg.jp/css/news.css?private=123");
            Check(!current.Allows(css, "CSS") && current.Files.Single().Address == css, "undecided external CSS is listed before any download");
            Check(!new PageResources(new("https://www.yahoo.co.jp/"), domains).Allows(new("https://s.yimg.jp/app.js"), "JS") &&
                !current.Allows(new("https://news.yahoo.co.jp/self.js"), "JS"), "CSS defaults never grant script access");
            var allow = new Dictionary<string, bool?> { ["s.yimg.jp"] = true };
            current.Apply(allow, false);
            Check(current.Allows(css, "CSS") && !new DomainPermissionStore(root).Rules.Any(), "apply once remains in the current page");
            current.Apply(allow, true);
            var location = Path.Combine(root, "external-domains.json");
            var next = new PageResources(new("https://example.com/"), new DomainPermissionStore(root));
            Check(next.Allows(css, "CSS") && next.Allows(new("https://s.yimg.jp/a/photo.png"), "Image") &&
                next.Allows(new("https://s.yimg.jp/b/movie.mp4"), "Video") && File.ReadAllText(location) == "{\"s.yimg.jp\":true}",
                "saved host applies to new paths on another page after restart and contains no URL or query");
            Check(!next.Allows(new("https://sub.s.yimg.jp/a.css"), "CSS") && !next.Allows(new("https://s.yimg.jp.example.com/"), "CSS") &&
                !next.Allows(new("http://s.yimg.jp/"), "Image") && next.Allows(new("https://s.yimg.jp/script.js"), "JS"),
                "saved grants include scripts but never extend to child hosts, other hosts or HTTP");
            next.Apply(new Dictionary<string, bool?> { ["s.yimg.jp"] = false }, true);
            var blocked = new PageResources(new("https://www.yahoo.co.jp/"), new DomainPermissionStore(root));
            Check(!blocked.Allows(css, "CSS", true), "saved denial overrides a previously allowed CDN");
            blocked.Apply(new Dictionary<string, bool?> { ["s.yimg.jp"] = null }, true);
            Check(blocked.Allows(css, "CSS") && new DomainPermissionStore(root).Rules.Count == 0, "reset removes a saved override");
            File.WriteAllText(location, "broken");
            var broken = new DomainPermissionStore(root);
            try { broken.Save(allow); throw new Exception("damaged permissions overwritten"); }
            catch (InvalidDataException) { Check(broken.LoadFailed && File.ReadAllText(location) == "broken", "damaged permissions are preserved"); }
            string file = Path.Combine(root, "appearance.json");
            File.WriteAllText(file, "{\"Mode\":\"dark\",\"IsBackgroundMuted\":false,\"ShowPageImages\":false,\"ShowPageVideos\":true}");
            var store = new AppearanceStore(root);
            Check(!store.LoadFailed && store.Current.Language == "en" && store.Current.Mode == "dark", "old preferences load with English as the additive default");
            var value = store.Current with { AllowCssStylesheets = true, PreferTransparentBackground = false, PageTransparency = .67, Language = "ja", ReaderFont = "Segoe UI", ReaderSize = 19, IsReaderSizeCustom = true, ReaderColors = new Dictionary<string, string> { ["text"] = "#aabbcc" } };
            store.Save(value); var reopened = new AppearanceStore(root);
            Check(reopened.Current.Language == "ja" && reopened.Current.ReaderSize == 19 && reopened.Current.ReaderColors["text"] == "#aabbcc", "language and reading preferences persist across restart");
            Check(!reopened.Current.PreferTransparentBackground && reopened.Current.PageTransparency == .67, "transparency preference and off switch persist");
            Check(reopened.Current.AllowCssStylesheets, "explicit stylesheet-download permission persists across restart");
            Check(!reopened.Current.IsBackgroundMuted && !reopened.Current.ShowPageImages && reopened.Current.ShowPageVideos, "saving reading preferences preserves existing media choices");
            foreach (var invalid in new[] { value with { PageTransparency = 1.1 }, value with { Language = "invalid" }, value with { ReaderSize = double.NaN }, value with { ReaderSpacing = 100 }, value with { ReaderColors = new Dictionary<string, string> { ["text"] = "url()" } } })
            {
                string before = File.ReadAllText(file);
                try { store.Save(invalid); throw new Exception("invalid preference saved"); }
                catch (InvalidDataException) { Check(File.ReadAllText(file) == before, "invalid preferences do not overwrite the original"); }
            }
            File.WriteAllText(file, "corrupt-original"); var corrupt = new AppearanceStore(root);
            try { corrupt.Save(value); throw new Exception("corrupt original overwritten"); }
            catch (InvalidDataException) { Check(corrupt.LoadFailed && File.ReadAllText(file) == "corrupt-original", "corrupt preferences remain intact"); }
            Check(!Directory.EnumerateFiles(root).Any(path => Path.GetExtension(path) is ".html" or ".mp4"), "preference storage contains no page or video copy");
            Console.WriteLine($"RESULT {passed} preference compatibility checks passed");
        }
        finally { Directory.Delete(root, true); }
    }
}
