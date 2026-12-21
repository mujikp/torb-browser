using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Documents;
using TORB.Desktop;
namespace TORB.LayoutVerification;
public sealed partial class App : Application
{
    private Window? lifetimeWindow;
    private readonly List<string> checks = [];
    public App() => InitializeComponent();
    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        lifetimeWindow = new Window();
        try
        {
            if (Environment.GetCommandLineArgs().Contains("--yahoo-pane"))
            {
                Write(new { passed = true, pane = await BrowserWindowTests.RunYahooPaneAsync(), restoredDefaults = true });
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--yahoo-layout"))
            {
                var report = await YahooLayoutTests.Run();
                if (!report.Passed) Environment.ExitCode = 1;
                Write(new { passed = report.Passed, restoredDefaults = true, layout = report.Layout, error = string.Join(", ", report.Errors) });
                return;
            }
            using var network = new PageNetworkProbe();
            using var transport = new TorWebClient((int?)null);
            var page = new TextPage("https://example.com/", "Layout", [new("before\n"), new("", Media: new("http://example.invalid/blocked.png", PageMediaKind.Image, "image")), new("between\n"), new("", Media: new("http://example.invalid/blocked.mp4", PageMediaKind.Video, "video")), new("after\n")]);
            await using var document = new ReaderDocument(page, transport, new(), _ => Task.CompletedTask);
            var paragraph = (Paragraph)document.View.Blocks[0];
            double Measure()
            {
                document.View.InvalidateMeasure(); document.View.Measure(new(800, double.PositiveInfinity));
                document.View.Arrange(new(0, 0, 800, document.View.DesiredSize.Height));
                return document.View.DesiredSize.Height;
            }
            void Check(bool valid, string label) { if (!valid) throw new Exception(label); checks.Add(label); }
            double baseline = Measure();
            var measurements = new List<object>();
            Check(paragraph.Inlines.All(item => item is not InlineUIContainer), "initial media OFF has no inline object");
            foreach (var flags in new[] { (true, false), (false, true), (true, true) })
            {
                document.SetMedia(flags.Item1, flags.Item2);
                int expected = (flags.Item1 ? 1 : 0) + (flags.Item2 ? 1 : 0);
                var attached = paragraph.Inlines.OfType<InlineUIContainer>().ToArray();
                Check(attached.Length == expected, "enabled media attaches exactly its own native inline object");
                foreach (var container in attached) ((FrameworkElement)container.Child).MinHeight = 480;
                double withMedia = Measure();
                Check(withMedia > baseline + 300, "native media contributes actual text-layout height");
                document.SetMedia(false, false);
                Check(!paragraph.Inlines.OfType<InlineUIContainer>().Any(), "OFF detaches native media objects from the actual document");
                double after = Measure();
                measurements.Add(new { images = flags.Item1, videos = flags.Item2, baseline, withMedia, after });
                Check(Math.Abs(after - baseline) < 2, "native text layout returns to its original height after OFF");
            }
            checks.AddRange(await ImageNavigationTests.Run());
            Check(network.Requests.IsEmpty, "layout verification sends no external request");
            checks.AddRange(await BrowserWindowTests.Run());
            checks.AddRange(await CssRenderingTests.Run());
            Write(new { passed = true, baseline, measurements, checks });
        }
        catch (Exception error) { Environment.ExitCode = 1; Write(new { passed = false, error = error.ToString(), checks }); }
        finally { lifetimeWindow.Close(); Exit(); }
    }
    private static void Write(object report) => System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), Environment.GetCommandLineArgs().Contains("--yahoo-pane") ? "TORB-yahoo-pane.json" : Environment.GetCommandLineArgs().Contains("--yahoo-layout") ? "TORB-yahoo-layout.json" : "TORB-layout-verification.json"), System.Text.Json.JsonSerializer.Serialize(report, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
}
