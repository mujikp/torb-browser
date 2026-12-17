using System.Drawing.Text;
using System.Globalization;

namespace BaselineVersion;

using TORB;

public sealed partial class BrowserForm
{
    private readonly Color chrome = Color.FromArgb(245, 246, 248);
    private readonly Color ink = Color.FromArgb(35, 42, 51);
    private readonly List<Action> resetSettings = [];
    private Button ChromeButton(string text, Action action, int width = 42)
    {
        var button = new Button { Text = text, Width = width, Height = 34, FlatStyle = FlatStyle.Flat, BackColor = chrome, ForeColor = ink, Cursor = Cursors.Hand, Margin = new Padding(3, 0, 3, 0), UseVisualStyleBackColor = false, TabStop = true, Anchor = AnchorStyles.Left | AnchorStyles.Right };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(229, 232, 237);
        button.Click += (_, _) => action();
        return button;
    }
    private void BuildLayout()
    {
        BackColor = chrome;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = new Padding(0), Margin = new Padding(0) };
        layout.RowStyles.Add(new(SizeType.Absolute, 72));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Absolute, 30));
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 1, ColumnCount = 2, Margin = new Padding(0), Padding = new Padding(0) };
        body.RowStyles.Add(new(SizeType.Percent, 100));
        body.ColumnStyles.Add(new(SizeType.Percent, 100));
        body.ColumnStyles.Add(new(SizeType.Absolute, 0));
        var surface = new Panel { Dock = DockStyle.Fill, Padding = new Padding(42, 32, 42, 28), BackColor = Color.White, Margin = new Padding(0) };
        surface.Controls.Add(reader);
        reader.BackColor = Color.White;
        reader.MouseDown += (_, e) => mouseDown = e.Location;
        reader.MouseMove += (_, e) => { var link = LinkAt(e.Location); reader.Cursor = link == null ? Cursors.IBeam : Cursors.Hand; if (tip.GetToolTip(reader) != link) tip.SetToolTip(reader, link); };
        reader.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left && Math.Abs(mouseDown.X - e.X) + Math.Abs(mouseDown.Y - e.Y) < 4 && reader.SelectionLength == 0 && LinkAt(e.Location) is { } link) _ = Navigate(link); };
        var settings = BuildSettings();
        settings.Visible = false;
        var settingsOpen = false;
        body.Controls.Add(surface, 0, 0);
        body.Controls.Add(settings, 1, 0);
        var bar = new TableLayoutPanel { Name = "NavigationBar", Dock = DockStyle.Fill, RowCount = 1, ColumnCount = 8, Padding = new Padding(18, 12, 18, 12), Margin = new Padding(0) };
        // Default AutoSize rows inherit Panel's 100px preferred height and clip the toolbar.
        bar.RowStyles.Add(new(SizeType.Percent, 100));
        bar.GrowStyle = TableLayoutPanelGrowStyle.FixedSize;
        foreach (var width in new[] { 65, 42, 42 })
            bar.ColumnStyles.Add(new(SizeType.Absolute, width));
        bar.ColumnStyles.Add(new(SizeType.Percent, 100));
        foreach (var width in new[] { 80, 112, 42, 88 })
            bar.ColumnStyles.Add(new(SizeType.Absolute, width));
        bar.Controls.Add(new PictureBox { Name = "BrandLogo", Image = brandLogo, SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill, Margin = new Padding(0) }, 0, 0);
        bar.Controls.Add(ChromeButton("←", () => GoHistory(-1), 36), 1, 0);
        bar.Controls.Add(ChromeButton("→", () => GoHistory(1), 36), 2, 0);
        var addressFrame = new Panel { Name = "AddressFrame", BackColor = Color.White, Dock = DockStyle.Fill, Padding = new Padding(12, 13, 5, 10), Margin = new Padding(9, 0, 9, 0) };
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
        bar.Controls.Add(ChromeButton("×", () => loading?.Cancel(), 36), 6, 0);
        var display = ChromeButton("表示設定", () => { settingsOpen = !settingsOpen; settings.Visible = settingsOpen; body.ColumnStyles[1].Width = settingsOpen ? LogicalToDeviceUnits(322) : 0; }, 82);
        display.Name = "DisplaySettings";
        bar.Controls.Add(display, 7, 0);
        address.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; _ = Navigate(address.Text); } };
        status.Dock = DockStyle.Fill;
        status.AutoSize = false;
        status.TextAlign = ContentAlignment.MiddleLeft;
        status.Padding = new Padding(22, 0, 0, 0);
        status.ForeColor = Color.FromArgb(94, 103, 115);
        status.Font = new Font(Font.FontFamily, 9);
        layout.Controls.Add(bar, 0, 0);
        layout.Controls.Add(body, 0, 1);
        layout.Controls.Add(status, 0, 2);
        Controls.Add(layout);
    }
    private Panel BuildSettings()
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = chrome, AutoScroll = true, Padding = new Padding(22, 22, 20, 24), Margin = new Padding(0) };
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = new Padding(0) };
        grid.ColumnStyles.Add(new(SizeType.Absolute, 92));
        grid.ColumnStyles.Add(new(SizeType.Percent, 100));
        var row = 0;
        void Heading(string text)
        {
            var label = new Label { Text = text, AutoSize = true, Font = new Font(Font.FontFamily, 11, FontStyle.Bold), ForeColor = ink, Margin = new Padding(0, row == 0 ? 0 : 26, 0, 12) };
            grid.Controls.Add(label, 0, row++);
            grid.SetColumnSpan(label, 2);
        }
        void Row(string name, Control control)
        {
            var label = new Label { Text = name, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = ink, Margin = new Padding(0, 8, 6, 8) };
            control.Dock = DockStyle.Fill;
            control.Margin = new Padding(0, 3, 0, 6);
            grid.Controls.Add(label, 0, row);
            grid.Controls.Add(control, 1, row++);
        }
        Heading("表示設定");
        var note = new Label { Text = "変更した項目だけを上書きします。", AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, 0, 0, 16) };
        grid.Controls.Add(note, 0, row++);
        grid.SetColumnSpan(note, 2);
        var fonts = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
        fonts.Items.Add("標準");
        using (var installed = new InstalledFontCollection())
            fonts.Items.AddRange(installed.Families.Select(x => x.Name).Cast<object>().ToArray());
        fonts.SelectedIndex = 0;
        fonts.SelectedIndexChanged += (_, _) => { style.FontFamily = fonts.SelectedIndex == 0 ? null : fonts.Text; Render(); };
        resetSettings.Add(() => fonts.SelectedIndex = 0);
        Row("フォント", fonts);
        void Number(string name, string[] values, Action<decimal?> setter, decimal min, decimal max)
        {
            var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, FlatStyle = FlatStyle.Flat };
            box.Items.Add("標準");
            box.Items.AddRange(values);
            box.SelectedIndex = 0;
            box.TextChanged += (_, _) =>
            {
                if (box.Text == "標準")
                    setter(null);
                else if (decimal.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value >= min && value <= max)
                    setter(value);
                else
                    return;
                Render();
            };
            resetSettings.Add(() => box.SelectedIndex = 0);
            Row(name, box);
        }
        Number("文字サイズ", ["10", "12", "14", "16", "18", "24", "32"], x => style.FontSize = x, 8, 48);
        Number("字間（pt）", ["0", "0.5", "1", "1.5", "2", "3"], x => style.LetterSpacing = x, -1, 10);
        Number("行間（倍）", ["1", "1.2", "1.5", "1.7", "2", "2.5", "3"], x => style.LineHeight = x, 1, 4);
        Heading("色");
        void ColorRow(string name, Func<Color?> getter, Action<Color?> setter)
        {
            var group = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Height = 34, Margin = new Padding(0) };
            group.RowStyles.Add(new(SizeType.Percent, 100));
            group.ColumnStyles.Add(new(SizeType.Percent, 100));
            group.ColumnStyles.Add(new(SizeType.Absolute, 32));
            var choose = ChromeButton("標準", () => { }, 130);
            choose.BackColor = Color.White;
            choose.Dock = DockStyle.Fill;
            void Update()
            {
                choose.Text = getter() is { } c ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : "標準";
                choose.ForeColor = getter() ?? ink;
            }
            choose.Click += (_, _) => { using var dialog = new ColorDialog { Color = getter() ?? Color.Black, FullOpen = true }; if (dialog.ShowDialog(this) == DialogResult.OK) { setter(dialog.Color); Update(); Render(); } };
            var reset = ChromeButton("↺", () => { setter(null); Update(); Render(); }, 28);
            tip.SetToolTip(reset, "標準に戻す");
            resetSettings.Add(() => { setter(null); Update(); });
            group.Controls.Add(choose, 0, 0);
            group.Controls.Add(reset, 1, 0);
            Row(name, group);
        }
        ColorRow("本文", () => style.TextColor, x => style.TextColor = x);
        ColorRow("背景", () => style.Background, x => style.Background = x);
        ColorRow("強調", () => style.StrongColor, x => style.StrongColor = x);
        ColorRow("リンク", () => style.LinkColor, x => style.LinkColor = x);
        Heading("見出しの色");
        for (var i = 0; i < 6; i++)
        {
            var at = i;
            ColorRow($"見出し {i + 1}", () => style.HeadingColors[at], x => style.HeadingColors[at] = x);
        }
        var allReset = ChromeButton("すべて標準に戻す", () => { foreach (var reset in resetSettings) reset(); Render(); }, 255);
        allReset.Dock = DockStyle.Fill;
        allReset.Margin = new Padding(0, 24, 0, 0);
        grid.Controls.Add(allReset, 0, row++);
        grid.SetColumnSpan(allReset, 2);
        var clear = ChromeButton("閲覧内容を消去", () => { loading?.Cancel(); history.Clear(); historyIndex = -1; address.Clear(); page = null; rendered = null; reader.Clear(); Text = "TORB"; status.Text = "閲覧内容を消去しました。"; }, 255);
        clear.Dock = DockStyle.Fill;
        clear.Margin = new Padding(0, 10, 0, 0);
        grid.Controls.Add(clear, 0, row++);
        grid.SetColumnSpan(clear, 2);
        panel.Controls.Add(grid);
        return panel;
    }
}
