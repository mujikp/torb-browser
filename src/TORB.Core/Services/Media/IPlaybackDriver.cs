namespace TORB;
internal interface IPlaybackDriver : IDisposable
{
    event Action<PlaybackHandle>? Opened;
    event Action<PlaybackHandle>? Ended;
    event Action<PlaybackHandle, string>? Failed;
    void Open(PlaybackHandle handle);
    void Play();
    void Pause();
    void Stop();
    void Close();
    void SetMuted(bool isMuted);
    void SetVisualEnabled(bool isEnabled);
    void Rewind();
}
