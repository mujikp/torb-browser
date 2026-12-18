namespace TORB;

internal sealed class PlaybackController : IDisposable
{
    private readonly IPlaybackDriver driver;
    private readonly Action<Action> post;
    private readonly OperationChannel opening = new();
    private OperationLease? pending;
    private PlaybackHandle? active;
    private string[] files = [];
    private int index;
    private readonly MediaNavigationHistory history = new();
    internal bool CanGoPrevious => files.Length > 0 && (!isRandom || history.Current != null && (history.CanPrevious || !string.Equals(Snapshot.Source, history.Current, StringComparison.OrdinalIgnoreCase)));
    private long generation;
    private bool isRandom, repeatsSingle, skipsUnavailable, isDisposed;
    private readonly HashSet<string> unavailable = new(StringComparer.OrdinalIgnoreCase);
    internal PlaybackSnapshot Snapshot { get; private set; } = new(PlaybackPhase.Empty, null);
    internal event Action? Changed;
    internal TimeSpan OpenTimeout { get; init; } = TimeSpan.FromSeconds(15);

    internal PlaybackController(IPlaybackDriver driver, Action<Action>? post = null)
    {
        this.driver = driver;
        this.post = post ?? (action => action());
        driver.Opened += handle => this.post(() => OnOpened(handle));
        driver.Ended += handle => this.post(() => OnEnded(handle));
        driver.Failed += (handle, code) => this.post(() => OnFailed(handle, code));
        opening.Changed += () => this.post(OnOpeningChanged);
    }
    private void Publish(PlaybackSnapshot next)
    {
        if (next == Snapshot) return;
        Snapshot = next;
        Changed?.Invoke();
    }
    internal void SetSources(IEnumerable<string> sources, bool isRandom, bool repeatsSingle = true, bool skipsUnavailable = false)
    {
        var supplied = sources.Take(2000).ToArray();
        if (supplied.Any(file => !Path.IsPathRooted(file) || !new Uri(file).IsFile || !MediaFiles.IsVideoFile(file)))
            throw new InvalidDataException("Choose local video files.");
        var selected = supplied.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        this.isRandom = isRandom;
        this.repeatsSingle = repeatsSingle;
        this.skipsUnavailable = skipsUnavailable;
        if (files.SequenceEqual(selected, StringComparer.OrdinalIgnoreCase)) return;
        pending?.Dispose(); pending = null;
        driver.Close(); active = null;
        files = selected; unavailable.Clear(); history.Clear();
        Snapshot = Snapshot with { SkippedSource = null, SkippedError = null, SkippedCount = 0 };
        index = isRandom && files.Length > 1 ? Random.Shared.Next(files.Length) : 0;
        if (files.Length == 0)
            Publish(Snapshot with { Phase = PlaybackPhase.Empty, Source = null, IsReady = false, IsPlayRequested = false });
        else OpenCurrent(true);
    }
    private void OpenCurrent(bool shouldPlay)
    {
        pending?.Dispose();
        active = new(++generation, files[index]);
        pending = opening.Begin(OpenTimeout, default);
        Publish(Snapshot with { Phase = PlaybackPhase.Loading, Source = active.File, IsReady = false, IsPlayRequested = shouldPlay, ErrorCode = null });
        try
        {
            driver.SetMuted(Snapshot.IsMuted);
            driver.SetVisualEnabled(Snapshot.IsVisible);
            driver.Open(active);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException)
        { OnFailed(active, "video.open"); }
    }
    private void OnOpened(PlaybackHandle handle)
    {
        if (isDisposed || active != handle || pending?.IsCurrent != true) return;
        pending.Finish(OperationPhase.Done);
        pending.Dispose(); pending = null;
        bool shouldPlay = Snapshot.IsPlayRequested;
        history.Record(handle.File);
        Publish(Snapshot with { Phase = shouldPlay ? PlaybackPhase.Playing : PlaybackPhase.Paused, IsReady = true });
        if (shouldPlay) driver.Play(); else driver.Pause();
    }
    private void OnOpeningChanged()
    {
        if (isDisposed || opening.Snapshot.Phase != OperationPhase.TimedOut || pending?.Epoch != opening.Snapshot.Epoch) return;
        if (active is { } handle) OnFailed(handle, "video.timeout");
    }
    private void OnFailed(PlaybackHandle handle, string code)
    {
        if (isDisposed || active != handle) return;
        pending?.Finish(OperationPhase.Error, code);
        pending?.Dispose(); pending = null;
        driver.Close(); active = null;
        if (skipsUnavailable && Snapshot.IsPlayRequested && files.Length > 1)
        {
            unavailable.Add(handle.File);
            Publish(Snapshot with { Phase = PlaybackPhase.Loading, IsReady = false, SkippedSource = handle.File, SkippedError = code, SkippedCount = unavailable.Count });
            if (TrySelectNext())
            {
                long expectedGeneration = generation;
                // Queue native opens so a folder of immediate decoder failures cannot recurse on the UI thread.
                post(() => { if (!isDisposed && generation == expectedGeneration && Snapshot.IsPlayRequested) OpenCurrent(true); });
                return;
            }
            code = "video.noPlayableSources";
        }
        Publish(Snapshot with { Phase = PlaybackPhase.Error, IsReady = false, IsPlayRequested = false, ErrorCode = code });
    }
    private bool TrySelectNext()
    {
        var available = Enumerable.Range(0, files.Length).Where(candidate => !unavailable.Contains(files[candidate])).ToArray();
        if (available.Length == 0) return false;
        if (isRandom)
        {
            var alternatives = available.Where(candidate => candidate != index).ToArray();
            index = alternatives.Length == 0 ? available[0] : alternatives[Random.Shared.Next(alternatives.Length)];
            return true;
        }
        for (int offset = 1; offset <= files.Length; offset++)
        {
            int candidate = (index + offset) % files.Length;
            if (!unavailable.Contains(files[candidate])) { index = candidate; return true; }
        }
        return false;
    }
    private void OnEnded(PlaybackHandle handle)
    {
        if (isDisposed || active != handle || !Snapshot.IsPlayRequested) return;
        if (files.Length > 1) { Next(); return; }
        if (repeatsSingle) { driver.Rewind(); driver.Play(); return; }
        Publish(Snapshot with { Phase = PlaybackPhase.Ended, IsPlayRequested = false });
    }
    internal void Play()
    {
        if (isDisposed || files.Length == 0 || Snapshot.Phase == PlaybackPhase.Playing) return;
        if (!Snapshot.IsReady && pending?.IsCurrent == true)
        { Publish(Snapshot with { Phase = PlaybackPhase.Loading, IsPlayRequested = true }); return; }
        if (!Snapshot.IsReady) { unavailable.Clear(); OpenCurrent(true); return; }
        if (Snapshot.Phase is PlaybackPhase.Stopped or PlaybackPhase.Ended) driver.Rewind();
        driver.Play();
        Publish(Snapshot with { Phase = PlaybackPhase.Playing, IsPlayRequested = true });
    }
    internal void Pause()
    {
        if (isDisposed || Snapshot.Phase is PlaybackPhase.Empty or PlaybackPhase.Stopped or PlaybackPhase.Error or PlaybackPhase.Ended) return;
        driver.Pause();
        Publish(Snapshot with { Phase = PlaybackPhase.Paused, IsPlayRequested = false });
    }
    internal void Stop()
    {
        if (isDisposed || files.Length == 0) return;
        pending?.Dispose(); pending = null;
        driver.Stop();
        Publish(Snapshot with { Phase = PlaybackPhase.Stopped, IsPlayRequested = false });
    }
    internal void Next()
    {
        if (isDisposed || files.Length == 0) return;
        bool shouldPlay = Snapshot.IsPlayRequested || Snapshot.Phase == PlaybackPhase.Error;
        bool hasForwardHistory = false;
        if (isRandom)
            while (history.TryNext(out var next))
                if (!unavailable.Contains(next!)) { index = Array.IndexOf(files, next); hasForwardHistory = true; break; }
        if (!hasForwardHistory && !TrySelectNext()) { unavailable.Clear(); TrySelectNext(); }
        OpenCurrent(shouldPlay);
    }
    internal void Previous()
    {
        if (isDisposed || !CanGoPrevious) return;
        bool shouldPlay = Snapshot.IsPlayRequested || Snapshot.Phase == PlaybackPhase.Error;
        if (isRandom)
        {
            string? previous = history.Current;
            if (string.Equals(Snapshot.Source, previous, StringComparison.OrdinalIgnoreCase) && !history.TryPrevious(out previous)) return;
            while (previous != null && unavailable.Contains(previous))
                if (!history.TryPrevious(out previous)) return;
            index = Array.IndexOf(files, previous);
        }
        else
            for (int offset = 1; offset <= files.Length; offset++)
            {
                int candidate = (index - offset + files.Length) % files.Length;
                if (!unavailable.Contains(files[candidate])) { index = candidate; break; }
            }
        OpenCurrent(shouldPlay);
    }
    internal void SetMuted(bool isMuted)
    {
        if (isDisposed || Snapshot.IsMuted == isMuted) return;
        driver.SetMuted(isMuted);
        Publish(Snapshot with { IsMuted = isMuted });
    }
    internal void SetVisible(bool isVisible)
    {
        if (isDisposed || Snapshot.IsVisible == isVisible) return;
        driver.SetVisualEnabled(isVisible);
        Publish(Snapshot with { IsVisible = isVisible });
    }
    public void Dispose()
    {
        if (isDisposed) return;
        isDisposed = true;
        pending?.Dispose();
        driver.Close();
        driver.Dispose();
    }
}
