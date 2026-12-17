namespace TORB;

public sealed partial class BrowserForm
{
    private readonly FlowLayoutPanel pageTools = new BackdropFlowLayoutPanel { Name = "PageTools", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
    private readonly FlowLayoutPanel backgroundTools = new BackdropFlowLayoutPanel { Name = "BackgroundTools", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
    private Button? pageToolsTab, backgroundToolsTab, siteToolsTab, priorityButton;
    private int selectedToolTab;
    private Control BuildToolTabs(Control feedback)
    {
        var header = new BackdropFlowLayoutPanel { Name = "ReaderToolTabs", Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Padding = new Padding(10, 2, 10, 2), Margin = Padding.Empty };
        pageToolsTab = ChromeButton("ページ", () => SelectToolTab(false), 64);
        backgroundToolsTab = ChromeButton("背景", () => SelectToolTab(true), 64);
        siteToolsTab = ChromeButton("サイト", () => SelectToolPanel(2), 64);
        siteToolsTab.Name = "SiteToolsTab";
        pageToolsTab.Name = "PageToolsTab";
        backgroundToolsTab.Name = "BackgroundToolsTab";
        foreach (var tab in new[] { pageToolsTab, backgroundToolsTab, siteToolsTab })
        {
            tab.AccessibleRole = AccessibleRole.PageTab;
            tab.KeyDown += (_, e) =>
            {
                if (e.KeyCode is not (Keys.Left or Keys.Right))
                    return;
                SelectToolPanel((selectedToolTab + (e.KeyCode == Keys.Right ? 1 : 2)) % 3);
                new[] { pageToolsTab, backgroundToolsTab, siteToolsTab }[selectedToolTab].Focus();
                e.Handled = true;
            };
        }
        priorityButton = ChromeButton("背景を優先", () =>
        {
            backgroundPriority = !backgroundPriority;
            reader.Visible = !backgroundPriority;
            RefreshPriorityButton();
            UpdatePageVideoPositions();
            InvalidateBackdrop();
        }, 102);
        priorityButton.Name = "ToggleReadingPriority";
        tip.SetToolTip(priorityButton, "本文と背景のどちらを見やすくするか切り替えます。");
        header.Controls.Add(pageToolsTab);
        header.Controls.Add(backgroundToolsTab);
        header.Controls.Add(siteToolsTab);
        header.Controls.Add(priorityButton);
        header.Controls.Add(feedback);
        SelectToolTab(false);
        return header;
    }
    private void SelectToolTab(bool isBackground) => SelectToolPanel(isBackground ? 1 : 0);
    private void SelectToolPanel(int selected)
    {
        selectedToolTab = selected;
        var panels = new[] { pageTools, backgroundTools, siteTools };
        var buttons = new[] { pageToolsTab, backgroundToolsTab, siteToolsTab };
        for (int index = 0; index < panels.Length; index++)
        {
            panels[index].Visible = index == selected;
            if (buttons[index] is BackdropButton button)
            {
                button.IsSelectedTab = index == selected;
                button.Invalidate();
            }
        }
        tags.PerformLayout();
    }
    private void RefreshPriorityButton()
    {
        if (priorityButton == null)
            return;
        priorityButton.Text = backgroundPriority ? "本文を優先" : "背景を優先";
        priorityButton.Enabled = appearance.Current.BackgroundFile != null || appearance.Current.SlideshowFolder != null || appearance.Current.VideoFile != null || appearance.Current.VideoFolder != null;
    }
    private void BuildToolPanels()
    {
        if (tags.Controls.Count > 0)
            return;
        Button? scope = null;
        scope = ChromeButton("読む範囲 ▾", () => ShowReadingScopeMenu(scope!), 102);
        scope.Name = "SelectReadingScope";
        tip.SetToolTip(scope, "タグ目次から、ページのどの部分を読むか選びます。保存は設定から行います。");
        pageTools.Controls.Add(scope);
        pageTools.Controls.Add(ChromeButton("コードビュー", ShowCodeView, 94));
        AddPageMediaControls();
        AddBackgroundControls();
        BuildPageExecutionControls();
        tags.Controls.Add(pageTools);
        tags.Controls.Add(backgroundTools);
        tags.Controls.Add(siteTools);
        SelectToolPanel(selectedToolTab);
    }
    private void ShowReadingScopeMenu(Control owner)
    {
        var menu = new ContextMenuStrip { Name = "ReadingScopeMenu", ShowImageMargin = false };
        ThemeMenu(menu);
        var sourceUrl = page?.Url;
        var sourceHtml = page?.SourceHtml;
        menu.Items.Add(new ToolStripMenuItem("ページ全体を表示", null, (_, _) => { if (page?.Url == sourceUrl) SelectSection(null); }) { Enabled = page != null, Checked = page?.SelectedSelector == null });
        if (sourceHtml != null)
            foreach (var section in PageSections.Outline(sourceHtml))
                menu.Items.Add(new ToolStripMenuItem(new string(' ', Math.Min(12, section.Depth) * 2) + section.Label.Replace("&", "&&"), null, (_, _) => { if (page?.Url == sourceUrl && page?.SourceHtml == sourceHtml) SelectSection(section.Selector); }));
        menu.Closed += (_, _) => BeginInvoke(() => menu.Dispose());
        menu.Show(owner, new Point(0, owner.Height));
    }
}
