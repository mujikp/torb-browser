using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
namespace TORB.Desktop;

internal sealed partial class BrowserWindow
{
    private readonly Grid resourcePanel = new()
    {
        Width = 402, HorizontalAlignment = HorizontalAlignment.Right,
        Padding = new Thickness(14), RowSpacing = 10, Visibility = Visibility.Collapsed
    };
    private PageResources? boundResources;
    private int offerPending;

    private void BindResources(PageResources? next)
    {
        if (boundResources != null) boundResources.Discovered -= QueueResourceOffer;
        resourcePanel.Visibility = Visibility.Collapsed;
        resourcePanel.Children.Clear();
        boundResources = next;
        if (next != null) next.Discovered += QueueResourceOffer;
    }

    private void QueueResourceOffer()
    {
        if (Interlocked.Exchange(ref offerPending, 1) == 0)
            Post(() => { Interlocked.Exchange(ref offerPending, 0); OfferResources(); });
    }

    private void OfferResources()
    {
        if (boundResources is not { } resources || resources != runtime.ActiveTab.Resources ||
            resourcePanel.Visibility == Visibility.Visible || cssDocument.Rendering.Snapshot.IsBusy) return;
        foreach (var (address, kind) in resources.Files)
        {
            bool enabled = kind switch
            {
                "JS" => runtime.CurrentPage?.IsScriptEnabled == true,
                "CSS" => runtime.CurrentPage?.IsCssEnabled == true,
                "Image" => Appearance.ShowPageImages,
                "Video" => Appearance.ShowPageVideos,
                _ => false
            };
            if (enabled && !resources.ReviewedHosts.Contains(address.IdnHost) && resources.Choice(address.IdnHost) == null &&
                !resources.DefaultAllowed(address.IdnHost, kind, Appearance.AllowCssStylesheets))
            { ShowResources(); return; }
        }
    }

    private void ShowResources()
    {
        var resources = boundResources;
        if (resources == null || resources != runtime.ActiveTab.Resources) { feedback.Text = T("No page open"); return; }
        var panel = resourcePanel;
        panel.Children.Clear();
        panel.RowDefinitions.Clear();
        foreach (var height in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            panel.RowDefinitions.Add(new() { Height = height });
        var header = new StackPanel { Spacing = 4 };
        var list = new StackPanel { Spacing = 10 };
        var viewer = new ScrollViewer { Content = list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var footer = Row();
        panel.Children.Add(header);
        Grid.SetRow(viewer, 1); panel.Children.Add(viewer);
        Grid.SetRow(footer, 2); panel.Children.Add(footer);
        TextBlock Line(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
        header.Children.Add(new TextBlock { Text = T("External files"), FontSize = 20 });
        header.Children.Add(Line(T("Allow HTTPS files on this exact host. Saved choices apply across sites. Includes external scripts when JS is on. Script network access stays blocked.")));
        var message = Line(runtime.Storage.Domains.LoadFailed ? T("Could not read saved permissions") : "");
        header.Children.Add(message);
        var choices = new Dictionary<string, ComboBox>();
        var groups = resources.Files.ToLookup(item => item.Address.IdnHost);
        var hosts = groups.Select(group => group.Key).Order().Union(runtime.Storage.Domains.Rules.Keys.Order());
        foreach (var host in hosts)
        {
            var group = groups[host].OrderBy(item => item.Kind).ThenBy(item => item.Address.AbsoluteUri).ToArray();
            var row = new StackPanel { Spacing = 4 };
            bool temporary = resources.HasTemporaryChoice(host);
            bool saved = runtime.Storage.Domains.Rules.ContainsKey(host);
            string state = temporary ? T("This page only") : saved ? T("Saved") : "";
            row.Children.Add(Line(host + "  ·  " + group.Length + (state.Length > 0 ? "  ·  " + state : "")));
            var choice = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            choice.Items.Add(T("Default permissions"));
            choice.Items.Add(T("Allow domain"));
            choice.Items.Add(T("Block domain"));
            choice.SelectedIndex = resources.Choice(host) switch { true => 1, false => 2, _ => 0 };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(choice, host);
            choices.Add(host, choice);
            row.Children.Add(choice);
            foreach (var (address, kind) in group)
            {
                string label = T(kind);
                if (kind == "JS")
                {
                    string result = runtime.CurrentPage?.IsScriptEnabled != true ? "JS OFF" :
                        resources.Choice(host) != true ? "Not permitted" : resources.ScriptResult(address) ?? "Not run";
                    label += " (" + T(result) + ")";
                }
                else if (resources.Choice(host) == null && resources.DefaultAllowed(host, kind, Appearance.AllowCssStylesheets))
                    label += " (" + T("Allowed by default") + ")";
                var file = Line(label + "  " + address.PathAndQuery);
                file.MaxLines = 3; file.TextTrimming = TextTrimming.CharacterEllipsis;
                ToolTipService.SetToolTip(file, address.AbsoluteUri);
                row.Children.Add(file);
            }
            list.Children.Add(row);
        }
        if (list.Children.Count == 0) list.Children.Add(Line(T("No external files")));
        void Hide()
        {
            resources.ReviewedHosts.UnionWith(choices.Keys);
            panel.Visibility = Visibility.Collapsed;
        }
        async Task ApplyAsync(bool save)
        {
            if (resources != runtime.ActiveTab.Resources || resources != boundResources) return;
            var changes = new Dictionary<string, bool?>();
            foreach (var (host, control) in choices)
            {
                bool? value = control.SelectedIndex switch { 1 => true, 2 => false, _ => null };
                if (value != resources.Choice(host) || save && resources.HasTemporaryChoice(host)) changes[host] = value;
            }
            if (changes.Count == 0) { Hide(); return; }
            try { resources.Apply(changes, save); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            { message.Text = T("Could not save permissions"); return; }
            Hide();
            if (runtime.CurrentPage?.IsScriptEnabled == true &&
                resources.Files.Any(file => file.Kind == "JS" && changes.ContainsKey(file.Address.IdnHost)))
            {
                var tab = runtime.ActiveTab;
                if (runtime.CurrentPage.IsCssEnabled) tab.ScrollOffset = await cssDocument.ReadScrollAsync() ?? tab.ScrollOffset;
                else { tab.ScrollOffset = scroll.VerticalOffset; tab.Zoom = scroll.ZoomFactor; }
                if (resources == runtime.ActiveTab.Resources && !isClosing)
                    await runtime.SetExecutionAsync(runtime.Options, refreshScripts: true);
            }
            else if (runtime.CurrentPage?.IsCssEnabled == true) await RefreshCssAppearanceAsync();
            else
            {
                runtime.ActiveTab.ScrollOffset = scroll.VerticalOffset;
                runtime.ActiveTab.Zoom = scroll.ZoomFactor;
                displayedVersion = -1;
                RefreshPage();
            }
        }
        void Add(string text, Action action)
        {
            var button = new Button { Content = T(text), Padding = new Thickness(8, 6, 8, 6) };
            button.Click += (_, _) => action();
            footer.Children.Add(button);
        }
        Add("Apply once", async () => await ApplyAsync(false));
        Add("Save and apply", async () => await ApplyAsync(true));
        Add("Close", Hide);
        panel.Visibility = Visibility.Visible;
    }
}
