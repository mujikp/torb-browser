namespace TORB;

public sealed partial class BrowserForm
{
    private PageMediaSession? pageMediaSession;
    private CancellationTokenSource? pageMediaLoading;
    private readonly Dictionary<string, PageVideoView> pageVideos = new(StringComparer.Ordinal);
    private readonly List<Task> retiredMedia = [];
    private int pageMediaEpoch;
    private int mediaViewportWidth;
    private readonly System.Windows.Forms.Timer mediaLayoutTimer = new() { Interval = 125 };
    private int GetMediaViewportWidth() => Math.Max(40, (int)(reader.ClientSize.Width * 96d / reader.DeviceDpi / Math.Max(.1f, reader.ZoomFactor)));
    private void InitializePageMediaLayout()
    {
        mediaLayoutTimer.Tick += (_, _) =>
        {
            mediaLayoutTimer.Stop();
            if (IsDisposed || servicesDisposed || rendered?.Media?.Count is not > 0)
                return;
            int scroll = reader.FirstVisibleLine;
            Render();
            reader.ScrollToLine(scroll);
        };
    }
    private void OnReaderViewportChanged()
    {
        UpdatePageVideoPositions();
        if (rendered?.Media?.Count is > 0 && GetMediaViewportWidth() != mediaViewportWidth)
        {
            mediaLayoutTimer.Stop();
            mediaLayoutTimer.Start();
        }
    }

    private bool isClosingPageMedia, canClosePageMedia;
    private Button? pageImageToggle, pageVideoToggle;
    internal TorWebClient? PageMediaTransportForTests;
    private void AddPageMediaControls()
    {
        pageImageToggle = ChromeButton("", () => SetPageMediaPreference(false), 80);
        pageVideoToggle = ChromeButton("", () => SetPageMediaPreference(true), 80);
        tip.SetToolTip(pageImageToggle, "ページ画像を表示します。CSS/JS ONの間は追加取得せず、読込済み画像だけ表示します。");
        tip.SetToolTip(pageVideoToggle, "ページ動画の再生枠を表示します。動画本体は再生を押すまで取得しません。");
        pageImageToggle.Name = "TogglePageImages";
        pageVideoToggle.Name = "TogglePageVideos";
        pageTools.Controls.Add(pageImageToggle);
        pageTools.Controls.Add(pageVideoToggle);
        RefreshPageMediaControls();
    }
    private void RefreshPageMediaControls()
    {
        if (pageImageToggle != null)
            pageImageToggle.Text = "画像 " + (appearance.Current.ShowPageImages ? "ON" : "OFF");
        if (pageVideoToggle != null)
            pageVideoToggle.Text = "動画 " + (appearance.Current.ShowPageVideos ? "ON" : "OFF");
    }
    private void SetPageMediaPreference(bool video)
    {
        try
        {
            var value = appearance.Current;
            appearance.Save(video ? value with
            {
                ShowPageVideos = !value.ShowPageVideos
            } : value with
            {
                ShowPageImages = !value.ShowPageImages
            });
            ++pageMediaEpoch;
            pageMediaLoading?.Cancel();
            if (video && !appearance.Current.ShowPageVideos)
            {
                foreach (var view in pageVideos.Values)
                    view.Dispose();
                pageVideos.Clear();
                if (pageMediaSession != null)
                    retiredMedia.Add(pageMediaSession.ClearVideosAsync());
            }
            RefreshPageMediaControls();
            Render();
            _ = RefreshCurrentPageMediaAsync();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { status.Text = error.Message; }
    }
    private PageMediaRenderContext? GetMediaRenderContext()
    {
        if (!appearance.Current.ShowPageImages && !appearance.Current.ShowPageVideos)
            return null;
        int logicalWidth = mediaViewportWidth = GetMediaViewportWidth();
        IReadOnlyDictionary<string, InlineImageData> images = pageMediaSession?.Images ?? new System.Collections.Concurrent.ConcurrentDictionary<string, InlineImageData>();
        return new(logicalWidth, images, appearance.Current.ShowPageImages, appearance.Current.ShowPageVideos);
    }
    private async Task RefreshCurrentPageMediaAsync()
    {
        if (page == null || page.IsCssEnabled || page.IsScriptEnabled || !ready || isClosingPageMedia || (!appearance.Current.ShowPageImages && !appearance.Current.ShowPageVideos))
            return;
        pageMediaLoading?.Cancel();
        var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        pageMediaLoading = request;
        int epoch = ++pageMediaEpoch;
        var currentPage = page;
        var session = pageMediaSession ??= new PageMediaSession(PageMediaTransportForTests ?? (useTor ? torWeb : web));
        var sources = currentPage.Spans.Where(span => span.Media != null).Select(span => span.Media!).ToArray();
        var images = sources.Where(source => source.Kind == PageMediaKind.Image && appearance.Current.ShowPageImages).Select(source => source.Url)
            .Concat(sources.Where(source => source.Kind == PageMediaKind.Video && appearance.Current.ShowPageVideos && source.PosterUrl != null).Select(source => source.PosterUrl!))
            .Distinct(StringComparer.Ordinal).Where(source => !session.Images.ContainsKey(source)).Take(12).ToArray();
        UpdatePageVideoPositions();
        if (images.Length == 0)
        {
            request.Dispose();
            if (pageMediaLoading == request)
                pageMediaLoading = null;
            return;
        }
        SetFeedback("読み込み中 · ページ画像を取得しています", Color.FromArgb(30, 75, 140));
        try
        {
            await session.LoadImagesAsync(images, request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (IsDisposed || pageMediaEpoch != epoch || pageMediaSession != session || page?.Url != currentPage.Url || page?.SelectedSelector != currentPage.SelectedSelector)
                return;
            int selection = reader.SelectionStart;
            var scroll = reader.FirstVisibleLine;
            Render();
            reader.Select(Math.Min(selection, reader.TextLength), 0);
            reader.ScrollToLine(scroll);
            SetFeedback($"読み込み完了 · 画像{session.Images.Count}件" + (session.FailedImages > 0 ? $" · 表示できない画像{session.FailedImages}件" : ""), Color.FromArgb(35, 110, 70));
        }
        catch (OperationCanceledException) { if (pageMediaLoading == request && pageMediaEpoch == epoch && loading == null && !IsDisposed) status.Text = "ページ画像の取得を中止しました。"; }
        catch (Exception error) when (error is IOException or InvalidDataException or HttpRequestException or NotSupportedException or ArgumentException)
        {
            if (pageMediaLoading == request && pageMediaEpoch == epoch && loading == null && !IsDisposed)
                SetFeedback("読み込み失敗 · ページ画像を取得できません", Color.Firebrick);
        }
        finally { if (pageMediaLoading == request) pageMediaLoading = null; request.Dispose(); }
    }
    private void UpdatePageVideoPositions()
    {
        var regions = appearance.Current.ShowPageVideos ? (rendered?.Media ?? []).Where(region => region.Kind == PageMediaKind.Video).Take(4).ToArray() : [];
        var retained = new HashSet<string>(regions.Select(region => region.Url + "@" + region.InstanceIndex), StringComparer.Ordinal);
        foreach (var key in pageVideos.Keys.Where(key => !retained.Contains(key)).ToArray())
        {
            var old = pageVideos[key];
            pageVideos.Remove(key);
            old.Dispose();
        }
        foreach (var region in regions)
        {
            string key = region.Url + "@" + region.InstanceIndex;
            if (!pageVideos.TryGetValue(key, out var view))
            {
                var reference = page?.Spans.Select(span => span.Media).FirstOrDefault(media => media?.Kind == PageMediaKind.Video && media.Url == region.Url);
                if (reference == null)
                    continue;
                view = new PageVideoView(reference) { Name = "PageVideoPlayer" };
                view.ApplyTheme(Palette);
                view.LoadVideo = LoadPageVideoAsync;
                pageVideos.Add(key, view);
                reader.Parent!.Controls.Add(view);
            }
            var position = reader.GetPositionFromCharIndex(region.CharacterIndex);
            double scale = reader.DeviceDpi / 96d * reader.ZoomFactor;
            var bounds = new Rectangle(position.X, position.Y, Math.Max(1, (int)Math.Round(region.Width * scale)), Math.Max(1, (int)Math.Round(region.Height * scale)));
            var visible = Rectangle.Intersect(bounds, reader.ClientRectangle);
            var oldRegion = view.Region;
            view.Region = new Region(new Rectangle(visible.X - bounds.X, visible.Y - bounds.Y, visible.Width, visible.Height));
            oldRegion?.Dispose();
            view.Bounds = new Rectangle(reader.Left + bounds.X, reader.Top + bounds.Y, bounds.Width, bounds.Height);
            view.SetVisualVisible(!backgroundPriority && !visible.IsEmpty);
            view.BringToFront();
        }
    }
    private async Task<string> LoadPageVideoAsync(PageVideoView view, CancellationToken token)
    {
        if (!ready || isClosingPageMedia)
            throw new InvalidOperationException("接続の準備ができていません。");
        var session = pageMediaSession ??= new PageMediaSession(PageMediaTransportForTests ?? (useTor ? torWeb : web));
        var result = await session.GetVideoAsync(view.Reference.Url, token);
        token.ThrowIfCancellationRequested();
        if (pageMediaSession != session || view.IsDisposed)
            throw new OperationCanceledException();
        return result;
    }
    private void CancelPageMediaRequests()
    {
        ++pageMediaEpoch;
        pageMediaLoading?.Cancel();
        foreach (var video in pageVideos.Values)
            video.CancelLoading();
    }
    private void RetirePageMedia()
    {
        ++pageMediaEpoch;
        CancelPageMediaRequests();
        foreach (var video in pageVideos.Values)
            video.Dispose();
        pageVideos.Clear();
        var previous = pageMediaSession;
        pageMediaSession = null;
        if (previous != null)
            retiredMedia.Add(previous.CloseAsync());
    }
    internal async Task ClosePageMediaForTests()
    {
        RetirePageMedia();
        await Task.WhenAll(retiredMedia.ToArray());
        retiredMedia.Clear();
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!canClosePageMedia && (pageMediaSession != null || retiredMedia.Any(task => !task.IsCompleted)))
        {
            e.Cancel = true;
            if (!isClosingPageMedia)
            {
                isClosingPageMedia = true;
                Enabled = false;
                _ = FinishClosingPageMediaAsync();
            }
            return;
        }
        base.OnFormClosing(e);
    }
    private async Task FinishClosingPageMediaAsync()
    {
        try
        {
            await ClosePageMediaForTests();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { status.Text = "一時メディアの終了処理を確認してください。"; }
        canClosePageMedia = true;
        if (!IsDisposed)
            Close();
    }
}
