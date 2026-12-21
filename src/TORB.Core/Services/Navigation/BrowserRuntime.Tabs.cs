namespace TORB;

internal sealed partial class BrowserRuntime
{
    internal void AddTab()
    {
        var tab = new BrowserTab { Options = Defaults };
        tabs.Add(tab);
        SwitchTab(tab);
    }

    internal void SwitchTab(BrowserTab tab)
    {
        if (isDisposed || tab == ActiveTab || !tabs.Contains(tab)) return;
        Navigation.Stop();
        RetiringPage?.Invoke();
        ActiveTab = tab;
        RequestedOptions = Options;
        NavigationVersion++;
        DocumentVersion++;
        using var change = Navigation.Begin(TimeSpan.FromSeconds(1), lifetime.Token);
        change.Finish(CurrentPage == null ? OperationPhase.Ready : OperationPhase.Done);
        PageChanged?.Invoke();
    }

    internal void CloseTab(BrowserTab tab)
    {
        int index = tabs.IndexOf(tab);
        if (index < 0 || isDisposed) return;
        tabs.RemoveAt(index);
        if (tabs.Count == 0) tabs.Add(new() { Options = Defaults });
        if (tab == ActiveTab) SwitchTab(tabs[Math.Min(index, tabs.Count - 1)]);
        else PageChanged?.Invoke();
    }
}
