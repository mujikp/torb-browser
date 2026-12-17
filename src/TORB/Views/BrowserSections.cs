namespace TORB;

public sealed partial class BrowserForm
{
    private Button? saveRuleButton, removeRuleButton;
    private Label? savedRuleCount;
    private sealed record RuleDisplay(SiteRule Rule)
    {
        public override string ToString() => (string.IsNullOrWhiteSpace(Rule.SiteName) || Rule.SiteName == Rule.Domain ? Rule.Domain : Rule.SiteName + "（" + Rule.Domain + "）") + " — " + (Rule.TargetLabel ?? "保存済みの要素指定");
    }
    private void ReloadRuleList()
    {
        if (ruleList == null)
            return;
        ruleList.Items.Clear();
        ruleList.Items.AddRange(siteRules.Items.Select(x => new RuleDisplay(x)).Cast<object>().ToArray());
        ruleList.Visible = ruleList.Items.Count > 0;
        if (removeRuleButton != null)
            removeRuleButton.Enabled = false;
        if (savedRuleCount != null)
            savedRuleCount.Text = ruleList.Items.Count == 0 ? "保存済みの指定はありません。" : $"保存済み：{ruleList.Items.Count}件（サイト名・ドメイン・範囲）";
    }
    private void SaveSelectedSection()
    {
        if (page?.SelectedSelector is not { } selector)
        {
            status.Text = "先にタグ目次から保存する範囲を選んでください。";
            return;
        }
        try
        {
            siteRules.Save(new Uri(page.Url), selector, page.SiteName, page.SelectedLabel);
            ReloadRuleList();
            status.Text = $"{page.SiteName ?? new Uri(page.Url).IdnHost}（{new Uri(page.Url).IdnHost}）の表示範囲を保存しました。";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { status.Text = e.Message; }
    }
    private void UpdateTagOutline()
    {
        if (rulePreview != null)
            rulePreview.Text = page == null ? "ページを開くとサイト名と保存対象を確認できます。" : "サイト名：" + (page.SiteName ?? new Uri(page.Url).IdnHost) + "\nドメイン：" + new Uri(page.Url).IdnHost + "\n現在の範囲：" + (page.SelectedLabel ?? "ページ全体") + (page.SelectedSelector == null ? "\nタグ目次かコードビューで保存する範囲を選んでください。" : "\n保存すると、このドメインで次回からこの範囲だけを表示します。");
        if (saveRuleButton != null)
            saveRuleButton.Enabled = page?.SelectedSelector != null && !siteRules.LoadFailed;
        BuildToolPanels();
        RefreshBackgroundControls();
        RefreshPageMediaControls();
        RefreshPriorityButton();
        RefreshPageExecutionControls();
    }

    private void SelectSection(string? selector)
    {
        if (page == null)
            return;
        try
        {
            page = PageSections.Select(page, selector);
            Render();
            _ = RefreshCurrentPageMediaAsync();
            status.Text = page.SectionNotice ?? (selector == null ? "ページ全体を表示しています。" : "指定タグだけを表示中。保存は設定画面から行えます。");
        }
        catch (InvalidDataException e) { status.Text = e.Message; }
    }
    private void ShowCodeView()
    {
        if (page?.SourceHtml is not { } source)
        {
            status.Text = "先にページを開いてください。";
            return;
        }
        var sourceUrl = page.Url;
        using var dialog = new Form { Text = "コードビュー · HTMLを選択", Width = 980, Height = 700, StartPosition = FormStartPosition.CenterParent, BackColor = Palette.Chrome, ForeColor = Palette.Text };
        var code = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Font = new Font("Consolas", 10), Text = source, BackColor = Palette.Surface, ForeColor = Palette.Text };
        var select = new BackdropButton { Text = "選択位置のタグだけを表示", Dock = DockStyle.Bottom, Height = 42, BackColor = Palette.Chrome, ForeColor = Palette.Text };
        select.Click += (_, _) =>
        {
            if (page?.Url != sourceUrl || page?.SourceHtml != source)
            {
                select.Text = "ページが更新されました。開き直してください。";
                return;
            }
            var section = PageSections.FromSourceSelection(code.Text, code.SelectionStart, code.SelectionLength);
            if (section == null)
                return;
            SelectSection(section.Selector);
            dialog.Close();
        };
        dialog.Controls.Add(code);
        dialog.Controls.Add(select);
        dialog.ShowDialog(this);
    }
}
