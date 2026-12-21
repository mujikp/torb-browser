using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
namespace TORB.Desktop;
internal sealed partial class BrowserWindow
{
    private ComboBox? readerFontChoice;
    private NumberBox? pageTransparencyChoice;
    private NumberBox? readerSizeChoice, readerSpacingChoice, readerLineHeightChoice;
    private bool isRefreshingReading;
    private readonly Dictionary<NumberBox, double> committedNumbers = [];
    private readonly TextBlock siteDescription = new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
    private readonly ListView savedSections = new() { MaxHeight = 180 };
    private void BuildSettings()
    {
        var outer = new StackPanel { Spacing = 8 };
        var heading = Row(); heading.Children.Add(new TextBlock { Text = "TORB " + typeof(BrowserWindow).Assembly.GetName().Version!.ToString(3), VerticalAlignment = VerticalAlignment.Center });
        heading.Children.Add(Command("Close", () => settingsPanel.Visibility = Visibility.Collapsed));
        outer.Children.Add(heading);
        var content = new ScrollViewer { Content = settingsBody, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        settingsPanel.RowDefinitions.Add(new() { Height = GridLength.Auto });
        settingsPanel.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        settingsPanel.Children.Add(outer); Grid.SetRow(content, 1); settingsPanel.Children.Add(content);
        AddChoice("Language", ["English", "日本語"], Appearance.Language == "ja" ? 1 : 0,
            async selected => await UpdateAppearanceAsync(Appearance with { Language = selected == 1 ? "ja" : "en" }));
        AddChoice("Theme", ["Light", "Dark", "Sepia"], Array.IndexOf(new[] { "light", "dark", "sepia" }, Appearance.Mode),
            async selected => await UpdateAppearanceAsync(Appearance with { Mode = new[] { "light", "dark", "sepia" }[selected] }, true));
        settingsBody.Children.Add(CommandAsync("Choose image", () => PickBackgroundAsync("image")));
        settingsBody.Children.Add(CommandAsync("Choose image folder", () => PickBackgroundAsync("images")));
        settingsBody.Children.Add(CommandAsync("Choose video", () => PickBackgroundAsync("video")));
        settingsBody.Children.Add(CommandAsync("Choose video folder", () => PickBackgroundAsync("videos")));
        settingsBody.Children.Add(CommandAsync("Clear background", () => UpdateAppearanceAsync(Appearance with { BackgroundFile = null, SlideshowFolder = null, VideoFile = null, VideoFolder = null }), risk: true));
        AddChoice("Playback order", ["Sequential", "Random"], Appearance.RandomOrder ? 1 : 0, async value => await UpdateAppearanceAsync(Appearance with { RandomOrder = value == 1 }));
        AddNumber(new("Image hold (seconds)", Appearance.HoldSeconds, 1, 3600), async value => await UpdateAppearanceAsync(Appearance with { HoldSeconds = value }));
        AddNumber(new("Fade (seconds)", Appearance.FadeSeconds, .1, 30), async value => await UpdateAppearanceAsync(Appearance with { FadeSeconds = value }));
        AddNumber(new("Menu opacity (%)", Appearance.MenuOpacity * 100, 0, 98), async value => await UpdateAppearanceAsync(Appearance with { MenuOpacity = value / 100 }));
        var transparent = new ToggleSwitch { IsOn = Appearance.PreferTransparentBackground };
        localize.Add(() => transparent.Header = T("Prefer local background over site colors"));
        settingsBody.Children.Add(transparent);
        pageTransparencyChoice = AddNumber(new("Page transparency (%)", (Appearance.PageTransparency ?? 1 - Appearance.MenuOpacity) * 100, 0, 100),
            async value => await UpdateAppearanceAsync(Appearance with { PageTransparency = value / 100 }));
        pageTransparencyChoice.IsEnabled = transparent.IsOn;
        transparent.Toggled += async (_, _) =>
        {
            await UpdateAppearanceAsync(Appearance with { PreferTransparentBackground = transparent.IsOn });
            pageTransparencyChoice.IsEnabled = Appearance.PreferTransparentBackground;
        };
        var stylesheets = new ToggleSwitch { IsOn = Appearance.AllowCssStylesheets };
        RiskButton.HighlightOn(stylesheets);
        localize.Add(() => stylesheets.Header = T("Allow HTTPS stylesheets from other hosts"));
        stylesheets.Toggled += async (_, _) => await UpdateAppearanceAsync(Appearance with { AllowCssStylesheets = stylesheets.IsOn });
        settingsBody.Children.Add(stylesheets);
        AddReadingSettings();
        AddColorSettings();
        settingsBody.Children.Add(CommandAsync("Reset reading style", () => UpdateAppearanceAsync(Appearance with { ReaderFont = null, ReaderSize = 13, ReaderSpacing = 0, ReaderLineHeight = 1.5, ReaderColors = new Dictionary<string, string>(), IsReaderSizeCustom = false, IsReaderSpacingCustom = false, IsReaderLineHeightCustom = false }, true), risk: true));
        settingsBody.Children.Add(Command("Clear page and history", () => { selectedLabel = null; runtime.ClearPage(); }, risk: true));
        settingsBody.Children.Add(siteDescription);
        settingsBody.Children.Add(Command("Save this section for this domain", () => Save(() =>
        {
            if (runtime.CurrentPage is not { SelectedSelector: { } selector } page) { feedback.Text = "READY · " + T("Select an element first"); return; }
            runtime.Storage.Sections.Save(new Uri(page.Url), selector, (page.SiteName ?? page.Title)[..Math.Min((page.SiteName ?? page.Title).Length, 200)], (selectedLabel ?? page.SelectedLabel ?? selector)[..Math.Min((selectedLabel ?? page.SelectedLabel ?? selector).Length, 300)]);
            RefreshSite();
        })));
        settingsBody.Children.Add(savedSections);
        settingsBody.Children.Add(Command("Remove selected saved section", () => Save(() =>
        { if (savedSections.SelectedItem is ListViewItem { Tag: SiteRule rule }) { runtime.Storage.Sections.Remove(rule.Domain); RefreshSite(); } }), risk: true));
        var privacy = new TextBlock { TextWrapping = TextWrapping.Wrap };
        localize.Add(() => privacy.Text = T("HTTPS only. HTTP references need your approval for this page. HTTP requests remain blocked. Cookies are never sent or stored. CSS uses the selected connection. Same-host HTTPS stylesheets and s.yimg.jp for www.yahoo.co.jp are allowed. External scripts require domain permission and JS ON. Script network access is blocked."));
        settingsBody.Children.Add(privacy);
    }
    private void AddReadingSettings()
    {
        var fonts = new ComboBox { ItemsSource = new[] { "Default" }.Concat(LocalFonts.Names).ToArray(), SelectedItem = Appearance.ReaderFont ?? "Default", HorizontalAlignment = HorizontalAlignment.Stretch };
        readerFontChoice = fonts;
        AddLabel("Font"); settingsBody.Children.Add(fonts);
        fonts.SelectionChanged += async (_, _) => { if (!isRefreshingReading) await UpdateAppearanceAsync(Appearance with { ReaderFont = fonts.SelectedIndex == 0 ? null : fonts.SelectedItem as string }, true); };
        readerSizeChoice = AddNumber(new("Font size (pt)", Appearance.ReaderSize, 8, 72), async value => await UpdateAppearanceAsync(Appearance with { ReaderSize = value, IsReaderSizeCustom = true }, true));
        readerSpacingChoice = AddNumber(new("Letter spacing (pt)", Appearance.ReaderSpacing, -2, 20), async value => await UpdateAppearanceAsync(Appearance with { ReaderSpacing = value, IsReaderSpacingCustom = true }, true));
        readerLineHeightChoice = AddNumber(new("Line height", Appearance.ReaderLineHeight, 1, 3), async value => await UpdateAppearanceAsync(Appearance with { ReaderLineHeight = value, IsReaderLineHeightCustom = true }, true));
    }
    private void AddLabel(string text)
    {
        var label = new TextBlock(); localize.Add(() => label.Text = T(text)); settingsBody.Children.Add(label);
    }
    private void AddChoice(string label, string[] values, int selected, Action<int> changed)
    {
        AddLabel(label);
        var choice = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (string value in values) choice.Items.Add(new ComboBoxItem { Content = value });
        choice.SelectedIndex = Math.Max(0, selected);
        localize.Add(() => { for (int index = 0; index < values.Length; index++) ((ComboBoxItem)choice.Items[index]).Content = T(values[index]); });
        choice.SelectionChanged += (_, _) => { if (choice.SelectedIndex >= 0) changed(choice.SelectedIndex); };
        settingsBody.Children.Add(choice);
    }
    private NumberBox AddNumber(NumericPreference preference, Action<double> changed)
    {
        AddLabel(preference.Label);
        var number = new NumberBox { Value = preference.Value, Minimum = preference.Minimum, Maximum = preference.Maximum, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
        committedNumbers[number] = preference.Value;
        number.LostFocus += (_, _) =>
        {
            if (!double.IsFinite(number.Value) || number.Value == committedNumbers[number]) return;
            double committed = Math.Clamp(number.Value, preference.Minimum, preference.Maximum);
            committedNumbers[number] = committed; changed(committed);
        };
        settingsBody.Children.Add(number);
        return number;
    }
    private void RefreshSite()
    {
        savedSections.Items.Clear();
        foreach (var rule in runtime.Storage.Sections.Items)
            savedSections.Items.Add(new ListViewItem { Tag = rule, Content = (rule.SiteName ?? rule.Domain) + "\n" + rule.Domain + "\n" + (rule.TargetLabel ?? rule.Selector) });
        if (runtime.CurrentPage is not { } page) { siteDescription.Text = T("No page open"); return; }
        siteDescription.Text = T("Site") + ": " + (page.SiteName ?? page.Title) + "\n" + T("Domain") + ": " + new Uri(page.Url).IdnHost + "\n" + T("Section to save") + ": " + (selectedLabel ?? page.SelectedLabel ?? T("Whole page")) + "\n" + (page.SelectedSelector ?? T("No element selected"));
    }
    private async Task UpdateAppearanceAsync(AppearanceSettings next, bool refreshText = false)
    {
        if (next == Appearance) return;
        var previousAppearance = Appearance;
        try { runtime.Storage.Appearance.Save(next); }
        catch (Exception error) when (error is IOException or InvalidDataException or FormatException or UnauthorizedAccessException or ArgumentException)
        { feedback.Text = "ERROR · settings.save · " + error.GetType().Name; return; }
        if (runtime.ActiveTab.Resources is { } resources)
        {
            if (previousAppearance.ShowPageImages != next.ShowPageImages) resources.AutoImages = false;
            if (previousAppearance.ShowPageVideos != next.ShowPageVideos) resources.AutoVideos = false;
        }
        RefreshReadingControls(); ApplyTheme(); RefreshLanguage();
        if (runtime.CurrentPage?.IsCssEnabled != true) document?.SetMedia(PageAppearance.ShowPageImages, PageAppearance.ShowPageVideos);
        if (refreshText && runtime.CurrentPage is { IsCssEnabled: false } page)
        {
            double offset = scroll.VerticalOffset;
            RetireDocument(); BindResources(runtime.ActiveTab.Resources);
            document = new(page, runtime.CurrentTransport, PageAppearance, runtime.NavigateAsync, runtime.ActiveTab.Resources);
            document.MediaChanged += RefreshStatus;
            document.View.Margin = new Thickness(24, 18, 24, 24); readerHost.Children.Add(document.View);
            scroll.ChangeView(null, offset, null, true);
        }
        ApplyTheme();
        if (runtime.CurrentPage?.IsCssEnabled == false) OfferResources();
        if (runtime.CurrentPage is { IsCssEnabled: true } && (refreshText ||
            previousAppearance.PreferTransparentBackground != next.PreferTransparentBackground ||
            previousAppearance.PageTransparency != next.PageTransparency || previousAppearance.MenuOpacity != next.MenuOpacity || previousAppearance.Mode != next.Mode || previousAppearance.ShowPageImages != next.ShowPageImages || previousAppearance.ShowPageVideos != next.ShowPageVideos || previousAppearance.AllowCssStylesheets != next.AllowCssStylesheets))
            await RefreshCssAppearanceAsync();
        await background.ApplyAsync(next, runtime.Storage.Appearance.BackgroundPath);
        RefreshPlayback();
    }
    private void RefreshReadingControls()
    {
        isRefreshingReading = true;
        try
        {
            if (readerFontChoice != null) readerFontChoice.SelectedItem = Appearance.ReaderFont ?? "Default";
            void Set(NumberBox? choice, double value)
            { if (choice != null) { committedNumbers[choice] = value; choice.Value = value; } }
            Set(pageTransparencyChoice, (Appearance.PageTransparency ?? 1 - Appearance.MenuOpacity) * 100);
            Set(readerSizeChoice, Appearance.ReaderSize);
            Set(readerSpacingChoice, Appearance.ReaderSpacing);
            Set(readerLineHeightChoice, Appearance.ReaderLineHeight);
        }
        finally { isRefreshingReading = false; }
    }
    private void ApplyTheme()
    {
        root.RequestedTheme = Appearance.Mode == "dark" ? ElementTheme.Dark : ElementTheme.Light;
        var tint = Appearance.Mode == "dark" ? Windows.UI.Color.FromArgb((byte)(Appearance.MenuOpacity * 255), 24, 27, 32) : Windows.UI.Color.FromArgb((byte)(Appearance.MenuOpacity * 255), 245, 245, 245);
        settingsPanel.Background = new SolidColorBrush(tint);
        backgroundSourcePlate.Background = new SolidColorBrush(tint);
        statusGroup.Background = new SolidColorBrush(tint);
        root.Background = new SolidColorBrush(Appearance.Mode == "dark" ? Microsoft.UI.Colors.Black : Appearance.Mode == "sepia" ? Windows.UI.Color.FromArgb(255, 245, 235, 210) : Microsoft.UI.Colors.White);
        foreach (var heading in tabHeaders) heading.Background = new SolidColorBrush(tint);
        var paper = document?.ReadColor("background") ?? Microsoft.UI.Colors.Transparent;
        if (Appearance.PreferTransparentBackground && paper.A != 0)
            paper.A = isReadingPriority ? (byte)(255 * (1 - (Appearance.PageTransparency ?? 1 - Appearance.MenuOpacity))) : (byte)0;
        resourcePanel.Background = root.Background;
        readerHost.Background = new SolidColorBrush(paper);
        document?.SetReadingPriority(isReadingPriority);
        if (readingPriority != null) readingPriority.Content = T(isReadingPriority ? "Background focus" : "Reading focus");
    }
}
