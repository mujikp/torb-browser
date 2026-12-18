using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
namespace TORB.Desktop;
internal sealed partial class CssDocumentView : IAsyncDisposable
{
    internal WebView2 View { get; } = new() { DefaultBackgroundColor = Microsoft.UI.Colors.White, Visibility = Visibility.Collapsed };
    internal OperationChannel Rendering { get; } = new();
    private readonly CssViewEnvironment environment = new();
    private readonly Func<string, Task> navigate;
    private readonly Func<Task> reload;
    private readonly Func<PageMediaReference, CancellationToken, Task> play;
    private CssPageSession? session;
    private readonly List<Task> retired = [];
    private Task? initialization;
    private TaskCompletionSource? loaded;
    private ulong navigationId;
    private bool isDisposed;
    internal bool IsCleanupPending => environment.CleanupPending;
    internal string? Warning { get; private set; }
    internal event Action? Changed;
    internal CssDocumentView(Func<string, Task> navigate, Func<Task> reload, Func<PageMediaReference, CancellationToken, Task> play)
    {
        this.navigate = navigate; this.reload = reload; this.play = play;
        Rendering.Changed += () => View.DispatcherQueue.TryEnqueue(() => Changed?.Invoke());
    }
    private async Task InitializeAsync()
    {
        await environment.InitializeAsync();
        if (isDisposed) return;
        var options = environment.Environment!.CreateCoreWebView2ControllerOptions(); options.IsInPrivateModeEnabled = true;
        await View.EnsureCoreWebView2Async(environment.Environment, options);
        var core = View.CoreWebView2;
        if (!core.Profile.IsInPrivateModeEnabled) throw new InvalidOperationException("css.private_mode.unavailable");
        var settings = core.Settings;
        settings.IsScriptEnabled = false; settings.IsWebMessageEnabled = false; settings.AreHostObjectsAllowed = false;
        settings.IsGeneralAutofillEnabled = false; settings.IsPasswordAutosaveEnabled = false;
        settings.AreDevToolsEnabled = false; settings.AreDefaultScriptDialogsEnabled = false; settings.AreDefaultContextMenusEnabled = false;
        settings.IsStatusBarEnabled = false; settings.IsBuiltInErrorPageEnabled = false;
        core.CookieManager.DeleteAllCookies();
        core.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
        core.DownloadStarting += (_, args) => args.Cancel = true;
        core.NewWindowRequested += async (_, args) => { args.Handled = true; await RouteAsync(args.Uri); };
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += async (_, args) => await ServeAsync(args);
        core.NavigationStarting += OnNavigation;
        core.NavigationCompleted += (_, args) =>
        {
            if (args.NavigationId != navigationId) return;
            if (args.IsSuccess) loaded?.TrySetResult(); else loaded?.TrySetException(new InvalidDataException("css.navigation." + args.WebErrorStatus));
        };
        core.ProcessFailed += (_, args) => { loaded?.TrySetException(new InvalidOperationException("css.process." + args.ProcessFailedKind)); Warning = "css.process." + args.ProcessFailedKind; Changed?.Invoke(); };
    }
    private async void OnNavigation(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
    {
        if (args.Uri == "about:blank") return;
        if (session != null && args.Uri == session.Url && session.IsHostNavigationPending)
        { session.IsHostNavigationPending = false; navigationId = args.NavigationId; return; }
        if (session != null && args.Uri.StartsWith(session.Url + "#", StringComparison.Ordinal)) return;
        args.Cancel = true;
        await RouteAsync(args.Uri);
    }
    private async Task RouteAsync(string uri)
    {
        var owned = session;
        if (isDisposed || owned == null) return;
        if (owned.Snapshot is { } snapshot && uri.StartsWith(owned.Url + "/video/", StringComparison.Ordinal) && int.TryParse(uri[(owned.Url.Length + 7)..], out int index) && index >= 0 && index < snapshot.Videos.Count)
        { await play(snapshot.Videos[index], owned.Token); return; }
        if (uri == owned.Url) await reload();
        else if (uri.StartsWith("https:", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("http:", StringComparison.OrdinalIgnoreCase)) await navigate(uri);
    }
    internal async Task ShowAsync(TextPage page, TorWebClient transport, AppearanceSettings appearance)
    {
        if (isDisposed) return;
        Clear(); Warning = null;
        var owned = session = new(transport);
        using var operation = Rendering.Begin(TimeSpan.FromSeconds(90), owned.Token);
        try
        {
            View.Visibility = Visibility.Visible;
            await operation.RunAsync(async _ => { await (initialization ??= InitializeAsync()); return true; });
            var sheets = await GetStylesheetsAsync(page, transport, appearance, operation);
            owned.Snapshot = await operation.RunAsync(token => Task.Run(() => CssPageBuilder.Build(page, appearance, sheets, owned.Url), token));
            operation.Token.ThrowIfCancellationRequested();
            if (owned != session || isDisposed) return;
            var completion = loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
            owned.IsHostNavigationPending = true; View.CoreWebView2.Navigate(owned.Url);
            await operation.RunAsync(async _ => { await completion.Task; return true; });
            operation.Finish(OperationPhase.Done);
        }
        catch (OperationCanceledException) { operation.Finish(OperationPhase.Stopped); }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException)
        { operation.Finish(OperationPhase.Error, "css.render." + error.GetType().Name); }
        if (owned == session) Changed?.Invoke();
    }
    private async Task<IReadOnlyList<string>> GetStylesheetsAsync(TextPage page, TorWebClient transport, AppearanceSettings appearance, OperationLease operation)
    {
        var sheets = new List<string>(); int total = 0;
        var references = CssPageBuilder.GetStylesheets(page);
        if (!appearance.AllowCssStylesheets && references.Count > 0) Warning = "css.inline_only";
        if (!appearance.AllowCssStylesheets) return sheets;
        foreach (var address in references)
        {
            string stylesheet = "";
            try { stylesheet = await operation.RunAsync(token => transport.GetStylesheetAsync(address, token)); }
            catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException) { Warning = "css.stylesheet.unavailable"; }
            total += stylesheet.Length;
            if (total > CssStylePolicy.MAX_CSS_BYTES * 2) throw new InvalidDataException("css.total.limit");
            sheets.Add(stylesheet);
        }
        return sheets;
    }
    internal void Clear()
    {
        Rendering.Stop(); loaded?.TrySetCanceled(); loaded = null;
        var previous = session; session = null;
        if (View.CoreWebView2 != null) { View.CoreWebView2.Stop(); View.CoreWebView2.Navigate("about:blank"); }
        View.Visibility = Visibility.Collapsed;
        retired.RemoveAll(task => task.IsCompletedSuccessfully);
        if (previous != null) retired.Add(previous.DisposeAsync().AsTask());
    }
    internal Task<string> InspectAsync(string script) => View.CoreWebView2.ExecuteScriptAsync(script).AsTask();
    internal void Stop() { Rendering.Stop(); View.CoreWebView2?.Stop(); session?.Stop(); }
    public async ValueTask DisposeAsync()
    {
        if (isDisposed) return; isDisposed = true; Clear();
        if (initialization != null)
        {
            try { await initialization; }
            catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.COMException) { Warning = "css.close." + error.GetType().Name; }
        }
        if (View.CoreWebView2 != null) await View.CoreWebView2.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.AllProfile);
        View.Close(); await Task.WhenAll(retired); await environment.DisposeAsync();
    }
}
