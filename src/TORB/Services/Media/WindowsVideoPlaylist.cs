using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace TORB;
// Windows' built-in media codecs; no network player or separate decoder executable.
internal sealed class WindowsVideoPlaylist : IDisposable
{
    private MediaPlayer? player;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 83 };
    private string[] files = [];
    private int index, failed;
    private bool random;
    public string? CurrentFile => files.Length == 0 ? null : files[index];
    public event Action<Bitmap>? Frame;
    public event Action<string>? Failed;
    public WindowsVideoPlaylist() => timer.Tick += (_, _) => Capture();
    public void Start(string folder, bool random)
    {
        var candidates = MediaFiles.List(folder, true);
        if (candidates.Length == 0)
            throw new InvalidDataException("動画フォルダに対応動画がありません。");
        Stop();
        files = candidates;
        this.random = random;
        index = random ? Random.Shared.Next(files.Length) : 0;
        failed = 0;
        OpenCurrent();
    }
    private void OpenCurrent()
    {
        var previous = player;
        player = null;
        previous?.Close();
        var active = new MediaPlayer { Volume = 0, IsMuted = true, ScrubbingEnabled = false };
        player = active;
        active.MediaOpened += (_, _) => { if (player != active) return; if (!active.HasVideo) { Advance(true); return; } failed = 0; active.Play(); timer.Start(); };
        active.MediaEnded += (_, _) => { if (player == active) Advance(false); };
        active.MediaFailed += (_, _) => { if (player == active) Advance(true); };
        active.Open(new Uri(Path.GetFullPath(files[index])));
        active.Play();
    }
    private void Advance(bool error)
    {
        timer.Stop();
        if (error && ++failed >= files.Length)
        {
            Stop();
            Failed?.Invoke("このフォルダの動画はWindowsのコーデックで再生できません。");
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
            var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            target.Render(visual);
            var pixels = new byte[width * height * 4];
            target.CopyPixels(pixels, width * 4, 0);
            var image = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            var data = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            try
            {
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            }
            finally { image.UnlockBits(data); }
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
        files = [];
    }
    public void Dispose()
    {
        Stop();
        timer.Dispose();
    }
}
