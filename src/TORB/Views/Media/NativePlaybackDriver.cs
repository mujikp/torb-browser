using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
namespace TORB.Desktop;
internal sealed class NativePlaybackDriver : IPlaybackDriver
{
    internal MediaPlayerElement View { get; } = new() { AreTransportControlsEnabled = false, Stretch = Microsoft.UI.Xaml.Media.Stretch.UniformToFill, IsHitTestVisible = false };
    private readonly NativeMediaPlayback playback;
    internal NativePlaybackDriver()
    {
        playback = new(action => View.DispatcherQueue.TryEnqueue(() => action()));
        playback.PlayerChanged += player => View.SetMediaPlayer(player);
        playback.VisualEnabledChanged += value => View.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }
    public event Action<PlaybackHandle>? Opened { add => playback.Opened += value; remove => playback.Opened -= value; }
    public event Action<PlaybackHandle>? Ended { add => playback.Ended += value; remove => playback.Ended -= value; }
    public event Action<PlaybackHandle, string>? Failed { add => playback.Failed += value; remove => playback.Failed -= value; }
    public void Open(PlaybackHandle handle) => playback.Open(handle);
    public void Play() => playback.Play();
    public void Pause() => playback.Pause();
    public void Stop() => playback.Stop();
    public void Rewind() => playback.Rewind();
    public void SetMuted(bool value) => playback.SetMuted(value);
    public void SetVisualEnabled(bool value) => playback.SetVisualEnabled(value);
    public void Close() => playback.Close();
    public void Dispose() => playback.Dispose();
}
