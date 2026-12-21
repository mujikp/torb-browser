using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using System.Text;
using System.Text.Json;
using Windows.Storage.Streams;
namespace TORB.Desktop;

// A separate, short-lived browser document receives only captured bytes. It never handles user input.
internal sealed class BrowserScriptRunner(DispatcherQueue dispatcher)
{
    internal Task<(string Html, int Errors)> RunAsync(string url, string html, IReadOnlyDictionary<string, CapturedScript> scripts,
        PageResources resources, CancellationToken token)
    {
        var result = new TaskCompletionSource<(string, int)>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!dispatcher.TryEnqueue(async () =>
        {
            try { result.TrySetResult(await CaptureAsync(url, html, scripts, resources, token)); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { result.TrySetCanceled(token); }
            catch (Exception error) { result.TrySetException(new InvalidDataException("script.snapshot", error)); }
        })) result.TrySetCanceled(token);
        return result.Task;
    }

    private static async Task<(string, int)> CaptureAsync(string url, string html, IReadOnlyDictionary<string, CapturedScript> scripts,
        PageResources resources, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await using var environment = new CssViewEnvironment();
        var view = new WebView2 { IsHitTestVisible = false };
        var host = new Window { Content = view };
        var streams = new List<IRandomAccessStream>();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            await environment.InitializeAsync();
            var browser = environment.Environment!;
            var options = browser.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled = true;
            await view.EnsureCoreWebView2Async(browser, options);
            var core = view.CoreWebView2;
            if (!core.Profile.IsInPrivateModeEnabled) throw new InvalidDataException("script.private");
            await SecureAsync(core);
            bool started = false;
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            core.NavigationStarting += (_, args) =>
            {
                if (started || args.Uri != url) args.Cancel = true;
                else started = true;
            };
            core.NavigationCompleted += (_, args) =>
            {
                if (args.IsSuccess) loaded.TrySetResult();
                else if (args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                    loaded.TrySetException(new InvalidDataException("script.navigation." + args.WebErrorStatus));
            };
            core.ProcessFailed += (_, _) => loaded.TrySetException(new InvalidDataException("script.process"));
            var served = new HashSet<string>();
            var failed = new HashSet<string>();
            int errors = 0;
            var exceptions = core.GetDevToolsProtocolEventReceiver("Runtime.exceptionThrown");
            exceptions.DevToolsProtocolEventReceived += (_, args) =>
            {
                errors++;
                using var report = JsonDocument.Parse(args.ParameterObjectAsJson);
                var detail = report.RootElement.GetProperty("exceptionDetails");
                if (detail.TryGetProperty("url", out var source)) failed.Add(source.GetString() ?? "");
            };
            await core.CallDevToolsProtocolMethodAsync("Runtime.enable", "{}");
            var dependencies = scripts.Keys.Where(path => !path.StartsWith("https://torb.invalid/", StringComparison.Ordinal));
            string headers = "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n" +
                "Content-Security-Policy: default-src 'none'; connect-src 'none'; script-src 'self' " + string.Join(" ", dependencies) + "; worker-src 'none'; style-src 'unsafe-inline'; " +
                "frame-src 'none'; object-src 'none'; base-uri 'none'; form-action 'none'; manifest-src 'none'\r\n";
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, args) =>
            {
                string path = args.Request.Uri;
                bool document = args.ResourceContext == CoreWebView2WebResourceContext.Document && path == url;
                bool script = args.ResourceContext == CoreWebView2WebResourceContext.Script && scripts.ContainsKey(path);
                if (args.Request.Method != "GET" || !(document || script) || !served.Add(path))
                {
                    args.Response = browser.CreateWebResourceResponse(null, 403, "Forbidden", headers);
                    return;
                }
                var stream = new MemoryStream(Encoding.UTF8.GetBytes(document ? html : scripts[path].Code), false).AsRandomAccessStream();
                streams.Add(stream);
                args.Response = browser.CreateWebResourceResponse(stream, 200, "OK", headers + "Content-Type: " +
                    (document ? "text/html" : "text/javascript") + "; charset=utf-8\r\n");
            };
            await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", """{"width":1366,"height":768,"deviceScaleFactor":1,"mobile":false}""");
            core.Navigate(url);
            await loaded.Task.WaitAsync(deadline.Token);
            var serialized = await core.ExecuteScriptAsync("document.documentElement.outerHTML").AsTask().WaitAsync(deadline.Token);
            var snapshot = JsonSerializer.Deserialize<string>(serialized) ?? throw new InvalidDataException("script.dom");
            foreach (var (path, source) in scripts)
            {
                if (!served.Contains(path)) errors++;
                if (source.Address != null) resources.RecordScript(source.Address, !served.Contains(path) ? "Not run" :
                    failed.Contains(path) ? "Execution failed" : "Executed");
            }
            return (snapshot, errors);
        }
        finally
        {
            view.Close();
            host.Close();
            foreach (var stream in streams) stream.Dispose();
        }
    }

    private static async Task SecureAsync(CoreWebView2 core)
    {
        core.IsMuted = true;
        var settings = core.Settings;
        settings.IsWebMessageEnabled = false;
        settings.AreHostObjectsAllowed = false;
        settings.AreDevToolsEnabled = false;
        settings.AreDefaultScriptDialogsEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        core.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
        core.DownloadStarting += (_, args) => args.Cancel = true;
        core.NewWindowRequested += (_, args) => args.Handled = true;
        core.FrameNavigationStarting += (_, args) => args.Cancel = true;
        core.LaunchingExternalUriScheme += (_, args) => args.Cancel = true;
        await core.AddScriptToExecuteOnDocumentCreatedAsync("""
            (() => {
                const lock = (obj, name, value) => Object.defineProperty(obj, name, {value, configurable:false, writable:false});
                Object.defineProperty(Document.prototype, 'cookie', {get(){return ''},set(){},configurable:false});
                for(const key of ['RTCPeerConnection','webkitRTCPeerConnection','WebTransport','Worker','SharedWorker','open','showOpenFilePicker','showSaveFilePicker','showDirectoryPicker','cookieStore','Notification'])
                    lock(globalThis, key, undefined);
                lock(Navigator.prototype, 'sendBeacon', () => false);
            })()
            """);
    }
}
