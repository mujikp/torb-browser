namespace TORB;

public sealed partial class BrowserForm
{
    private void SearchWeb()
    {
        try
        {
            _ = Navigate(BrowserInput.Search(address.Text).AbsoluteUri);
        }
        catch (InvalidDataException e) { status.Text = e.Message; }
    }
    private void RefreshBookmarkStar()
    {
        if (bookmarkStar != null)
            bookmarkStar.Text = page != null && bookmarks.Items.Any(x => x.Url == page.Url) ? "★" : "☆";
    }
    private void AddBookmark()
    {
        if (page == null)
        {
            status.Text = "登録するページを開いてください。";
            return;
        }
        try
        {
            bookmarks.Add(page.Title, new Uri(page.Url));
            RefreshBookmarkStar();
            status.Text = "お気に入りに登録しました。";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { status.Text = "お気に入りを保存できません。元のファイルは保持しています。"; }
    }
    private void ShowBookmarks(Control owner)
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false };
        ThemeMenu(menu);
        menu.Items.Add(new ToolStripMenuItem("このページをお気に入りに追加", null, (_, _) => AddBookmark()) { Enabled = page != null && !bookmarks.LoadFailed });
        menu.Items.Add(new ToolStripSeparator());
        if (bookmarks.LoadFailed)
            menu.Items.Add(new ToolStripMenuItem("お気に入りを読み込めません") { Enabled = false });
        else if (bookmarks.Items.Count == 0)
            menu.Items.Add(new ToolStripMenuItem("お気に入りはまだありません") { Enabled = false });
        foreach (var entry in bookmarks.Items)
        {
            var label = entry.Title.Replace("&", "&&").Replace('\r', ' ').Replace('\n', ' ');
            if (label.Length > 80)
                label = label[..80] + "…";
            menu.Items.Add(new ToolStripMenuItem(label, null, (_, _) => _ = Navigate(entry.Url)) { ToolTipText = entry.Url });
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("お気に入りを整理…", null, (_, _) => ManageBookmarks());
        menu.Closed += (_, _) => BeginInvoke(() => menu.Dispose());
        menu.Show(owner, new Point(0, owner.Height));
    }
    private void ManageBookmarks()
    {
        using var dialog = new Form { Text = "お気に入り", Width = 700, Height = 440, MinimumSize = new Size(500, 300), StartPosition = FormStartPosition.CenterParent, Font = Font, ShowIcon = false, MinimizeBox = false, MaximizeBox = false };
        var list = new ListBox { Dock = DockStyle.Fill, DisplayMember = nameof(Bookmark.Title), IntegralHeight = false };
        void Reload()
        {
            list.Items.Clear();
            list.Items.AddRange(bookmarks.Items.Cast<object>().ToArray());
        }
        Reload();
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 50, Padding = new Padding(8), FlowDirection = FlowDirection.RightToLeft };
        var close = new Button { Text = "閉じる", AutoSize = true, DialogResult = DialogResult.Cancel };
        var remove = new Button { Text = "選択した項目を削除", AutoSize = true, Enabled = !bookmarks.LoadFailed };
        remove.Click += (_, _) =>
        {
            if (list.SelectedItem is not Bookmark selected)
                return;
            try
            {
                bookmarks.Remove(selected.Url);
                Reload();
                RefreshBookmarkStar();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { MessageBox.Show(dialog, "お気に入りを保存できません。元のファイルは保持しています。", "TORB"); }
        };
        list.DoubleClick += (_, _) => { if (list.SelectedItem is Bookmark selected) { dialog.Close(); _ = Navigate(selected.Url); } };
        buttons.Controls.Add(close);
        buttons.Controls.Add(remove);
        dialog.CancelButton = close;
        dialog.Controls.Add(list);
        dialog.Controls.Add(buttons);
        dialog.ShowDialog(this);
    }
}
