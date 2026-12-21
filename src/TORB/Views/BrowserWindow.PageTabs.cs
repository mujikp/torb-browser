using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
namespace TORB.Desktop;

internal sealed partial class BrowserWindow
{
    private readonly StackPanel pageTabs = Row(), bookmarkBar = Row();
    private readonly SemaphoreSlim tabChanges = new(1);

    private static ScrollViewer Strip(StackPanel bar) => new()
    {
        Content = bar, HorizontalScrollMode = ScrollMode.Enabled, VerticalScrollMode = ScrollMode.Disabled,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
    };

    private FrameworkElement BuildPageBar()
    {
        var host = new Grid { ColumnSpacing = 4 };
        host.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        host.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var add = CommandAsync("+", () => ChangeTabAsync(runtime.AddTab));
        localize.Add(() => ToolTipService.SetToolTip(add, T("New tab") + " (Ctrl+T)"));
        host.Children.Add(add);
        var strip = Strip(pageTabs);
        Grid.SetColumn(strip, 1);
        host.Children.Add(strip);
        return host;
    }

    private void RefreshPageTabs()
    {
        pageTabs.Children.Clear();
        foreach (var tab in runtime.Tabs)
        {
            string title = tab.Page?.Title is { Length: > 0 } text ? text : tab.Page?.Url ?? T("New tab");
            var select = new ToggleButton { Content = Caption(title), IsChecked = tab == runtime.ActiveTab };
            select.Click += async (_, _) =>
            {
                select.IsChecked = tab == runtime.ActiveTab;
                if (tab != runtime.ActiveTab) await ChangeTabAsync(() => runtime.SwitchTab(tab));
            };
            ToolTipService.SetToolTip(select, title);
            var close = new Button { Content = "×", Padding = new Thickness(7, 4, 7, 4) };
            ToolTipService.SetToolTip(close, T("Close tab"));
            close.Click += async (_, _) => await ChangeTabAsync(() => runtime.CloseTab(tab));
            pageTabs.Children.Add(select);
            pageTabs.Children.Add(close);
            if (tab == runtime.ActiveTab) select.Loaded += (_, _) => select.StartBringIntoView();
        }
    }

    private async Task ChangeTabAsync(Action change)
    {
        await tabChanges.WaitAsync();
        try
        {
            if (isClosing) return;
            var tab = runtime.ActiveTab;
            long version = runtime.DocumentVersion;
            if (displayedVersion == version && runtime.CurrentPage != null)
            {
                if (cssDocument.View.Visibility == Visibility.Visible)
                {
                    var offset = await cssDocument.ReadScrollAsync();
                    if (offset != null && version == runtime.DocumentVersion) tab.ScrollOffset = offset.Value;
                }
                else if (scroll.Visibility == Visibility.Visible)
                {
                    tab.ScrollOffset = scroll.VerticalOffset;
                    tab.Zoom = scroll.ZoomFactor;
                }
            }
            if (!isClosing) change();
        }
        finally { tabChanges.Release(); }
    }

    private static TextBlock Caption(string title) => new()
    {
        Text = title, MaxWidth = 180, TextTrimming = TextTrimming.CharacterEllipsis
    };

    private FrameworkElement BuildBookmarkBar() => Strip(bookmarkBar);
    private void RefreshBookmarks()
    {
        bookmarkBar.Children.Clear();
        var add = new Button { Content = "☆ " + T("Bookmark this page"), Padding = new Thickness(7, 2, 7, 2) };
        add.Click += (_, _) => Save(() =>
        {
            if (runtime.CurrentPage is not { } page) return;
            runtime.Storage.Bookmarks.Add(page.Title, new Uri(page.Url));
            RefreshBookmarks();
        });
        bookmarkBar.Children.Add(add);
        foreach (var bookmark in runtime.Storage.Bookmarks.Items)
        {
            var open = new Button { Content = Caption(bookmark.Title), Padding = new Thickness(7, 2, 7, 2) };
            ToolTipService.SetToolTip(open, bookmark.Url);
            open.Click += async (_, _) => await runtime.NavigateAsync(bookmark.Url);
            bookmarkBar.Children.Add(open);
        }
    }
}
