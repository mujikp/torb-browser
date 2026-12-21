using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
namespace TORB.Desktop;
internal sealed partial class BrowserWindow
{
    private readonly List<Border> tabHeaders = [];
    private Button? readingPriority;
    private readonly Border backgroundSourcePlate = new() { Padding = new Thickness(6, 3, 6, 3), CornerRadius = new CornerRadius(4) };
    private readonly TextBlock backgroundSource = new() { MaxWidth = 420, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private Button? backgroundVisible, backgroundSound, backgroundPlay, backgroundPrevious, images, videos, css, script, pageCss, pageScript, saveDefaults;
    private FrameworkElement BuildTabs()
    {
        var tabs = new Pivot { Margin = new Thickness(8, 0, 8, 0), Padding = new Thickness(0) };
        void Add(string title, StackPanel actions)
        {
            var titleText = new TextBlock { FontSize = 14 };
            var heading = new Border { Child = titleText, Padding = new Thickness(8, 4, 8, 4), CornerRadius = new CornerRadius(4) };
            tabHeaders.Add(heading);
            var tab = new PivotItem { Header = heading, Content = actions };
            localize.Add(() => { titleText.Text = T(title); Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(tab, T(title)); }); tabs.Items.Add(tab);
        }
        var page = Row();
        page.Children.Add(CommandAsync("Read section", ChooseSectionAsync));
        page.Children.Add(CommandAsync("Code view", ShowSourceAsync));
        readingPriority = CommandAsync("Background focus", async () => { isReadingPriority = !isReadingPriority; ApplyTheme(); await RefreshCssAppearanceAsync(); });
        page.Children.Add(readingPriority);
        images = Command("Images OFF", async () => await ToggleMediaAsync(true));
        videos = Command("Videos OFF", async () => await ToggleMediaAsync(false));
        page.Children.Add(images); page.Children.Add(videos);
        pageCss = CommandAsync("CSS OFF", ToggleCssAsync); pageScript = CommandAsync("JS OFF", ToggleScriptAsync);
        page.Children.Add(pageCss); page.Children.Add(pageScript); Add("Page", page);
        var media = Row();
        backgroundVisible = Command("Background ON", async () =>
        {
            bool hasVideo = Appearance.VideoFile != null || Appearance.VideoFolder != null;
            await UpdateAppearanceAsync(hasVideo ? Appearance with { ShowBackgroundVideos = !Appearance.ShowBackgroundVideos } : Appearance with { ShowBackgroundImages = !Appearance.ShowBackgroundImages });
        });
        backgroundPlay = Command("Pause", () => { if (background.Playback.Snapshot.IsPlayRequested) background.Playback.Pause(); else background.Playback.Play(); });
        backgroundSound = Command("Sound OFF", async () => await UpdateAppearanceAsync(Appearance with { IsBackgroundMuted = !Appearance.IsBackgroundMuted }));
        media.Children.Add(backgroundVisible); media.Children.Add(backgroundPlay);
        backgroundPrevious = CommandAsync("Previous", background.PreviousAsync); media.Children.Add(backgroundPrevious);
        media.Children.Add(CommandAsync("Next", background.NextAsync)); media.Children.Add(backgroundSound);
        media.Children.Add(CommandAsync("Retry", async () => { background.Retry(); await background.ApplyAsync(Appearance, runtime.Storage.Appearance.BackgroundPath); }));
        backgroundSourcePlate.Child = backgroundSource; media.Children.Add(backgroundSourcePlate);
        Add("Background", media);
        var site = Row();
        css = CommandAsync("CSS OFF", ToggleCssAsync);
        script = CommandAsync("JS OFF", ToggleScriptAsync);
        site.Children.Add(css); site.Children.Add(script);
        saveDefaults = Command("Save CSS and JS defaults", () => Save(() => runtime.SaveExecutionDefaults(runtime.Options)));
        site.Children.Add(saveDefaults);
        site.Children.Add(Command("Reset CSS and JS defaults", () => Save(() => runtime.SaveExecutionDefaults(new())), risk: true));
        Add("Site", site);
        return tabs;
    }
    private async Task ToggleMediaAsync(bool image)
    {
        if (runtime.ActiveTab.Resources is { } resources && (image ? resources.AutoImages : resources.AutoVideos))
        {
            if (image) resources.AutoImages = false; else resources.AutoVideos = false;
            if (runtime.CurrentPage?.IsCssEnabled == true) await RefreshCssAppearanceAsync();
            else document?.SetMedia(PageAppearance.ShowPageImages, PageAppearance.ShowPageVideos);
            RefreshStatus();
            return;
        }
        await UpdateAppearanceAsync(image ? Appearance with { ShowPageImages = !Appearance.ShowPageImages }
            : Appearance with { ShowPageVideos = !Appearance.ShowPageVideos });
    }
    private Task ToggleCssAsync() => runtime.SetExecutionAsync(runtime.RequestedOptions with { IsCssEnabled = !runtime.RequestedOptions.IsCssEnabled });
    private Task ToggleScriptAsync() => runtime.SetExecutionAsync(runtime.RequestedOptions with { IsScriptEnabled = !runtime.RequestedOptions.IsScriptEnabled });
    private void RefreshExecutionButtons()
    {
        static void Show(Button? button, string label, bool enabled)
        {
            if (button == null) return;
            button.Content = label + (enabled ? " ON" : " OFF");
            RiskButton.Set(button, enabled);
        }
        Show(images, T("Image"), PageAppearance.ShowPageImages);
        Show(videos, T("Video"), PageAppearance.ShowPageVideos);
        var options = runtime.RequestedOptions;
        Show(css, "CSS", options.IsCssEnabled);
        Show(pageCss, "CSS", options.IsCssEnabled);
        Show(script, "JS", options.IsScriptEnabled);
        Show(pageScript, "JS", options.IsScriptEnabled);
        if (saveDefaults != null) RiskButton.Set(saveDefaults, runtime.Options.IsCssEnabled || runtime.Options.IsScriptEnabled);
    }
    private void RefreshPlayback()
    {
        if (backgroundPlay == null) return;
        var playback = background.Playback.Snapshot;
        backgroundPrevious!.IsEnabled = background.CanGoPrevious;
        backgroundPlay.Content = T(playback.IsPlayRequested ? "Pause" : "Play");
        bool hasVideo = Appearance.VideoFile != null || Appearance.VideoFolder != null;
        backgroundPlay.Visibility = backgroundSound!.Visibility = hasVideo ? Visibility.Visible : Visibility.Collapsed;
        backgroundVisible!.Content = T(hasVideo ? "Video" : "Image") + " " + ((hasVideo ? Appearance.ShowBackgroundVideos : Appearance.ShowBackgroundImages) ? "ON" : "OFF");
        backgroundSound.Content = T("Sound") + " " + (Appearance.IsBackgroundMuted ? "OFF" : "ON");
        backgroundSource.Text = playback.Source is { } source ? Path.GetFileName(source) : "";
        backgroundSourcePlate.Visibility = backgroundSource.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        string detail = playback.Phase == PlaybackPhase.Error
            ? T(playback.ErrorCode == "video.noPlayableSources" ? "No playable videos in this folder" : "Cannot play this video") + ": " + backgroundSource.Text + " · " + playback.ErrorCode
            : playback.SkippedCount > 0 ? T("Skipped unavailable videos") + ": " + playback.SkippedCount + " · " + Path.GetFileName(playback.SkippedSource) + " · " + playback.SkippedError : "";
        mediaFeedback.MaxWidth = 520; mediaFeedback.TextTrimming = TextTrimming.CharacterEllipsis;
        mediaFeedback.Text = playback.Phase == PlaybackPhase.Error ? "BACKGROUND · ERROR · " + detail : playback.SkippedCount > 0 ? "BACKGROUND · " + T("Skipped unavailable videos") + ": " + playback.SkippedCount : "";
        ToolTipService.SetToolTip(mediaFeedback, detail);
        ToolTipService.SetToolTip(backgroundSource, detail.Length > 0 ? detail : backgroundSource.Text);
    }
    private async Task ChooseSectionAsync()
    {
        if (runtime.CurrentPage?.SourceHtml is not { } html) return;
        var list = new ListView { ItemsSource = PageSections.Outline(html), DisplayMemberPath = "Label", MaxHeight = 460, MinWidth = 400, SelectionMode = ListViewSelectionMode.Single };
        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(new TextBlock { Text = T("Choose an element to read. Save it for this domain in Settings."), TextWrapping = TextWrapping.Wrap });
        content.Children.Add(list);
        var dialog = new ContentDialog { Title = T("Read section"), Content = content, PrimaryButtonText = T("Read selected"), SecondaryButtonText = T("Whole page"), CloseButtonText = T("Cancel"), XamlRoot = root.XamlRoot };
        var result = await ShowModalAsync(dialog, runtime.Lifetime);
        if (result == ContentDialogResult.Secondary) { selectedLabel = null; runtime.SelectSection(null); }
        else if (result == ContentDialogResult.Primary && list.SelectedItem is PageSection section)
        { selectedLabel = section.Label; runtime.SelectSection(section.Selector); }
    }
    private async Task ShowSourceAsync()
    {
        if (runtime.CurrentPage?.SourceHtml is not { } html) return;
        var source = new TextBox { Text = html, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, FontFamily = LocalFonts.Resolve("Consolas"), Height = 450, MinWidth = 500 };
        ScrollViewer.SetHorizontalScrollBarVisibility(source, ScrollBarVisibility.Auto);
        var dialog = new ContentDialog { Title = T("Select an HTML opening tag"), Content = source, PrimaryButtonText = T("Read selected"), CloseButtonText = T("Cancel"), XamlRoot = root.XamlRoot };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            var section = PageSections.FromSourceSelection(html, source.SelectionStart, source.SelectionLength);
            if (section == null || source.SelectionLength == 0) { args.Cancel = true; dialog.Title = T("Select an HTML opening tag"); return; }
            selectedLabel = section.Label; runtime.SelectSection(section.Selector);
        };
        await ShowModalAsync(dialog, runtime.Lifetime);
    }
}
