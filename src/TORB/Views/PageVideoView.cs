namespace TORB;

internal sealed class PageVideoView : Panel
{
    private readonly WindowsVideoPlaylist playback = new();
    private readonly PictureBox picture = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black };
    private readonly Label message = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.White, BackColor = Color.FromArgb(32, 36, 44), Text = "動画を再生" };
    private readonly Button play = new() { Text = "再生", AutoSize = true };
    private readonly Button mute = new() { Text = "音声 OFF", AutoSize = true };
    private CancellationTokenSource? loading;
    private string? localFile;
    private bool isMuted = true;
    internal PageMediaReference Reference { get; }
    internal Func<PageVideoView, CancellationToken, Task<string>>? LoadVideo;
    internal PageVideoView(PageMediaReference reference)
    {
        Reference = reference;
        DoubleBuffered = true;
        Margin = Padding.Empty; BackColor = Color.Black;
        var controls = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 34, WrapContents = false, BackColor = Color.FromArgb(240, 242, 246), Padding = new Padding(3, 1, 3, 1) };
        controls.Controls.Add(play); controls.Controls.Add(mute);
        Controls.Add(picture); Controls.Add(message); Controls.Add(controls);
        message.BringToFront(); controls.BringToFront();
        play.Click += async (_, _) => await TogglePlaybackAsync();
        mute.Click += (_, _) => { isMuted = !isMuted; playback.SetMuted(isMuted); mute.Text = isMuted ? "音声 OFF" : "音声 ON"; };
        playback.Frame += frame =>
        {
            if (IsDisposed) { frame.Dispose(); return; }
            var previous = picture.Image; picture.Image = frame; previous?.Dispose();
            message.Visible = false;
        };
        playback.PlaybackEnded += () => { if (!IsDisposed) play.Text = "再生"; };
        playback.Failed += failure => { if (!IsDisposed) { message.Text = failure; message.Visible = true; play.Text = "再生"; } };
    }
    private async Task TogglePlaybackAsync()
    {
        if (loading != null) { loading.Cancel(); return; }
        if (localFile != null)
        {
            playback.SetPaused(!playback.IsPaused);
            play.Text = playback.IsPaused ? "再生" : "一時停止";
            return;
        }
        var request = new CancellationTokenSource(); loading = request;
        play.Text = "中止"; message.Text = "動画を読み込んでいます…"; message.Visible = true;
        try
        {
            if (LoadVideo == null) throw new InvalidOperationException("動画の取得処理がありません。");
            var path = await LoadVideo(this, request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (IsDisposed) return;
            localFile = path;
            playback.SetMuted(isMuted);
            playback.StartFile(path, Reference.Loop);
            play.Text = "一時停止";
        }
        catch (OperationCanceledException) { if (!IsDisposed) { message.Text = "動画の読み込みを中止しました。"; play.Text = "再生"; } }
        catch (Exception error) when (error is IOException or InvalidDataException or HttpRequestException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            if (!IsDisposed) { message.Text = "動画を再生できません。HTTPSのMP4動画（64MB以内）が対象です。"; message.Visible = true; play.Text = "再生"; }
        }
        finally { if (loading == request) loading = null; request.Dispose(); }
    }
    internal void ApplyTheme(ThemePalette palette)
    {
        BackColor = picture.BackColor = Color.Black;
        message.BackColor = Color.FromArgb(32, 36, 44); message.ForeColor = Color.White;
        foreach (var bar in Controls.OfType<FlowLayoutPanel>())
        {
            bar.BackColor = palette.Chrome;
            foreach (var button in bar.Controls.OfType<Button>())
            { button.BackColor = palette.Surface; button.ForeColor = palette.Text; }
        }
    }
    internal void CancelLoading() => loading?.Cancel();
    internal void SetVisualVisible(bool visible) { Visible = visible; playback.SetVisualEnabled(visible); }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            loading?.Cancel(); playback.Dispose();
            var old = picture.Image; picture.Image = null; old?.Dispose();
            LoadVideo = null;
        }
        base.Dispose(disposing);
    }
}
