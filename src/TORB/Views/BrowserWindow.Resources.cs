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
    private Action? updateFileStatus;
    private int statusPending;
    private void QueueFileStatus()
    {
        if (Interlocked.Exchange(ref statusPending, 1) == 0)
            Post(() =>
            {
                Interlocked.Exchange(ref statusPending, 0);
                if (resourcePanel.Visibility == Visibility.Visible) updateFileStatus?.Invoke();
            });
    }

    private void BindResources(PageResources? next)
    {
        if (boundResources != null)
        {
            boundResources.Discovered -= QueueResourceOffer;
            boundResources.StatusChanged -= QueueFileStatus;
        }
        updateFileStatus = null;
        resourcePanel.Visibility = Visibility.Collapsed;
        resourcePanel.Children.Clear();
        boundResources = next;
        if (next != null)
        {
            next.Discovered += QueueResourceOffer;
            next.StatusChanged += QueueFileStatus;
        }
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
        if (resources.ShowAfterLoad)
        {
            resources.ShowAfterLoad = false;
            ShowResources();
            return;
        }
        foreach (var (address, kind) in resources.Files)
        {
            if (!resources.ReviewedHosts.Contains(address.IdnHost) && resources.Choice(address.IdnHost) == null &&
                (!resources.DefaultAllowed(address.IdnHost, kind, Appearance.AllowCssStylesheets) ||
                 kind == "CSS" && !runtime.Options.IsCssEnabled))
            { ShowResources(); return; }
        }
    }

    private string ResourceStatus(PageResources resources, Uri address, string kind)
    {
        if (!resources.Allows(address, kind, Appearance.AllowCssStylesheets)) return T("Not permitted");
        bool enabled = kind switch
        {
            "JS" => runtime.Options.IsScriptEnabled,
            "CSS" => runtime.Options.IsCssEnabled,
            "Image" => PageAppearance.ShowPageImages,
            "Video" => PageAppearance.ShowPageVideos,
            _ => false
        };
        if (!enabled) return "OFF";
        if (kind == "Video") return T("Load on play");
        return T(resources.Result(address, kind) ?? (kind == "JS" ? "Not run" : "Waiting"));
    }

    private void ShowResources()
    {
        var resources = boundResources;
        if (resources == null || resources != runtime.ActiveTab.Resources) { feedback.Text = T("No page open"); return; }
        var panel = resourcePanel;
        updateFileStatus = null;
        bool applying = false;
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
        header.Children.Add(Line(T("Allow and load turns on the required features for this page, including JS. Save to reuse on other pages. Videos load on play.")));
        var message = Line(runtime.Storage.Domains.LoadFailed ? T("Could not read saved permissions") : "");
        header.Children.Add(message);
        var choices = new Dictionary<string, ComboBox>();
        var groups = resources.Files.ToLookup(item => item.Address.IdnHost);
        var files = new StackPanel { Spacing = 8 };
        var hosts = groups.Select(group => group.Key)
            .OrderByDescending(host => resources.Choice(host) == null && groups[host].Any(item =>
                item.Kind == "Image" && !resources.DefaultAllowed(host, "Image", false)))
            .ThenBy(host => host).Union(runtime.Storage.Domains.Rules.Keys.Order());
        foreach (var host in hosts)
        {
            var group = groups[host].OrderBy(item => item.Kind).ThenBy(item => item.Address.AbsoluteUri).ToArray();
            var row = new StackPanel { Spacing = 4 };
            bool temporary = resources.HasTemporaryChoice(host);
            bool saved = runtime.Storage.Domains.Rules.ContainsKey(host);
            string state = temporary ? T("This page only") : saved ? T("Saved") : "";
            string kinds = string.Join(" · ", group.GroupBy(item => item.Kind).Select(items => T(items.Key) + " " + items.Count()));
            row.Children.Add(Line(host + "  ·  " + kinds + (state.Length > 0 ? "  ·  " + state : "")));
            var choice = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            choice.Items.Add(T("Default permissions"));
            choice.Items.Add(T("Allow domain"));
            choice.Items.Add(T("Block domain"));
            choice.SelectedIndex = resources.Choice(host) switch { true => 1, false => 2, _ => 0 };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(choice, host);
            choices.Add(host, choice);
            row.Children.Add(choice);
            if (group.Length != 0)
            {
                var load = new Button { Content = T(resources.Choice(host) == true ? "Load now" : "Allow and load"),
                    HorizontalAlignment = HorizontalAlignment.Stretch };
                RiskButton.Set(load);
                load.Click += async (_, _) => await ApplyAsync(false, host);
                row.Children.Add(load);
                choice.SelectionChanged += async (_, _) =>
                {
                    if (choice.SelectedIndex == 1 && resources.Choice(host) != true) await ApplyAsync(false, host);
                };
            }
            list.Children.Add(row);
            if (group.Length != 0) files.Children.Add(new TextBlock { Text = host, TextWrapping = TextWrapping.Wrap, FontSize = 16 });
            foreach (var (address, kind) in group)
            {
                var file = Line("");
                void Update() => file.Text = T(kind) + " (" + ResourceStatus(resources, address, kind) + ")  " + address.PathAndQuery;
                Update();
                updateFileStatus += Update;
                file.MaxLines = 3; file.TextTrimming = TextTrimming.CharacterEllipsis;
                ToolTipService.SetToolTip(file, address.AbsoluteUri);
                files.Children.Add(file);
            }
        }
        if (files.Children.Count != 0) list.Children.Add(files);
        if (list.Children.Count == 0) list.Children.Add(Line(T("No external files")));
        void Hide()
        {
            resources.ReviewedHosts.UnionWith(choices.Keys);
            panel.Visibility = Visibility.Collapsed;
        }
        async Task ApplyAsync(bool save, string? immediate = null)
        {
            if (applying || resources != runtime.ActiveTab.Resources || resources != boundResources) return;
            var changes = new Dictionary<string, bool?>();
            var reload = new HashSet<string>();
            foreach (var (host, control) in choices)
            {
                if (immediate != null && host != immediate) continue;
                bool? value = immediate != null ? true : control.SelectedIndex switch { 1 => true, 2 => false, _ => null };
                if (value != resources.Choice(host) || immediate != null) reload.Add(host);
                if (value != resources.Choice(host) || save && resources.HasTemporaryChoice(host)) changes[host] = value;
            }
            try { if (changes.Count != 0) resources.Apply(changes, save); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            { message.Text = T("Could not save permissions"); return; }
            if (reload.Count == 0 || !groups.Any(group => reload.Contains(group.Key))) { Hide(); return; }
            applying = true;
            message.Text = T("Loading");
            list.IsHitTestVisible = false;
            footer.IsHitTestVisible = false;
            var tab = runtime.ActiveTab;
            if (runtime.Options.IsCssEnabled) tab.ScrollOffset = await cssDocument.ReadScrollAsync() ?? tab.ScrollOffset;
            else { tab.ScrollOffset = scroll.VerticalOffset; tab.Zoom = scroll.ZoomFactor; }
            if (resources != runtime.ActiveTab.Resources || isClosing) return;
            var options = resources.EnableGranted(runtime.Options, Appearance, reload);
            bool reloadJs = options.IsScriptEnabled && resources.Files.Any(f => f.Kind == "JS" && reload.Contains(f.Address.IdnHost));
            resources.ShowAfterLoad = reload.Any(host => resources.Choice(host) == true);
            resources.ReviewedHosts.UnionWith(choices.Keys);
            if (options != runtime.Options || reloadJs)
            {
                await runtime.SetExecutionAsync(options, refreshScripts: reloadJs, fromPermission: true);
                if (resources == boundResources && runtime.Navigation.Snapshot.Phase != OperationPhase.Done)
                {
                    applying = false;
                    resources.ShowAfterLoad = false;
                    list.IsHitTestVisible = footer.IsHitTestVisible = true;
                    message.Text = T("Load failed") + " · " + runtime.Navigation.Snapshot.ErrorCode;
                }
            }
            else
            {
                displayedVersion = -1;
                RefreshPage();
            }
        }
        Button Add(string text, Action action)
        {
            var button = new Button { Content = T(text), Padding = new Thickness(8, 6, 8, 6) };
            button.Click += (_, _) => action();
            footer.Children.Add(button);
            return button;
        }
        var once = Add("Apply once", async () => await ApplyAsync(false));
        var save = Add("Save and apply", async () => await ApplyAsync(true));
        Add("Close", Hide);
        void UpdateRisk()
        {
            bool allows = choices.Values.Any(choice => choice.SelectedIndex == 1);
            RiskButton.Set(once, allows);
            RiskButton.Set(save, allows);
        }
        foreach (var choice in choices.Values)
        {
            RiskButton.Set(choice, choice.SelectedIndex == 1);
            choice.SelectionChanged += (_, _) => { RiskButton.Set(choice, choice.SelectedIndex == 1); UpdateRisk(); };
        }
        UpdateRisk();
        panel.Visibility = Visibility.Visible;
    }
}
