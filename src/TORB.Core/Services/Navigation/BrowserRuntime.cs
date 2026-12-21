namespace TORB;

internal sealed partial class BrowserRuntime : IAsyncDisposable
{
    private readonly TorWebClient direct = new((int?)null);
    private readonly TorWebClient onion = new(TorSession.SocksPort);
    private readonly CancellationTokenSource lifetime = new();
    private readonly Func<Uri, CancellationToken, Task<TextPage>> fetch;
    private readonly Func<Action<string>, CancellationToken, Task>? prepareTor;
    private readonly RuntimeLimits limits;
    private TorSession? tor;
    private bool isDisposed;
    private readonly List<BrowserTab> tabs = [new()];
    internal IReadOnlyList<BrowserTab> Tabs => tabs;
    internal BrowserTab ActiveTab { get; private set; }
    private List<string> history => ActiveTab.History;
    private int historyIndex { get => ActiveTab.HistoryIndex; set => ActiveTab.HistoryIndex = value; }
    private TextPage? preparedPage { get => ActiveTab.Prepared; set => ActiveTab.Prepared = value; }
    private PageExecutionOptions Defaults => new(Storage.Appearance.Current.DefaultCssEnabled, Storage.Appearance.Current.DefaultScriptEnabled);
    internal void SaveExecutionDefaults(PageExecutionOptions options) =>
        Storage.Appearance.Save(Storage.Appearance.Current with { DefaultCssEnabled = options.IsCssEnabled, DefaultScriptEnabled = options.IsScriptEnabled });
    internal BrowserStorage Storage { get; }
    internal OperationChannel Navigation { get; } = new();
    internal OperationChannel Connection { get; } = new();
    internal TextPage? CurrentPage { get => ActiveTab.Page; private set => ActiveTab.Page = value; }
    internal PageExecutionOptions Options { get => ActiveTab.Options; private set => ActiveTab.Options = value; }
    internal PageExecutionOptions RequestedOptions { get; private set; } = new(false, false);
    internal bool IsUsingTor { get; private set; }
    internal bool IsReady { get; private set; } = true;
    internal bool CanReload => IsReady && CurrentPage != null;
    internal bool CanGoBack => historyIndex > 0;
    internal bool CanGoForward => historyIndex + 1 < history.Count;
    internal long NavigationVersion { get; private set; }
    internal long DocumentVersion { get; private set; }
    internal long RouteVersion { get; private set; }
    internal CancellationToken Lifetime => lifetime.Token;
    internal TorWebClient CurrentTransport => IsUsingTor ? onion : direct;
    internal ScriptSnapshotRunner? ScriptRunner { get; set; }
    internal Func<HttpReferenceReviewRequiredException, CancellationToken, Task<bool>> ReviewHttp { get; set; } = (_, _) => Task.FromResult(false);
    internal event Action? Changed;
    internal event Action? PageChanged;
    internal event Action? RetiringPage;

    internal BrowserRuntime(BrowserStorage? storage = null, Func<Uri, CancellationToken, Task<TextPage>>? fetch = null,
        Func<Action<string>, CancellationToken, Task>? prepareTor = null, RuntimeLimits? limits = null)
    {
        ActiveTab = tabs[0];
        Storage = storage ?? new BrowserStorage();
        Options = RequestedOptions = Defaults;
        this.fetch = fetch ?? ((uri, token) => CurrentTransport.GetAsync(uri, token));
        this.prepareTor = prepareTor;
        this.limits = limits ?? new RuntimeLimits();
        Navigation.Changed += OnNavigationChanged;
        Connection.Changed += NotifyChanged;
    }
    private void NotifyChanged() => Changed?.Invoke();
    private void OnNavigationChanged()
    {
        if (!Navigation.Snapshot.IsBusy && Navigation.Snapshot.Phase != OperationPhase.Done)
            RequestedOptions = Options;
        NotifyChanged();
    }
    internal void Stop() { Navigation.Stop(); Connection.Stop(); }
    internal void SelectSection(string? selector)
    {
        if (preparedPage == null) return;
        CurrentPage = selector == null ? preparedPage : PageSections.Select(preparedPage, selector);
        DocumentVersion++;
        PageChanged?.Invoke();
    }
    internal void ClearPage()
    {
        Navigation.Stop(); RetiringPage?.Invoke();
        ActiveTab.Resources = null;
        ActiveTab.BeforePermission = null;
        ActiveTab.ScrollOffset = 0;
        history.Clear(); historyIndex = -1;
        preparedPage = CurrentPage = null;
        Options = RequestedOptions = new(false, false);
        NavigationVersion++; DocumentVersion++;
        using var cleared = Navigation.Begin(TimeSpan.FromSeconds(1), lifetime.Token);
        cleared.Finish(OperationPhase.Ready);
        PageChanged?.Invoke();
    }
    public async ValueTask DisposeAsync()
    {
        if (isDisposed) return;
        isDisposed = true;
        lifetime.Cancel();
        Stop();
        RetiringPage?.Invoke();
        tor?.Dispose();
        direct.Dispose();
        onion.Dispose();
        lifetime.Dispose();
        await Task.CompletedTask;
    }
}
