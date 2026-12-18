using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
namespace TORB.Desktop;
internal static class Program
{
    [STAThread] static void Main()
    {
        using var instance = new SingleInstance();
        if (!instance.IsFirst) { instance.ActivateExisting(); return; }
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(initialization =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new DesktopApplication(instance);
        });
    }
}
