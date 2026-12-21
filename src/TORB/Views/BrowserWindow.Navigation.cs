using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;
namespace TORB.Desktop;
internal sealed partial class BrowserWindow
{
    private FrameworkElement BuildNavigation()
    {
        var panel = new StackPanel { Spacing = 4, Padding = new Thickness(8, 6, 8, 2) };
        var navigation = new Grid { ColumnSpacing = 4 };
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto }) navigation.ColumnDefinitions.Add(new() { Width = width });
        var logo = new Image { Width = 38, Height = 38, Stretch = Stretch.Uniform, IsHitTestVisible = false };
        logo.Loaded += async (_, _) => { logo.Source = await NativeImages.LoadAsync(BrandAssets.LogoBytes()); };
        back.Click += async (_, _) => await runtime.GoBackAsync();
        forward.Click += async (_, _) => await runtime.GoForwardAsync();
        reload.Click += async (_, _) => await runtime.ReloadAsync();
        address.KeyDown += async (_, args) => { if (args.Key == VirtualKey.Enter) { args.Handled = true; await runtime.NavigateAsync(address.Text); } };
        var bookmarks = Command("Bookmarks", ShowBookmarks);
        var settings = Command("Settings", () => { settingsPanel.Visibility = settingsPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; RefreshSite(); });
        connection.Items.Add("Direct"); connection.Items.Add("Tor");
        connection.SelectionChanged += async (_, _) => { if (!isRefreshing) await runtime.SetConnectionAsync(connection.SelectedIndex == 1); };
        FrameworkElement[] controls = [logo, back, forward, reload, address, CommandAsync("Go", () => runtime.NavigateAsync(address.Text)), bookmarks, settings, connection];
        for (int index = 0; index < controls.Length; index++) { Grid.SetColumn(controls[index], index); navigation.Children.Add(controls[index]); }
        stop.Click += (_, _) => { runtime.Stop(); document?.StopMedia(); cssDocument.Stop(); };
        statusGroup.Children.Add(Command("External files", ShowResources)); statusGroup.Children.Add(feedback); statusGroup.Children.Add(stop); statusGroup.Children.Add(pageMediaFeedback); statusGroup.Children.Add(mediaFeedback);
        statusGroup.HorizontalAlignment = HorizontalAlignment.Left;
        panel.Children.Add(navigation);
        panel.Children.Add(BuildPageBar());
        panel.Children.Add(BuildBookmarkBar());
        panel.Children.Add(statusGroup);
        return panel;
    }
    private void ShowBookmarks()
    {
        var menu = new MenuFlyout();
        void Add(string title, Action action, bool risk = false)
        { var item = new MenuFlyoutItem { Text = title }; if (risk) RiskButton.Set(item); item.Click += (_, _) => action(); menu.Items.Add(item); }
        Add(T("Bookmark this page"), () => Save(() => { if (runtime.CurrentPage is { } page) runtime.Storage.Bookmarks.Add(page.Title, new Uri(page.Url)); RefreshBookmarks(); }));
        foreach (var bookmark in runtime.Storage.Bookmarks.Items)
            Add(bookmark.Title, async () => await runtime.NavigateAsync(bookmark.Url));
        if (runtime.CurrentPage is { } current)
            Add(T("Remove this bookmark"), () => Save(() => { runtime.Storage.Bookmarks.Remove(current.Url); RefreshBookmarks(); }), risk: true);
        menu.ShowAt(statusGroup);
    }
    private readonly SemaphoreSlim dialogGate = new(1);
    private async Task<ContentDialogResult> ShowModalAsync(ContentDialog dialog, CancellationToken token = default)
    {
        bool hasGate = false;
        try
        {
            await dialogGate.WaitAsync(token); hasGate = true;
            if (token.IsCancellationRequested || isClosing) return ContentDialogResult.None;
            dialog.XamlRoot = root.XamlRoot;
            using var cancellation = token.Register(() => DispatcherQueue.TryEnqueue(dialog.Hide));
            return await dialog.ShowAsync();
        }
        catch (OperationCanceledException) { return ContentDialogResult.None; }
        finally { if (hasGate) dialogGate.Release(); }
    }
    private async Task<bool> ReviewHttpAsync(HttpReferenceReviewRequiredException review, CancellationToken token)
    {
        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(new TextBlock { Text = review.PageUrl, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new TextBlock { Text = T("HTTP references were found. These addresses will not be contacted. Allow this captured HTTPS page once?"), TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new TextBox { Text = string.Join(Environment.NewLine, review.References), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 330 });
        var dialog = new ContentDialog { Title = T("Review HTTP references"), Content = content, PrimaryButtonText = T("Allow once"), PrimaryButtonStyle = RiskButton.ApprovalStyle(), CloseButtonText = T("Cancel"), DefaultButton = ContentDialogButton.Close };
        return await ShowModalAsync(dialog, token) == ContentDialogResult.Primary && !token.IsCancellationRequested;
    }
    private void Save(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException or InvalidDataException or FormatException or UnauthorizedAccessException or ArgumentException)
        { feedback.Text = "ERROR · settings.save · " + error.GetType().Name; }
    }
}
