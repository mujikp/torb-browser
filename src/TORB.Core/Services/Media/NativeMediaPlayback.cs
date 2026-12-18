using Windows.Media.Core;
using Windows.Media.Playback;

namespace TORB;

internal sealed class NativeMediaPlayback : IPlaybackDriver
{
    private readonly Action<Action> post;
    internal NativeMediaPlayback(Action<Action> post) => this.post = post;
    internal MediaPlayer? Player => player;
    internal event Action<MediaPlayer?>? PlayerChanged;
    internal event Action<bool>? VisualEnabledChanged;
    private MediaPlayer? player;
    private MediaSource? source;
    private PlaybackHandle? active;
    internal string? CloseFailure { get; private set; }
    private bool isMuted = true;
    public event Action<PlaybackHandle>? Opened;
    public event Action<PlaybackHandle>? Ended;
    public event Action<PlaybackHandle, string>? Failed;

    public void Open(PlaybackHandle handle)
    {
        var uri = new Uri(Path.GetFullPath(handle.File));
        if (!uri.IsFile) throw new InvalidDataException("Only local media can be played.");
        Close();
        var ownedPlayer = new MediaPlayer { AutoPlay = false, IsMuted = isMuted };
        player = ownedPlayer; active = handle;
        // Native playback owns composition; no frame callbacks or CPU readback touch text.
        ownedPlayer.MediaOpened += (_, _) => Post(() => { if (player == ownedPlayer) Opened?.Invoke(handle); });
        ownedPlayer.MediaEnded += (_, _) => Post(() => { if (player == ownedPlayer) Ended?.Invoke(handle); });
        ownedPlayer.MediaFailed += (_, error) =>
        {
            string code = "video." + error.Error + ".0x" + (error.ExtendedErrorCode?.HResult ?? 0).ToString("X8");
            Post(() => { if (player == ownedPlayer) Failed?.Invoke(handle, code); });
        };
        PlayerChanged?.Invoke(ownedPlayer);
        source = MediaSource.CreateFromUri(uri);
        ownedPlayer.Source = source;
    }
    private void Post(Action action) => post(action);
    private void Execute(Action<MediaPlayer> action)
    {
        var owned = player;
        var handle = active;
        if (owned == null || handle == null) return;
        try { action(owned); }
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or InvalidOperationException)
        { Post(() => { if (player == owned) Failed?.Invoke(handle, "video.control"); }); }
    }
    public void Play() => Execute(current => current.Play());
    public void Pause() => Execute(current => current.Pause());
    public void Stop() => Execute(current => { current.Pause(); current.PlaybackSession.Position = TimeSpan.Zero; });
    public void Rewind() => Execute(current => current.PlaybackSession.Position = TimeSpan.Zero);
    public void SetMuted(bool value) { isMuted = value; Execute(current => current.IsMuted = value); }
    public void SetVisualEnabled(bool value) => VisualEnabledChanged?.Invoke(value);
    public void Close()
    {
        var previous = player; var previousSource = source;
        player = null; source = null; active = null;
        try
        {
            PlayerChanged?.Invoke(null);
            if (previous != null) { previous.Pause(); previous.Source = null; }
        }
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or InvalidOperationException)
        { CloseFailure = error.GetType().Name; }
        finally { previous?.Dispose(); previousSource?.Dispose(); }
    }
    public void Dispose() => Close();
}
