using TORB.Desktop;
namespace TORB.LayoutVerification;
internal static class ImageNavigationTests
{
    internal static async Task<IReadOnlyList<string>> Run()
    {
        string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TORB-image-navigation-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(folder);
        var checks = new List<string>();
        void Check(bool valid, string label) { if (!valid) throw new Exception(label); checks.Add(label); }
        int Width(NativeBackground background) => ((Microsoft.UI.Xaml.Controls.Image)background.View.Children[1]).Source is Microsoft.UI.Xaml.Media.Imaging.BitmapSource bitmap ? bitmap.PixelWidth : 0;
        try
        {
            WriteImage(System.IO.Path.Combine(folder, "01.png"), 16); WriteImage(System.IO.Path.Combine(folder, "02.png"), 32);
            using (var background = new NativeBackground())
            {
                await background.ApplyAsync(new(SlideshowFolder: folder, HoldSeconds: 3600, FadeSeconds: .1), null);
                Check(Width(background) == 16, "sequential image source opens its first native bitmap");
                await background.PreviousAsync(); Check(Width(background) == 32, "image Previous wraps to the last native bitmap");
                await background.NextAsync(); Check(Width(background) == 16, "image Next returns to the first native bitmap");
            }
            using (var background = new NativeBackground())
            {
                await background.ApplyAsync(new(SlideshowFolder: folder, HoldSeconds: 3600, FadeSeconds: .1, RandomOrder: true), null);
                int first = Width(background); await background.NextAsync(); int second = Width(background);
                await background.PreviousAsync(); Check(Width(background) == first && first != second, "random image Previous follows the actual display history");
                await background.NextAsync(); Check(Width(background) == second, "image Next after Previous restores forward history");
                var next = background.NextAsync(); var previous = background.PreviousAsync(); await Task.WhenAll(next, previous);
                Check(Width(background) == second, "rapid image Previous cancels a pending Next without a stale overwrite");
            }
            return checks;
        }
        finally { System.IO.File.Delete(System.IO.Path.Combine(folder, "01.png")); System.IO.File.Delete(System.IO.Path.Combine(folder, "02.png")); System.IO.Directory.Delete(folder, false); }
    }
    private static void WriteImage(string file, int width)
    {
        var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(width, 1, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, new byte[width * 4], width * 4);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var output = System.IO.File.Create(file); encoder.Save(output);
    }
}
