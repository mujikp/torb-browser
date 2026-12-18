using Microsoft.UI.Xaml;
namespace TORB.Desktop;
public sealed partial class DesktopApplication : Application
{
    private readonly SingleInstance instance;
    private BrowserWindow? window;
    internal DesktopApplication(SingleInstance instance)
    {
        this.instance = instance;
        UnhandledException += (_, args) => StartupFailureReport.Write(args.Exception);
        InitializeComponent();
    }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        window = new BrowserWindow(new BrowserRuntime());
        window.Activate();
        _ = instance.ListenAsync(() => window.DispatcherQueue.TryEnqueue(window.BringForward));
    }
}
