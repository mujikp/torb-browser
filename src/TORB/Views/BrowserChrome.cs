
namespace TORB;

public sealed partial class BrowserForm
{
    private readonly Color chrome = Color.FromArgb(245, 246, 248);
    private readonly Color ink = Color.FromArgb(35, 42, 51);
    private readonly List<Action> resetSettings = [];
    private Panel? settingsPanel;
    private TableLayoutPanel? contentLayout;
    private bool isSettingsOpen;
    private void SetSettingsOpen(bool isOpen)
    {
        if (settingsPanel == null || contentLayout == null) return;
        isSettingsOpen = isOpen;
        settingsPanel.Visible = isOpen;
        contentLayout.ColumnStyles[1].Width = isOpen ? LogicalToDeviceUnits(370) : 0;
    }
    private Button ChromeButton(string text, Action action, int width = 42)
    {
        var button = new BackdropButton { Text = text, Width = width, Height = 30, FlatStyle = FlatStyle.Flat, BackColor = appearanceInitialized ? Palette.Chrome : chrome, ForeColor = appearanceInitialized ? Palette.Text : ink, Cursor = Cursors.Hand, Margin = new Padding(3, 0, 3, 0), UseVisualStyleBackColor = false, TabStop = true, Anchor = AnchorStyles.Left | AnchorStyles.Right };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = appearanceInitialized ? Palette.Selection : Color.FromArgb(229, 232, 237);
        button.Click += (_, _) => action();
        return button;
    }
    private void BuildLayout()
    {
        BackColor = chrome;
        var layout = new BackdropTableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new Padding(0), Margin = new Padding(0) };
        layout.RowStyles.Add(new(SizeType.Absolute, 58));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Absolute, 24));
        var body = new BackdropTableLayoutPanel { Dock = DockStyle.Fill, RowCount = 1, ColumnCount = 2, Margin = new Padding(0), Padding = new Padding(0) };
        body.RowStyles.Add(new(SizeType.Percent, 100));
        body.ColumnStyles.Add(new(SizeType.Percent, 100));
        body.ColumnStyles.Add(new(SizeType.Absolute, 0));
        var surface = new BackdropPanel { Dock = DockStyle.Fill, Padding = new Padding(42, 32, 42, 28), BackColor = Color.White, Margin = new Padding(0) };
        surface.Controls.Add(reader);
        reader.BackColor = Color.White;
        reader.LinkActivated += link => _ = Navigate(link);
        reader.LinkHovered += link => tip.SetToolTip(reader, link);
        reader.StopRequested += StopNavigation;
        contentLayout = body;
        var settings = BuildSettings();
        settingsPanel = settings;
        settings.Visible = false;
        var reading = new BackdropPanel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        reading.Controls.Add(surface);
        reading.Controls.Add(tags);
        body.Controls.Add(reading, 0, 0);
        body.Controls.Add(settings, 1, 0);
        var bar = new BackdropTableLayoutPanel { Name = "NavigationBar", Dock = DockStyle.Fill, RowCount = 1, ColumnCount = 9, Padding = new Padding(14, 8, 14, 8), Margin = new Padding(0) };
        // Default AutoSize rows inherit Panel's 100px preferred height and clip the toolbar.
        bar.RowStyles.Add(new(SizeType.Percent, 100));
        bar.GrowStyle = TableLayoutPanelGrowStyle.FixedSize;
        foreach (var width in new[] { 52, 36, 36 })
            bar.ColumnStyles.Add(new(SizeType.Absolute, width));
        bar.ColumnStyles.Add(new(SizeType.Percent, 100));
        foreach (var width in new[] { 80, 112, 42, 88, 112 })
            bar.ColumnStyles.Add(new(SizeType.Absolute, width));
        bar.Controls.Add(new BackdropPictureBox { Name = "BrandLogo", IsLogoTransparent = true, Image = brandLogo, SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill, Margin = new Padding(0) }, 0, 0);
        bar.Controls.Add(ChromeButton("←", () => GoHistory(-1), 36), 1, 0);
        bar.Controls.Add(ChromeButton("→", () => GoHistory(1), 36), 2, 0);
        var addressFrame = new BackdropPanel { Name = "AddressFrame", BackColor = Color.White, Dock = DockStyle.Fill, Padding = new Padding(10, 10, 5, 8), Margin = new Padding(9, 0, 9, 0) };
        address.BorderStyle = BorderStyle.None;
        address.Dock = DockStyle.Fill;
        address.BackColor = Color.White;
        address.ForeColor = ink;
        bookmarkStar = ChromeButton("☆", AddBookmark, 28);
        bookmarkStar.Name = "AddBookmark";
        bookmarkStar.BackColor = Color.White;
        bookmarkStar.Dock = DockStyle.Right;
        bookmarkStar.Height = 25;
        tip.SetToolTip(bookmarkStar, "このページをお気に入りに追加");
        addressFrame.Controls.Add(address);
        addressFrame.Controls.Add(bookmarkStar);
        bar.Controls.Add(addressFrame, 3, 0);
        var search = ChromeButton("検索", SearchWeb, 74);
        search.Name = "WebSearch";
        tip.SetToolTip(search, "DuckDuckGo Liteで検索");
        bar.Controls.Add(search, 4, 0);
        Button? favorites = null;
        favorites = ChromeButton("お気に入り ▾", () => ShowBookmarks(favorites!), 106);
        favorites.Name = "BookmarksMenu";
        bar.Controls.Add(favorites, 5, 0);
        stopButton = ChromeButton("■", StopNavigation, 36);
        stopButton.Name = "StopLoading";
        stopButton.Enabled = false;
        tip.SetToolTip(stopButton, "読み込みを中止（Esc）");
        bar.Controls.Add(stopButton, 6, 0);
        var display = ChromeButton("設定", () => SetSettingsOpen(!isSettingsOpen), 82);
        display.Name = "DisplaySettings";
        bar.Controls.Add(display, 7, 0);
        connectionButton = ChromeButton("通常接続 ▾", () => ShowConnectionMenu(connectionButton!), 106);
        connectionButton.Name = "ConnectionMode";
        tip.SetToolTip(connectionButton, "通常接続 / Tor接続を選択");
        bar.Controls.Add(connectionButton, 8, 0);
        address.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; _ = Navigate(address.Text); } };
        status.Dock = DockStyle.Fill;
        status.AutoSize = false;
        status.TextAlign = ContentAlignment.MiddleLeft;
        status.Padding = new Padding(22, 0, 0, 0);
        status.ForeColor = Color.FromArgb(94, 103, 115);
        status.Font = new Font(Font.FontFamily, 9);
        var feedback = new BackdropFlowLayoutPanel { Name = "LoadingFeedback", SurfaceOpacity = .20, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Left, WrapContents = false, Padding = new Padding(6, 2, 6, 2), Margin = new Padding(10, 0, 0, 0), MaximumSize = new Size(420, 0) };
        stateBadge.Dock = DockStyle.None; stateBadge.AutoSize = true; stateBadge.Margin = new Padding(0, 2, 8, 0);
        activityText.Dock = DockStyle.None; activityText.AutoSize = true; activityText.MaximumSize = new Size(300, 0); activityText.Margin = new Padding(0, 2, 0, 0);
        activityText.TextAlign = ContentAlignment.MiddleLeft;
        progress.Visible = false; progress.Width = 0; progress.Style = ProgressBarStyle.Marquee; progress.MarqueeAnimationSpeed = 0;
        feedback.Controls.Add(stateBadge);
        feedback.Controls.Add(activityText);
        layout.Controls.Add(bar, 0, 0);
        layout.Controls.Add(BuildToolTabs(feedback), 0, 1);
        layout.Controls.Add(body, 0, 2);
        layout.Controls.Add(status, 0, 3);
        Controls.Add(layout);
    }
}
