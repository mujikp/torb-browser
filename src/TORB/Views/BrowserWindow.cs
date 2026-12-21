using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;
namespace TORB.Desktop;
internal sealed partial class BrowserWindow : Window
{
    private readonly BrowserRuntime runtime;
    private readonly CssDocumentView cssDocument;
    private readonly Grid root = new();
    private readonly NativeBackground background = new();
    private readonly Grid readerHost = new();
    private readonly ScrollViewer scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, ZoomMode = ZoomMode.Enabled, MinZoomFactor = .5f, MaxZoomFactor = 3 };
    private readonly TextBox address = new() { PlaceholderText = "HTTPS URL or search", MinWidth = 150 };
    private readonly TextBlock feedback = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock pageMediaFeedback = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock mediaFeedback = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel statusGroup = Row();
    private readonly Button reload = new() { Content = "Reload" };
    private readonly Button stop = new() { Content = "Stop", Visibility = Visibility.Collapsed };
    private readonly Button back = new() { Content = "←" }, forward = new() { Content = "→" };
    private readonly ComboBox connection = new() { MinWidth = 110 };
    private readonly List<Action> localize = [];
    private readonly Grid settingsPanel = new() { Width = 370, HorizontalAlignment = HorizontalAlignment.Right, Visibility = Visibility.Collapsed, Padding = new Thickness(14) };
    private readonly StackPanel settingsBody = new() { Spacing = 10 };
    private ReaderDocument? document;
    private long displayedVersion = -1, displayedRoute = -1, displayedNavigation = -1;
    private readonly List<Task> retiredDocuments = [];
    private bool isClosing, isRefreshing;
    private bool isReadingPriority = true;
    private string? selectedLabel;
    private AppearanceSettings Appearance => runtime.Storage.Appearance.Current;

    internal BrowserWindow(BrowserRuntime runtime)
    {
        this.runtime = runtime;
        runtime.ScriptRunner = new BrowserScriptRunner(DispatcherQueue).RunAsync;
        cssDocument = new(runtime.NavigateAsync, runtime.ReloadAsync, PlayCssVideoAsync);
        cssDocument.Changed += RefreshCssStatus;
        Title = "TORB";
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRowSpan(background.View, 3); root.Children.Add(background.View);
        var chrome = BuildNavigation(); root.Children.Add(chrome);
        var tabs = BuildTabs(); Grid.SetRow(tabs, 1); root.Children.Add(tabs);
        scroll.Content = readerHost; Grid.SetRow(scroll, 2); root.Children.Add(scroll);
        Grid.SetRow(cssDocument.View, 2); root.Children.Add(cssDocument.View);
        Grid.SetRow(resourcePanel, 2); root.Children.Add(resourcePanel);
        Grid.SetRowSpan(settingsPanel, 3); root.Children.Add(settingsPanel);
        root.KeyDown += (_, args) =>
        {
            if (args.Key == VirtualKey.Escape) { runtime.Stop(); document?.StopMedia(); cssDocument.Stop(); args.Handled = true; }
        };
        InstallKeyboardShortcuts();
        Content = root;
        runtime.Changed += () => Post(RefreshStatus);
        runtime.PageChanged += () => Post(RefreshPage);
        runtime.RetiringPage += () => Post(RetireDocument);
        runtime.ReviewHttp = ReviewHttpAsync;
        background.Failed += code => mediaFeedback.Text = "BACKGROUND · ERROR · " + code;
        background.Playback.Changed += RefreshPlayback;
        background.Changed += RefreshPlayback;
        AppWindow.Closing += OnClosing;
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1280, 850));
        BuildSettings(); ApplyTheme(); RefreshLanguage(); RefreshStatus();
        root.Loaded += async (_, _) => await background.ApplyAsync(Appearance, runtime.Storage.Appearance.BackgroundPath);
    }
    private static StackPanel Row() => new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    private void Post(Action action) => DispatcherQueue.TryEnqueue(() => { if (!isClosing) action(); });
    private Button Command(string text, Action execute, bool risk = false)
    {
        var button = new Button { Padding = new Thickness(9, 5, 9, 5) };
        if (risk) RiskButton.Set(button);
        localize.Add(() => button.Content = T(text));
        button.Click += (_, _) => execute(); return button;
    }
    private Button CommandAsync(string text, Func<Task> execute, bool risk = false) => Command(text, async () => await execute(), risk);
    private void RefreshPage()
    {
        RefreshPageTabs();
        if (runtime.DocumentVersion == displayedVersion && runtime.RouteVersion == displayedRoute) { RefreshStatus(); return; }
        if (displayedNavigation != runtime.NavigationVersion) { selectedLabel = null; displayedNavigation = runtime.NavigationVersion; }
        RetireDocument();
        if (!runtime.IsReady) { displayedRoute = -1; RefreshStatus(); return; }
        displayedVersion = runtime.DocumentVersion; displayedRoute = runtime.RouteVersion;
        if (runtime.CurrentPage is not { } page) { address.Text = ""; Title = "TORB"; RefreshSite(); RefreshStatus(); return; }
        BindResources(runtime.ActiveTab.Resources);
        document = new(page, runtime.CurrentTransport, ReaderAppearance(page), runtime.NavigateAsync, runtime.ActiveTab.Resources);
        document.MediaChanged += RefreshStatus;
        document.View.Margin = new Thickness(24, 18, 24, 24);
        readerHost.Children.Add(document.View);
        address.Text = page.Url; Title = page.Title + " · TORB";
        var tab = runtime.ActiveTab;
        void RestoreScroll() => scroll.ChangeView(null, tab.ScrollOffset, tab.Zoom, true);
        document.View.Loaded += (_, _) => { if (!isClosing && tab == runtime.ActiveTab && displayedVersion == runtime.DocumentVersion) RestoreScroll(); };
        RestoreScroll();
        ApplyTheme(); RefreshSite(); RefreshStatus();
        if (page.IsCssEnabled && runtime.IsReady) _ = cssDocument.ShowAsync(page, runtime.CurrentTransport, CssAppearance, tab.ScrollOffset, tab.Resources);
        else OfferResources();
    }
    private void RetireDocument()
    {
        BindResources(null);
        cssDocument.Clear(); scroll.Visibility = Visibility.Visible;
        if (document == null) return;
        readerHost.Children.Clear();
        var previous = document; document = null; previous.MediaChanged -= RefreshStatus;
        retiredDocuments.RemoveAll(task => task.IsCompletedSuccessfully);
        retiredDocuments.Add(previous.DisposeAsync().AsTask());
    }
    private void RefreshStatus()
    {
        var operation = runtime.Connection.Snapshot.IsBusy || runtime.IsUsingTor && !runtime.IsReady ? runtime.Connection.Snapshot : runtime.Navigation.Snapshot;
        var phase = operation.Phase;
        feedback.Text = phase.ToString().ToUpperInvariant() + (operation.ErrorCode is { } code ? " · " + code : "");
        pageMediaFeedback.Text = document?.PendingMedia > 0 ? "MEDIA · LOADING · " + document.PendingMedia : "";
        if (phase == OperationPhase.Done && runtime.CurrentPage?.SectionNotice != null) feedback.Text += " · section.unavailable";
        stop.Visibility = cssDocument.Rendering.Snapshot.IsBusy || runtime.Connection.Snapshot.IsBusy || runtime.Navigation.Snapshot.IsBusy || document?.PendingMedia > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (runtime.CurrentPage is { IsScriptEnabled: true, ScriptErrors: > 0 } pageWithErrors)
            feedback.Text += $" · JS ERRORS {pageWithErrors.ScriptErrors}";
        AppendCssStatus();
        RefreshExecutionButtons();
        back.IsEnabled = runtime.CanGoBack; forward.IsEnabled = runtime.CanGoForward; reload.IsEnabled = runtime.CanReload;
        address.IsEnabled = runtime.IsReady;
        isRefreshing = true; connection.SelectedIndex = runtime.IsUsingTor ? 1 : 0; isRefreshing = false;
        RiskButton.Set(connection, !runtime.IsUsingTor);
    }
    private async void OnClosing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
    {
        if (isClosing) return;
        args.Cancel = true;
        try { await CloseResourcesAsync(); }
        finally { Close(); }
    }
    private Task? closing;
    internal Task CloseResourcesAsync() => closing ??= CloseCoreAsync();
    private async Task CloseCoreAsync()
    {
        isClosing = true; runtime.Stop(); background.Dispose(); RetireDocument();
        try { await Task.WhenAll(retiredDocuments); await cssDocument.DisposeAsync(); }
        finally { await runtime.DisposeAsync(); }
    }
    internal void BringForward()
    {
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter) presenter.Restore();
        Activate();
    }
}
