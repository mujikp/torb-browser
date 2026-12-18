global using System.IO;
global using System.Net.Http;
internal static class Program
{
    [STAThread] private static int Main(string[] args)
    {
        try { RunAsync(args).GetAwaiter().GetResult(); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    private static async Task RunAsync(string[] args)
    {
        if (args.Length > 1 && args[0] == "--native-media") { await NativeMediaTests.Run(args[1]); return; }
        if (args.Contains("--real-tor-runtime")) { await RealTorRuntimeTests.Run(); return; }
        if (args.Contains("--operation-state")) { await OperationStateTests.Run(); return; }
        if (args.Contains("--browser-runtime")) { await BrowserRuntimeTests.Run(); return; }
        if (args.Contains("--playback-state")) { await PlaybackStateTests.Run(); return; }
        if (args.Contains("--preferences")) { PreferencesTests.Run(); return; }
        if (args.Contains("--css-transport")) { await CssTransportTests.Run(); return; }
        if (args.Contains("--page-execution")) { await PageExecutionTests.Run(); return; }
        await OperationStateTests.Run(); await BrowserRuntimeTests.Run(); await PlaybackStateTests.Run();
        PreferencesTests.Run(); await PageExecutionTests.Run(); await CssTransportTests.Run();
    }
}
