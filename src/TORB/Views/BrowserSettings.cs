using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
namespace TORB;

public sealed partial class BrowserForm
{
    private void ChangeAppearance(Func<AppearanceSettings, AppearanceSettings> change)
    {
        try
        {
            var previous = appearance.Current;
            appearance.Save(change(previous));
            var current = appearance.Current;
            if (previous.BackgroundFile != current.BackgroundFile || previous.SlideshowFolder != current.SlideshowFolder || previous.VideoFolder != current.VideoFolder || previous.VideoFile != current.VideoFile || previous.RandomOrder != current.RandomOrder)
                ReloadBackground();
            ApplyAppearance();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { status.Text = e.Message; }
    }
    private void ChooseBackground()
    {
        using var picker = new OpenFileDialog { Title = "背景画像を選ぶ", Filter = "画像（PNG・JPEG）|*.png;*.jpg;*.jpeg", CheckFileExists = true, Multiselect = false };
        if (picker.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            using var image = DecodeBackground(picker.FileName);
            using var data = new MemoryStream();
            image.Save(data, ImageFormat.Png);
            appearance.ImportPng(data.ToArray());
            ReloadBackground();
            ApplyAppearance();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) { status.Text = "背景画像を取り込めません。" + e.Message; }
    }
    private void ChooseVideoFile()
    {
        using var picker = new OpenFileDialog { Title = "背景の動画ファイルを選ぶ", Filter = "動画|*.mp4;*.m4v;*.mov;*.mkv;*.webm;*.avi;*.wmv", CheckFileExists = true, Multiselect = false };
        if (picker.ShowDialog(this) != DialogResult.OK)
            return;
        ChangeAppearance(value => value with { BackgroundFile = null, SlideshowFolder = null, VideoFolder = null, VideoFile = picker.FileName, ShowBackgroundVideos = true });
    }
    private void ChooseFolder(bool video)
    {
        using var picker = new FolderBrowserDialog { Description = video ? "動画フォルダを選ぶ" : "画像フォルダを選ぶ", UseDescriptionForTitle = true };
        if (picker.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            var files = MediaFiles.List(picker.SelectedPath, video);
            if (files.Length == 0)
                throw new InvalidDataException("対応するファイルがありません。");

            if (!video)
            {
                bool readable = false;
                foreach (var file in files)
                {
                    try
                    {
                        using var sample = DecodeBackground(file);
                        readable = true;
                        break;
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
                }
                if (!readable)
                    throw new InvalidDataException("読める背景画像がありません。");
            }
            ChangeAppearance(x => x with { SlideshowFolder = video ? null : picker.SelectedPath, VideoFolder = video ? picker.SelectedPath : null, VideoFile = null, ShowBackgroundVideos = video || x.ShowBackgroundVideos, ShowBackgroundImages = !video || x.ShowBackgroundImages });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) { status.Text = e.Message; }
    }
    private void BuildAppearanceSettings(TableLayoutPanel grid, ref int row)
    {
        var settingsRow = row;
        void Full(Control c)
        {
            c.Dock = DockStyle.Fill;
            c.Margin = new Padding(0, 4, 0, 6);
            grid.Controls.Add(c, 0, settingsRow++);
            grid.SetColumnSpan(c, 2);
        }
        var heading = new BackdropTableLayoutPanel { ColumnCount = 2, AutoSize = true };
        heading.ColumnStyles.Add(new(SizeType.Percent, 100));
        heading.ColumnStyles.Add(new(SizeType.Absolute, 68));
        heading.Controls.Add(new BackdropLabel { Text = "設定 · TORB 0.2.2", AutoSize = true, Anchor = AnchorStyles.Left, Font = new Font(Font, FontStyle.Bold) }, 0, 0);
        var close = ChromeButton("閉じる", () => SetSettingsOpen(false), 64);
        close.Name = "CloseSettings";
        close.AccessibleName = "設定を閉じる";
        heading.Controls.Add(close, 1, 0);
        tip.SetToolTip(close, "設定を閉じる");
        Full(heading);
        var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Name = "AppearanceMode" };
        mode.Items.AddRange(["明るい", "暗い（ダークモード）", "セピア"]);
        mode.SelectedIndex = appearance.Current.Mode == "dark" ? 1 : appearance.Current.Mode == "sepia" ? 2 : 0;
        mode.SelectedIndexChanged += (_, _) => ChangeAppearance(x => x with { Mode = mode.SelectedIndex == 1 ? "dark" : mode.SelectedIndex == 2 ? "sepia" : "light" });
        Full(mode);
        Full(ChromeButton("背景画像を選ぶ", ChooseBackground, 250));
        Full(ChromeButton("画像フォルダを選ぶ", () => ChooseFolder(false), 250));
        Full(ChromeButton("動画ファイルを選ぶ", ChooseVideoFile, 250));
        Full(ChromeButton("動画フォルダを選ぶ", () => ChooseFolder(true), 250));
        Full(ChromeButton("背景を解除", () => ChangeAppearance(x => x with { BackgroundFile = null, SlideshowFolder = null, VideoFolder = null, VideoFile = null }), 250));
        var random = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        random.Items.AddRange(["順番に再生", "ランダム再生"]);
        random.SelectedIndex = appearance.Current.RandomOrder ? 1 : 0;
        random.SelectedIndexChanged += (_, _) => ChangeAppearance(x => x with { RandomOrder = random.SelectedIndex == 1 });
        Full(random);
        void Number(string title, decimal value, decimal min, decimal max, decimal step, Action<decimal> change)
        {
            Full(new BackdropLabel { Text = title, AutoSize = true });
            var number = new NumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = 1, Increment = step, Value = value };
            number.ValueChanged += (_, _) => change(number.Value);
            Full(number);
        }
        Number("画像の表示秒数", (decimal)appearance.Current.HoldSeconds, 1, 3600, 1, v => ChangeAppearance(x => x with { HoldSeconds = (double)v }));
        Number("クロスフェード秒数", (decimal)appearance.Current.FadeSeconds, .1m, 30, .1m, v => ChangeAppearance(x => x with { FadeSeconds = (double)v }));
        Number("文字縁取り・メニュー下地（%）", (decimal)(appearance.Current.MenuOpacity * 100), 0, 98, 1, v => ChangeAppearance(x => x with { MenuOpacity = (double)v / 100 }));
        Full(new BackdropLabel { Text = "背景の画像・動画は端末内で再生します。背景音は上部のワンタッチボタンで切り替えられます。", AutoSize = true, MaximumSize = new Size(275, 0) });
        Full(new BackdropLabel { Text = "接続", AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        Button? connection = null;
        connection = ChromeButton("接続方式を選ぶ", () => ShowConnectionMenu(connection!), 250);
        Full(connection);
        Full(new BackdropLabel { Text = "HTTPSで接続します。HTTP参照を検出した場合は内容を確認して表示を選べます。Cookieは送信・保存しません。", AutoSize = true, MaximumSize = new Size(275, 0) });
        Full(new BackdropLabel { Text = "サイト別のタグ指定", AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        rulePreview = new BackdropLabel { Text = "ページを開くとサイト名と保存対象を確認できます。", AutoSize = true, MaximumSize = new Size(295, 0), Name = "CurrentSiteRulePreview" };
        Full(rulePreview);
        Full(new BackdropLabel { Text = "保存するもの：サイト名・ドメイン・要素の指定。本文やHTMLはこの設定へ保存しません。次回は同じドメインで選択範囲だけを表示します。", AutoSize = true, MaximumSize = new Size(295, 0) });
        saveRuleButton = ChromeButton("この表示範囲をサイトに保存", SaveSelectedSection, 250);
        saveRuleButton.Name = "SaveCurrentSiteRule";
        saveRuleButton.Enabled = false;
        Full(saveRuleButton);
        savedRuleCount = new BackdropLabel { AutoSize = true, Name = "SavedRuleCount" };
        Full(savedRuleCount);
        ruleList = new ListBox { Height = 100, IntegralHeight = false, Name = "SavedSiteRules" };
        Full(ruleList);
        ReloadRuleList();
        removeRuleButton = ChromeButton("選択した保存指定を解除", () => { if (ruleList.SelectedItem is RuleDisplay selected) try { siteRules.Remove(selected.Rule.Domain); ReloadRuleList(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { status.Text = e.Message; } }, 250);
        removeRuleButton.Name = "RemoveSavedSiteRule";
        removeRuleButton.Enabled = false;
        Full(removeRuleButton);
        ruleList.SelectedIndexChanged += (_, _) => removeRuleButton.Enabled = ruleList.SelectedItem is RuleDisplay;

        row = settingsRow;
    }
    private Panel BuildSettings()
    {
        var panel = new BackdropPanel { SurfaceOpacity = .22, Name = "SettingsPanel", Dock = DockStyle.Fill, BackColor = chrome, AutoScroll = true, Padding = new Padding(22, 22, 20, 24), Margin = new Padding(0) };
        var grid = new BackdropTableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = new Padding(0) };
        grid.ColumnStyles.Add(new(SizeType.Absolute, 92));
        grid.ColumnStyles.Add(new(SizeType.Percent, 100));
        var row = 0;
        void Heading(string text)
        {
            var label = new BackdropLabel { Text = text, AutoSize = true, Font = new Font(Font.FontFamily, 11, FontStyle.Bold), ForeColor = ink, Margin = new Padding(0, row == 0 ? 0 : 26, 0, 12) };
            grid.Controls.Add(label, 0, row++);
            grid.SetColumnSpan(label, 2);
        }
        void Row(string name, Control control)
        {
            var label = new BackdropLabel { Text = name, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = ink, Margin = new Padding(0, 8, 6, 8) };
            control.Dock = DockStyle.Fill;
            control.Margin = new Padding(0, 3, 0, 6);
            grid.Controls.Add(label, 0, row);
            grid.Controls.Add(control, 1, row++);
        }
        BuildAppearanceSettings(grid, ref row);
        Heading("読書表示");
        var note = new BackdropLabel { Text = "変更した項目だけを上書きします。", AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, 0, 0, 16) };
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
            var group = new BackdropTableLayoutPanel { ColumnCount = 2, RowCount = 1, Height = 34, Margin = new Padding(0) };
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
        var clear = ChromeButton("閲覧内容を消去", () => { StopNavigation(); RetirePageMedia(); history.Clear(); historyIndex = -1; address.Clear(); page = null; capturedPage = null; RestoreExecutionFlags(); rendered = null; reader.SetLinks([]); reader.Clear(); UpdateTagOutline(); SetFeedback("消去完了", Color.DimGray); Text = "TORB"; status.Text = "閲覧内容を消去しました。"; }, 255);
        clear.Dock = DockStyle.Fill;
        clear.Margin = new Padding(0, 10, 0, 0);
        grid.Controls.Add(clear, 0, row++);
        grid.SetColumnSpan(clear, 2);
        panel.Controls.Add(grid);
        return panel;
    }
}
