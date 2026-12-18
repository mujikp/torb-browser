using Microsoft.Web.WebView2.Core;
namespace TORB.Desktop;
internal sealed class CssViewEnvironment : IAsyncDisposable
{
    private readonly LoopbackDenyProxy deny = new();
    private readonly string directory = Path.Combine(Path.GetTempPath(), "TORB-css-" + Guid.NewGuid().ToString("N"));
    private readonly TaskCompletionSource exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal CoreWebView2Environment? Environment { get; private set; }
    internal async Task InitializeAsync()
    {
        var options = new CoreWebView2EnvironmentOptions
        {
            AllowSingleSignOnUsingOSPrimaryAccount = false,
            AdditionalBrowserArguments = "--proxy-server=http://127.0.0.1:" + deny.Port + " --proxy-bypass-list=<-loopback> --host-resolver-rules=MAP * ~NOTFOUND --disable-background-networking"
        };
        Environment = await CoreWebView2Environment.CreateWithOptionsAsync(null, directory, options);
        Environment.BrowserProcessExited += (_, _) => exited.TrySetResult();
    }
    public async ValueTask DisposeAsync()
    {
        if (Environment != null)
        {
            var stopped = await Task.WhenAny(exited.Task, Task.Delay(TimeSpan.FromSeconds(6)));
            CleanupPending = stopped != exited.Task;
        }
        Environment = null;
        await deny.DisposeAsync();
        string root = Path.GetFullPath(Path.GetTempPath()); string owned = Path.GetFullPath(directory);
        if (!owned.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(owned).StartsWith("TORB-css-", StringComparison.Ordinal)) throw new InvalidDataException("Invalid CSS profile cleanup path.");
        for (int attempt = 0; attempt < 50; attempt++)
        {
            try { if (Directory.Exists(owned)) Directory.Delete(owned, true); CleanupPending = false; return; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { CleanupPending = true; await Task.Delay(100); }
        }
    }
    internal bool CleanupPending { get; private set; }
}
