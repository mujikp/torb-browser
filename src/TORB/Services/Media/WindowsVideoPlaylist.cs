using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace TORB;
// Windows' built-in media codecs; no network player or separate decoder executable.
internal sealed class WindowsVideoPlaylist : IDisposable
{
    private MediaPlayer? player;
    private RenderTargetBitmap? captureTarget;
    private byte[] capturePixels = [];
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 83 };
    private string[] files = [];
    private int index, failed;
    private bool random;
    private bool isPaused, repeatsSingle = true;
    internal event Action? PlaybackEnded;
    internal bool IsPaused => isPaused;
    internal void SetPaused(bool paused) { isPaused = paused; if (player == null) return; if (paused) { player.Pause(); timer.Stop(); } else { player.Play(); if (isVisualEnabled) timer.Start(); } }
    private bool isMuted = true, isVisualEnabled = true;
    internal void SetMuted(bool muted) { isMuted = muted; if (player != null) { player.IsMuted = muted; player.Volume = muted ? 0 : 1; } }
    internal void SetVisualEnabled(bool enabled) { isVisualEnabled = enabled; if (!enabled) timer.Stop(); else if (player != null && !isPaused) timer.Start(); }
    internal bool IsMuted => isMuted;
    internal void StartFile(string path, bool loop = true)
    {
        if (!Path.IsPathRooted(path) || !File.Exists(path) || !MediaFiles.IsVideoFile(path)) throw new InvalidDataException("対応する動画ファイルを選んでください。");
        repeatsSingle = loop;
        StartFiles([Path.GetFullPath(path)], false);
    }
    public string? CurrentFile => files.Length == 0 ? null : files[index];
    public event Action<Bitmap>? Frame;
    public event Action<string>? Failed;
    public WindowsVideoPlaylist() => timer.Tick += (_, _) => Capture();
    public void Start(string folder, bool random)
    {
        var candidates = MediaFiles.List(folder, true);
        if (candidates.Length == 0)
            throw new InvalidDataException("動画フォルダに対応動画がありません。");
        repeatsSingle = true;
        StartFiles(candidates, random);
    }
    private void StartFiles(string[] candidates, bool random)
    {
        Stop();
        files = candidates;
        this.random = random;
        index = random ? Random.Shared.Next(files.Length) : 0;
        failed = 0; isPaused = false;
        OpenCurrent();
    }
    private void OpenCurrent()
    {
        var previous = player;
        player = null;
        previous?.Close();
        var active = new MediaPlayer { Volume = isMuted ? 0 : 1, IsMuted = isMuted, ScrubbingEnabled = false };
        player = active;
        active.MediaOpened += (_, _) => { if (player != active) return; if (!active.HasVideo) { Advance(true); return; } failed = 0; if (!isPaused) { active.Play(); if (isVisualEnabled) timer.Start(); } else active.Pause(); };
        active.MediaEnded += (_, _) => { if (player == active) Advance(false); };
        active.MediaFailed += (_, _) => { if (player == active) Advance(true); };
        active.Open(new Uri(Path.GetFullPath(files[index])));
        active.Play();
    }
    private void Advance(bool error)
    {
        timer.Stop();
        if (!error && files.Length == 1 && !repeatsSingle) { isPaused = true; if (player != null) { player.Pause(); player.Position = TimeSpan.Zero; } PlaybackEnded?.Invoke(); return; }
        if (error && ++failed >= files.Length)
        {
            Stop();
            Failed?.Invoke("選択した動画はWindowsのコーデックで再生できません。");
            return;
        }
        index = MediaFiles.Next(index, files.Length, random);
        OpenCurrent();
    }
    private void Capture()
    {
        var active = player;
        if (active == null || active.NaturalVideoWidth < 1 || active.NaturalVideoHeight < 1)
            return;
        try
        {
            double scale = Math.Min(1, Math.Min(1280d / active.NaturalVideoWidth, 720d / active.NaturalVideoHeight));
            int width = Math.Max(1, (int)(active.NaturalVideoWidth * scale)), height = Math.Max(1, (int)(active.NaturalVideoHeight * scale));
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
                context.DrawVideo(active, new System.Windows.Rect(0, 0, width, height));
            if (captureTarget == null || captureTarget.PixelWidth != width || captureTarget.PixelHeight != height)
            {
                captureTarget = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                capturePixels = new byte[width * height * 4];
            }
            captureTarget.Clear(); captureTarget.Render(visual);
            var pixels = capturePixels;
            captureTarget.CopyPixels(pixels, width * 4, 0);
            var image = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            var data = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            try
            {
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            }
            finally { image.UnlockBits(data); }
            if (player != active) { image.Dispose(); return; }
            if (Frame is { } emit) emit(image); else image.Dispose();
        }
        catch { timer.Stop(); Failed?.Invoke("動画の描画を続けられません。別の動画を選んでください。"); }
    }
    public void Stop()
    {
        timer.Stop();
        var active = player;
        player = null;
        active?.Close();
        files = []; captureTarget = null; capturePixels = [];
    }
    public void Dispose()
    {
        Stop();
        timer.Dispose();
    }
}
