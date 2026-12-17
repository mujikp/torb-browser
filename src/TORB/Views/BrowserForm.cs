using System.Diagnostics;

namespace TORB;

public sealed partial class BrowserForm : Form
{
    private readonly TextBox address = new() { Width = 540, PlaceholderText = "URL または DuckDuckGo検索" };
    private readonly LinkReader reader = new() { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, DetectUrls = false, EnableAutoDragDrop = false, HideSelection = false };
    private readonly Label status = new BackdropLabel() { AutoSize = true, Text = "Torを準備しています。" };
    private readonly ReadingStyle style = new();
    private TorSession? tor;
    private bool useTor;
    private CancellationTokenSource? connectionPreparation;
    private readonly Func<Action<string>, CancellationToken, Task>? prepareTorForTests;
    private Button? connectionButton;
    private readonly TorWebClient web = new((int?)null);
    private readonly TorWebClient torWeb = new(TorSession.SocksPort);
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? loading;
    private readonly List<string> history = [];
    private int historyIndex = -1;
    private bool ready;
    private TextPage? page;
    private RtfPage? rendered;
    private readonly ToolTip tip = new();
    private readonly Label activityText = new BackdropLabel() { Text = "Torを準備しています。", AccessibleName = "読み込み状態" };
    private readonly ProgressBar progress = new();
    private readonly System.Windows.Forms.Timer feedbackTimer = new() { Interval = 100 };
    private readonly Stopwatch navigationTimer = new();
    private readonly Func<Uri, CancellationToken, Size?, Task<TextPage>> fetchPage;
    private Button? stopButton;
    private bool servicesDisposed;
    internal string FeedbackText => activityText.Text;
    internal bool IsLoading => loading != null;
    internal LinkReader Reader => reader;
    internal Task NavigateForTest(string value) => Navigate(value);
    internal Task SelectConnectionForTest(bool torRequested) => SwitchConnection(torRequested);
    internal bool UsesTor => useTor;
    internal bool IsReady => ready;
    private readonly BookmarkStore bookmarks;
    private readonly Bitmap brandLogo = BrandAssets.LoadLogo();
    private readonly Icon brandIcon = BrandAssets.LoadIcon();
    private Button? bookmarkStar;

    public BrowserForm() : this(null, null) { }
    internal BrowserForm(Func<Uri, CancellationToken, Size?, Task<TextPage>>? fetch, string? bookmarkFile, Func<Action<string>, CancellationToken, Task>? prepareTor = null)
    {
        fetchPage = fetch ?? ((uri, ct, viewport) => (useTor ? torWeb : web).GetAsync(uri, ct, viewport));
        prepareTorForTests = prepareTor;
        appearance = new AppearanceStore(bookmarkFile == null ? null : Path.Combine(Path.GetDirectoryName(bookmarkFile)!, "appearance"));
        siteRules = new SiteRuleStore(bookmarkFile == null ? null : Path.Combine(Path.GetDirectoryName(bookmarkFile)!, "site-rules.json"));
        bookmarks = new BookmarkStore(bookmarkFile ?? UserStorage.BookmarksFile());
        ready = true;
        Text = "TORB";
        Width = 1180;
        Height = 850;
        MinimumSize = new(800, 540);
        Icon = brandIcon;
        Font = new("Yu Gothic UI", 10);
        BuildLayout();
        InitializeAppearance();
        InitializePageMediaLayout();
        reader.ViewportChanged += OnReaderViewportChanged;
        feedbackTimer.Tick += (_, _) => { if (loading != null) SetBusyFeedback(); };
        status.Text = "通常接続で利用できます。URLを入力してください。";
        SetFeedback("準備完了 · 通常接続で利用できます", Color.FromArgb(35, 110, 70));
    }
    private void ShowConnectionMenu(Control owner)
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false };
        ThemeMenu(menu);
        menu.Items.Add(new ToolStripMenuItem("通常接続", null, (_, _) => _ = SwitchConnection(false)) { Checked = !useTor });
        menu.Items.Add(new ToolStripMenuItem("Tor経由で接続", null, (_, _) => _ = SwitchConnection(true)) { Checked = useTor });
        menu.Closed += (_, _) => BeginInvoke(() => menu.Dispose());
        menu.Show(owner, new Point(0, owner.Height));
    }
    private async Task SwitchConnection(bool torRequested)
    {
        if (useTor == torRequested && ready)
            return;
        StopNavigation();
        RetirePageMedia();
        var previous = connectionPreparation;
        connectionPreparation = null;
        previous?.Cancel();
        tor?.Dispose();
        tor = null;
        useTor = torRequested;
        ready = !torRequested;
        if (connectionButton != null)
            connectionButton.Text = useTor ? "Tor接続 ▾" : "通常接続 ▾";
        if (!torRequested)
        {
            Render();
            _ = RefreshCurrentPageMediaAsync();
            status.Text = "通常接続で利用できます。";
            SetFeedback("準備完了 · 通常接続で利用できます", Color.FromArgb(35, 110, 70));
            return;
        }
        var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        connectionPreparation = request;
        status.Text = "Torを準備しています。";
        SetFeedback(status.Text, Color.FromArgb(30, 75, 140));
        void Progress(string message)
        {
            if (IsDisposed || Disposing)
                return;
            void Apply()
            {
                if (connectionPreparation == request && useTor && !ready)
                {
                    status.Text = message;
                    SetFeedback(message, Color.FromArgb(30, 75, 140));
                }
            }
            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke((Action)Apply);
                }
                catch (InvalidOperationException) when (Disposing || IsDisposed) { }
            }
            else
                Apply();
        }
        try
        {
            if (prepareTorForTests != null)
                await prepareTorForTests(Progress, request.Token);
            else
            {
                var session = new TorSession();
                tor = session;
                await session.StartAsync(Progress, request.Token);
            }
            request.Token.ThrowIfCancellationRequested();
            if (connectionPreparation != request || !useTor || IsDisposed)
                return;
            ready = true;
            Render();
            _ = RefreshCurrentPageMediaAsync();
            status.Text = "Tor接続の準備ができました。URLを入力してください。";
            SetFeedback("準備完了 · Tor経由で接続します", Color.FromArgb(35, 110, 70));
        }
        catch (OperationCanceledException) { if (connectionPreparation == request && !IsDisposed) SetFeedback("Tor接続の準備を中止しました", Color.FromArgb(140, 85, 20)); }
        catch { if (connectionPreparation == request && !IsDisposed) { ready = false; status.Text = "Torに接続できません。通常接続へは自動で切り替えません。"; SetFeedback("接続失敗 · Torを準備できません", Color.Firebrick); } }
        finally { if (connectionPreparation == request) connectionPreparation = null; request.Dispose(); }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !servicesDisposed)
        {
            servicesDisposed = true;
            mediaLayoutTimer.Stop();
            mediaLayoutTimer.Dispose();
            RetirePageMedia();
            DisposeAppearance();
            feedbackTimer.Stop();
            feedbackTimer.Dispose();
            var pending = loading;
            loading = null;
            connectionPreparation?.Cancel();
            lifetime.Cancel();
            pending?.Cancel();
            web.Dispose();
            torWeb.Dispose();
            tor?.Dispose();
            reader.DetachCallbacks();
            tip.Dispose();
            lifetime.Dispose();
            foreach (var picture in Controls.Find("BrandLogo", true).OfType<PictureBox>())
                picture.Image = null;
            Icon = null;
            brandLogo.Dispose();
            brandIcon.Dispose();
        }
        base.Dispose(disposing);
    }
    private string? LinkAt(Point location) => reader.HitTestLink(location)?.Url;
    private void SetFeedback(string message, Color color)
    {
        activityText.Text = message;
        activityText.ForeColor = appearance.Current.Mode == "dark" ? Palette.Text : color;
        stateBadge.Text = message.Contains("遮断") ? "BLOCKED" : message.StartsWith("読み込み中") ? "LOADING" : message.StartsWith("読み込み完了") ? "DONE" : message.Contains("失敗") ? "ERROR" : message.Contains("中止") ? "STOPPED" : message.Contains("準備 ") || message.Contains("準備して") ? "CONNECTING" : "READY";
        stateBadge.ForeColor = Palette.Text;
    }
    private void SetBusyFeedback() => SetFeedback($"読み込み中… {navigationTimer.Elapsed.TotalSeconds:F1}秒 · Escまたは■で中止" + (page != null ? "（前のページを表示中）" : ""), Color.FromArgb(30, 75, 140));
    private void StopNavigation()
    {
        CancelPageMediaRequests();
        var pending = loading;
        loading = null;
        pending?.Cancel();
        feedbackTimer.Stop();
        progress.MarqueeAnimationSpeed = 0;
        if (stopButton != null)
            stopButton.Enabled = false;
        if (pending != null)
        {
            status.Text = "読み込みを中止しました。";
            RestoreExecutionFlags();
            SetFeedback("中止しました · 表示中のページは保持しています", Color.FromArgb(140, 85, 20));
        }
    }
    private void GoHistory(int delta)
    {
        var next = historyIndex + delta;
        if (next < 0 || next >= history.Count)
            return;
        _ = Navigate(history[next], next);
    }
    private async Task Navigate(string value, int? existing = null)
    {
        if (!ready)
        {
            status.Text = "Torの準備完了を待つか、通常接続を選んでください。";
            return;
        }
        CancelPageMediaRequests();
        loading?.Cancel();
        var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        loading = request;
        var timer = Stopwatch.StartNew();
        navigationTimer.Restart();
        status.Text = useTor ? "Tor経由で取得しています。" : "通常接続で取得しています。";
        SetBusyFeedback();
        feedbackTimer.Start();
        progress.MarqueeAnimationSpeed = 25;
        if (stopButton != null)
            stopButton.Enabled = true;
        try
        {
            var viewport = new Size(Math.Max(1, reader.ClientSize.Width * 96 / reader.DeviceDpi), Math.Max(1, reader.ClientSize.Height * 96 / reader.DeviceDpi));
            TextPage result;
            try
            {
                result = await fetchPage(BrowserInput.Resolve(value), request.Token, viewport);
            }
            catch (HttpReferenceReviewRequiredException review)
            {
                request.Token.ThrowIfCancellationRequested();
                if (IsDisposed || loading != request)
                    return;
                feedbackTimer.Stop();
                status.Text = review.Message;
                SetFeedback("遮断 · HTTP参照の確認待ち", Color.DarkOrange);
                var approved = ConfirmHttpReferences(review);
                request.Token.ThrowIfCancellationRequested();
                if (IsDisposed || loading != request)
                    return;
                if (!approved)
                {
                    status.Text = "表示を許可しませんでした。前のページを表示しています。";
                    SetFeedback("遮断 · ユーザーが表示を中止しました", Color.DarkOrange);
                    return;
                }
                result = review.ApproveCurrentPage();
            }
            request.Token.ThrowIfCancellationRequested();
            if (IsDisposed || loading != request)
                return;
            var original = result;
            var options = new PageExecutionOptions(isPageCssEnabled, isPageScriptEnabled);
            var prepared = await PrepareExecutionPageAsync(result, options, request.Token, () => loading == request);
            request.Token.ThrowIfCancellationRequested();
            if (IsDisposed || loading != request || prepared == null)
                return;
            result = prepared;
            capturedPage = original;
            RetirePageMedia();
            page = PageSections.ApplySaved(result, siteRules);
            address.Text = result.Url;
            RefreshBookmarkStar();
            if (existing is { } at)
                historyIndex = at;
            else
            {
                history.RemoveRange(historyIndex + 1, history.Count - historyIndex - 1);
                history.Add(result.Url);
                historyIndex = history.Count - 1;
            }
            Text = string.IsNullOrEmpty(result.Title) ? "TORB" : result.Title + " · TORB";
            var blocked = result.BlockedHttpResources > 0 ? $" · HTTP参照{result.BlockedHttpResources}件を確認済み（通信は遮断）" : "";
            Render();
            if (page.SectionNotice != null)
            {
                SetFeedback(page.SectionNotice, Color.DarkOrange);
                status.Text = page.SectionNotice;
                return;
            }
            SetFeedback($"読み込み完了 · {timer.Elapsed.TotalSeconds:F1}秒", Color.FromArgb(35, 110, 70));
            status.Text = $"{(useTor ? "Tor接続" : "通常接続")} · HTTPS · {timer.Elapsed.TotalSeconds:F1}秒 · {result.Spans.Sum(x => x.Text.Length):N0}文字{blocked}";
            if (BrowserInput.GoogleRequiresJavaScript(result))
                status.Text = isPageScriptEnabled ? "このページは外部スクリプトなど、制限付きJSの対象外の機能を要求しています。" : "GoogleがJavaScriptを要求しています。JS無効のため検索結果を表示できません。";
            _ = RefreshCurrentPageMediaAsync();
        }
        catch (OperationCanceledException) { if (loading == request && !IsDisposed) { status.Text = request.IsCancellationRequested ? "読み込みを中止しました。" : "読み込みが時間切れになりました。"; SetFeedback(request.IsCancellationRequested ? "中止しました" : "読み込み失敗 · 時間切れ", Color.FromArgb(140, 85, 20)); } }
        catch (InvalidDataException e) { if (loading == request && !IsDisposed) { status.Text = e.Message; SetFeedback("読み込み失敗 · " + e.Message, Color.Firebrick); } }
        catch (HttpRequestException e) when (AuthenticationFailure(e)) { if (loading == request && !IsDisposed) { status.Text = "証明書を確認できないため接続を遮断しました。"; SetFeedback("読み込み失敗 · 証明書を確認できません", Color.Firebrick); } }
        catch { if (loading == request && !IsDisposed) { status.Text = "ページを取得できません。接続状態とURLを確認してください。"; SetFeedback("読み込み失敗 · ページを取得できません", Color.Firebrick); } }
        finally { if (loading == request) { loading = null; feedbackTimer.Stop(); progress.MarqueeAnimationSpeed = 0; if (stopButton != null) stopButton.Enabled = false; } request.Dispose(); }
    }
    private static bool AuthenticationFailure(Exception e) => e is System.Security.Authentication.AuthenticationException || (e.InnerException != null && AuthenticationFailure(e.InnerException));
    private void Render()
    {
        if (servicesDisposed || Disposing || IsDisposed)
            return;
        UpdateTagOutline();
        reader.BackColor = style.Background ?? Palette.Surface;
        if (reader.Parent != null)
            reader.Parent.BackColor = reader.BackColor;
        if (page == null)
            return;
        var start = reader.SelectionStart;
        rendered = ReadingRenderer.Render(page, EffectiveStyle(), HasBackdrop && style.Background == null, GetMediaRenderContext());
        var zoom = reader.ZoomFactor;
        reader.BeginDocumentUpdate();
        try
        {
            reader.Rtf = rendered.Rtf;
            reader.SetLinks(rendered.Links);
            // RichEdit can reset native zoom while streaming RTF; reapply even if cached zoom is unchanged.
            reader.ZoomFactor = 1f;
            reader.ZoomFactor = zoom;
            reader.Select(Math.Min(start, reader.TextLength), 0);
        }
        finally { reader.EndDocumentUpdate(); }
        UpdatePageVideoPositions();
    }
}
