using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
namespace TORB.Desktop;
internal sealed partial class CssDocumentView : IAsyncDisposable
{
    internal WebView2 View { get; } = new() { DefaultBackgroundColor = Microsoft.UI.Colors.Transparent, Visibility = Visibility.Collapsed };
    internal OperationChannel Rendering { get; } = new();
    private readonly CssViewEnvironment environment = new();
    // Switching back to a retained page must not download its styles again. Reload creates a new TextPage.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextPage, CachedStyles> styles = new();
    private sealed record CachedStyles(TorWebClient Transport, bool AllowOtherHosts, List<(string Css, string? Media)> Sheets, Uri[] Sources, PageResources? Resources, (long, long) Version);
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
    internal Uri[] StylesheetSources { get; private set; } = [];
    internal string? Warning { get; private set; }
    internal event Action? Changed;
    internal CssDocumentView(Func<string, Task> navigate, Func<Task> reload, Func<PageMediaReference, CancellationToken, Task> play)
    {
        // WinUI builds with an opaque visual bridge look up this local brush during controller creation.
        View.Resources["BrushForThemeBackgroundColor"] = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        this.navigate = navigate; this.reload = reload; this.play = play;
        Rendering.Changed += () => View.DispatcherQueue.TryEnqueue(() => Changed?.Invoke());
    }
    private async Task InitializeAsync()
    {
        await environment.InitializeAsync();
        if (isDisposed) return;
        var options = environment.Environment!.CreateCoreWebView2ControllerOptions(); options.IsInPrivateModeEnabled = true;
        await View.EnsureCoreWebView2Async(environment.Environment, options);
        var core = View.CoreWebView2 ?? throw new InvalidOperationException("css.controller.unavailable");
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
        if (uri.StartsWith(owned.Url + "/search?", StringComparison.Ordinal))
        {
            var destination = YahooSearch.Resolve(owned.Snapshot?.SearchEndpoint, owned.Url, uri);
            if (destination != null) await navigate(destination);
            return;
        }
        if (uri == owned.Url) await reload();
        else if (uri.StartsWith("https:", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("http:", StringComparison.OrdinalIgnoreCase)) await navigate(uri);
    }
    internal async Task ShowAsync(TextPage page, TorWebClient transport, AppearanceSettings appearance, double offset = 0, PageResources? resources = null)
    {
        if (isDisposed) return;
        Clear(); Warning = null; StylesheetSources = [];
        var owned = session = new(transport, resources);
        using var operation = Rendering.Begin(TimeSpan.FromSeconds(90), owned.Token);
        try
        {
            View.Opacity = 0;
            View.Visibility = Visibility.Visible;
            await operation.RunAsync(async _ => { await (initialization ??= InitializeAsync()); return true; });
            var permissions = resources?.Version ?? default;
            if (!styles.TryGetValue(page, out var cached) || cached.Resources != resources || cached.Version != permissions || cached.Transport != transport || cached.AllowOtherHosts != appearance.AllowCssStylesheets)
            {
                var loader = new StylesheetLoader(new Uri(page.Url), appearance.AllowCssStylesheets, transport, resources);
                var sheets = await operation.RunAsync(token => Task.Run(() => loader.LoadAsync(page, token), token));
                if (owned != session || isDisposed) return;
                Warning = loader.Warning;
                cached = new(transport, appearance.AllowCssStylesheets, sheets, loader.Sources.ToArray(), resources, permissions);
                if (Warning == null) styles.AddOrUpdate(page, cached);
            }
            StylesheetSources = cached.Sources;
            owned.Snapshot = await operation.RunAsync(token => Task.Run(() => CssPageBuilder.Build(page, appearance, cached.Sheets, owned.Url, resources), token));
            operation.Token.ThrowIfCancellationRequested();
            if (owned != session || isDisposed) return;
            var completion = loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
            owned.IsHostNavigationPending = true; View.CoreWebView2.Navigate(owned.Url);
            await operation.RunAsync(async _ => { await completion.Task; return true; });
            if (offset > 0 && owned == session)
                await operation.RunAsync(_ => InspectAsync(FormattableString.Invariant($"window.scrollTo(0,{offset})")));
            if (owned != session || isDisposed) return;
            View.Opacity = 1;
            operation.Finish(OperationPhase.Done);
        }
        catch (OperationCanceledException) { operation.Finish(OperationPhase.Stopped); }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException)
        { operation.Finish(OperationPhase.Error, "css.render." + error.GetType().Name); }
        if (owned == session) Changed?.Invoke();
    }
    internal void Clear()
    {
        Rendering.Stop(); loaded?.TrySetCanceled(); loaded = null;
        var previous = session; session = null;
        if (previous != null && View.CoreWebView2 != null) { View.CoreWebView2.Stop(); View.CoreWebView2.Navigate("about:blank"); }
        View.Visibility = Visibility.Collapsed;
        retired.RemoveAll(task => task.IsCompletedSuccessfully);
        if (previous != null) retired.Add(previous.DisposeAsync().AsTask());
    }
    internal async Task<double?> ReadScrollAsync()
    {
        if (session == null || Rendering.Snapshot.Phase != OperationPhase.Done) return null;
        try
        {
            var value = await InspectAsync("window.scrollY").WaitAsync(TimeSpan.FromSeconds(1));
            return double.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out double y) && double.IsFinite(y) ? y : null;
        }
        catch (Exception error) when (error is TimeoutException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        { return null; }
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
