namespace TORB;

public sealed partial class BrowserForm
{
    private bool isPageCssEnabled, isPageScriptEnabled;
    private TextPage? capturedPage;
    private Button? pageCssToggle, pageScriptToggle;
    private readonly FlowLayoutPanel siteTools = new BackdropFlowLayoutPanel { Name = "SiteTools", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
    private void BuildPageExecutionControls()
    {
        pageCssToggle = ChromeButton("CSS OFF", () => _ = TogglePageExecutionAsync(false), 86);
        pageScriptToggle = ChromeButton("JS OFF", () => _ = TogglePageExecutionAsync(true), 86);
        pageCssToggle.Name = "TogglePageCss";
        pageScriptToggle.Name = "TogglePageScripts";
        tip.SetToolTip(pageCssToggle, "ページ内CSSの文字装飾を適用します。外部CSS・画像・フォントの追加取得や重ね合わせは許可しません。ページ画像は読込済みのものだけ表示します。");
        tip.SetToolTip(pageScriptToggle, "ページ内JSで作られた本文を表示します。外部スクリプト・追加通信・Cookie・タイマーは許可しません。再起動するとOFFです。");
        siteTools.Controls.Add(pageCssToggle);
        siteTools.Controls.Add(pageScriptToggle);
        siteTools.Controls.Add(new BackdropLabel { AutoSize = true, Text = "制限付き・外部通信なし", Padding = new Padding(7, 6, 0, 0) });
        RefreshPageExecutionControls();
    }
    private void RefreshPageExecutionControls()
    {
        if (pageCssToggle == null || pageScriptToggle == null)
            return;
        pageCssToggle.Text = "CSS " + (isPageCssEnabled ? "ON" : "OFF");
        pageScriptToggle.Text = "JS " + (isPageScriptEnabled ? "ON" : "OFF");
        pageCssToggle.Enabled = pageScriptToggle.Enabled = page?.SourceHtml != null;
    }
    private async Task<TextPage?> PrepareExecutionPageAsync(TextPage source, PageExecutionOptions options, CancellationToken token, Func<bool> isCurrent)
    {
        if (source.SourceHtml == null || !options.IsCssEnabled && !options.IsScriptEnabled && !source.IsCssEnabled && !source.IsScriptEnabled)
            return source;
        try
        {
            return await Task.Run(() => PageExecution.PrepareAsync(source, options, token), token);
        }
        catch (HttpReferenceReviewRequiredException review)
        {
            token.ThrowIfCancellationRequested();
            if (IsDisposed || !isCurrent())
                return null;
            if (!ConfirmHttpReferences(review))
                return null;
            token.ThrowIfCancellationRequested();
            if (IsDisposed || !isCurrent())
                return null;
            return PageExecution.ApplyReviewed(review.ApproveCurrentPage(), source, options);
        }
    }
    private async Task TogglePageExecutionAsync(bool isScript)
    {
        if (page?.SourceHtml == null || capturedPage == null)
            return;
        CancelPageMediaRequests();
        loading?.Cancel();
        if (isScript)
            isPageScriptEnabled = !isPageScriptEnabled;
        else
            isPageCssEnabled = !isPageCssEnabled;
        var options = new PageExecutionOptions(isPageCssEnabled, isPageScriptEnabled);
        var source = isScript ? capturedPage with
        {
            SelectedSelector = page.SelectedSelector
        } : page;
        var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        loading = request;
        RefreshPageExecutionControls();
        navigationTimer.Restart();
        feedbackTimer.Start();
        SetFeedback("読み込み中… ページ内の表示設定を適用しています", Palette.Text);
        if (stopButton != null)
            stopButton.Enabled = true;
        try
        {
            var result = await PrepareExecutionPageAsync(source, options, request.Token, () => loading == request);
            request.Token.ThrowIfCancellationRequested();
            if (IsDisposed || loading != request)
                return;
            if (result == null)
            {
                RestoreExecutionFlags();
                SetFeedback("遮断 · ユーザーが表示を中止しました", Color.DarkOrange);
                return;
            }
            page = result;
            Render();
            _ = RefreshCurrentPageMediaAsync();
            Text = string.IsNullOrEmpty(page.Title) ? "TORB" : page.Title + " · TORB";
            SetFeedback("読み込み完了 · ページ内の表示設定を適用しました", Palette.Text);
        }
        catch (OperationCanceledException) { if (loading == request) RestoreExecutionFlags(); }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException) { if (loading == request) { RestoreExecutionFlags(); SetFeedback("読み込み失敗 · " + error.Message, Color.Firebrick); } }
        finally { if (loading == request) { loading = null; feedbackTimer.Stop(); if (stopButton != null) stopButton.Enabled = false; RefreshPageExecutionControls(); } request.Dispose(); }
    }
    private void RestoreExecutionFlags()
    {
        isPageCssEnabled = page?.IsCssEnabled ?? false;
        isPageScriptEnabled = page?.IsScriptEnabled ?? false;
        RefreshPageExecutionControls();
    }
}
