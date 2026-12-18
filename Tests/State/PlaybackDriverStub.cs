using TORB;
internal sealed class PlaybackDriverStub : IPlaybackDriver
{
    internal PlaybackHandle? Current;
    internal int Opens, Plays, Pauses, Stops, Rewinds, Closes;
    internal bool IsMuted = true, IsVisible = true;
    public event Action<PlaybackHandle>? Opened;
    public event Action<PlaybackHandle>? Ended;
    public event Action<PlaybackHandle, string>? Failed;
    public void Open(PlaybackHandle handle) { Current = handle; Opens++; }
    public void Play() => Plays++;
    public void Pause() => Pauses++;
    public void Stop() => Stops++;
    public void Rewind() => Rewinds++;
    public void Close() => Closes++;
    public void SetMuted(bool value) => IsMuted = value;
    public void SetVisualEnabled(bool value) => IsVisible = value;
    public void Dispose() { }
    internal void Complete(PlaybackHandle? handle = null) => Opened?.Invoke(handle ?? Current!);
    internal void Finish() => Ended?.Invoke(Current!);
    internal void Fail() => Failed?.Invoke(Current!, "video.codec");
}
