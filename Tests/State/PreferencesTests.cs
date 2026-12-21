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
