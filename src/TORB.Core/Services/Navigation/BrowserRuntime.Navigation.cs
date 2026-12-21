namespace TORB;

internal sealed partial class BrowserRuntime
{
    internal Task GoBackAsync() => CanGoBack ? NavigateCoreAsync(history[historyIndex - 1], historyIndex - 1) : Task.CompletedTask;
    internal Task GoForwardAsync() => CanGoForward ? NavigateCoreAsync(history[historyIndex + 1], historyIndex + 1) : Task.CompletedTask;
    internal Task NavigateAsync(string value) => NavigateCoreAsync(value, null);
    internal Task ReloadAsync() => CanReload ? NavigateCoreAsync(CurrentPage!.Url, historyIndex, true) : Task.CompletedTask;
    private async Task NavigateCoreAsync(string value, int? historyTarget, bool preserveSelection = false)
    {
        if (!IsReady || isDisposed) return;
        using var operation = Navigation.Begin(IsUsingTor ? limits.TorNavigation : limits.Navigation, lifetime.Token);
        string? selectedSelector = preserveSelection ? CurrentPage?.SelectedSelector : null;
        Uri address;
        try { address = BrowserInput.Resolve(value); }
        catch (InvalidDataException) { operation.Finish(OperationPhase.Blocked, "address.blocked"); return; }
        try
        {
            var fetched = await LoadApprovedAsync(address, operation);
            if (fetched == null) return;
            var resources = new PageResources(new Uri(fetched.Url), Storage.Domains) { Runner = ScriptRunner };
            var baseline = ActiveTab.BeforePermission ?? RequestedOptions;
            var enabled = await operation.RunAsync(token => Task.Run(() =>
            {
                resources.Discover(fetched, token);
                return resources.EnableGranted(baseline, Storage.Appearance.Current);
            }, token));
            var prepared = await PrepareApprovedAsync(fetched, enabled, operation, resources);
            if (prepared == null) return;
            var visible = selectedSelector == null ? PageSections.ApplySaved(prepared, Storage.Sections) : PageSections.Select(prepared, selectedSelector);
            bool committed = operation.Publish(() =>
            {
                preparedPage = prepared;
                ActiveTab.BeforePermission = enabled != baseline ? baseline : null;
                Options = RequestedOptions = enabled;
                CurrentPage = visible;
                ActiveTab.Resources = resources;
                ActiveTab.ScrollOffset = 0;
                NavigationVersion++;
                DocumentVersion++;
                if (historyTarget is { } target) historyIndex = target;
                else
                {
                    history.RemoveRange(historyIndex + 1, history.Count - historyIndex - 1);
                    history.Add(prepared.Url);
                    historyIndex = history.Count - 1;
                }
            });
            if (committed) PageChanged?.Invoke();
        }
        catch (PagePreparationException error) { operation.Finish(OperationPhase.Error, error.ErrorCode); }
        catch (OperationCanceledException) { operation.Finish(OperationPhase.Stopped); }
        catch (HttpRequestException error) { operation.Finish(OperationPhase.Error, HasTlsFailure(error) ? "network.tls" : "network.failed"); }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or NotSupportedException)
        { operation.Finish(OperationPhase.Error, "page.invalid"); }
    }
    private async Task<TextPage?> LoadApprovedAsync(Uri address, OperationLease operation)
    {
        try { return await operation.RunAsync(token => fetch(address, token)); }
        catch (HttpReferenceReviewRequiredException review)
        {
            if (!operation.Review()) return null;
            if (!await operation.RunAsync(token => ReviewHttp(review, token)))
            { operation.Finish(OperationPhase.Blocked, "http.declined"); return null; }
            return await operation.RunAsync(token => Task.Run(review.ApproveCurrentPage, token));
        }
    }
    private async Task<TextPage?> PrepareApprovedAsync(TextPage source, PageExecutionOptions options, OperationLease operation, PageResources? resources, bool refreshScripts = false)
    {
        var transport = CurrentTransport;
        try { return await operation.RunAsync(token => Task.Run(() => PageExecution.PrepareAsync(source, options, token, resources, transport, refreshScripts), token)); }
        catch (HttpReferenceReviewRequiredException review)
        {
            if (!operation.Review()) return null;
            if (!await operation.RunAsync(token => ReviewHttp(review, token)))
            { operation.Finish(OperationPhase.Blocked, "http.declined"); return null; }
            return await operation.RunAsync(token => Task.Run(() => PageExecution.ApplyReviewed(review.ApproveCurrentPage(), source, options), token));
        }
    }
    private static bool HasTlsFailure(Exception error) => error is System.Security.Authentication.AuthenticationException || error.InnerException is { } inner && HasTlsFailure(inner);
    internal async Task SetExecutionAsync(PageExecutionOptions options, bool refreshScripts = false, bool fromPermission = false)
    {
        if (isDisposed || !IsReady) return;
        if (preparedPage == null && !Navigation.Snapshot.IsBusy)
        {
            Options = RequestedOptions = options;
            NotifyChanged();
            return;
        }
        if (preparedPage?.SourceHtml == null) return;
        RequestedOptions = options;
        var timeout = options.IsScriptEnabled && (!preparedPage.IsScriptEnabled || refreshScripts)
            ? IsUsingTor ? limits.TorNavigation : limits.Navigation : limits.Presentation;
        using var operation = Navigation.Begin(timeout, lifetime.Token);
        try
        {
            var prepared = await PrepareApprovedAsync(preparedPage, options, operation, ActiveTab.Resources, refreshScripts);
            if (prepared == null) return;
            var visible = PageSections.ApplySaved(prepared, Storage.Sections);
            bool committed = operation.Publish(() =>
            {
                if (fromPermission) ActiveTab.BeforePermission ??= Options;
                else if (ActiveTab.BeforePermission is { } baseline)
                    ActiveTab.BeforePermission = new(options.IsCssEnabled != Options.IsCssEnabled ? options.IsCssEnabled : baseline.IsCssEnabled,
                        options.IsScriptEnabled != Options.IsScriptEnabled ? options.IsScriptEnabled : baseline.IsScriptEnabled);
                Options = options; preparedPage = prepared; CurrentPage = visible; DocumentVersion++;
            });
            if (committed) PageChanged?.Invoke();
        }
        catch (PagePreparationException error) { operation.Finish(OperationPhase.Error, error.ErrorCode); }
        catch (OperationCanceledException) { operation.Finish(OperationPhase.Stopped); }
        catch (Exception error) when (error is InvalidDataException or IOException or ArgumentException)
        { operation.Finish(OperationPhase.Error, "presentation.failed." + error.GetType().Name); }
    }
}
