using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
namespace TORB.Desktop;
internal sealed class VideoCard : IDisposable
{
    internal StackPanel View { get; } = new() { Margin = new Thickness(0, 8, 0, 8), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly NativePlaybackDriver driver = new();
    private readonly PlaybackController playback;
    private readonly OperationChannel downloading = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly PageMediaReference reference;
    private readonly DocumentMediaSession session;
    private readonly CancellationToken lifetime;
    private bool isDisposed, isEnabled;
    internal bool IsLoading => downloading.Snapshot.IsBusy || playback.Snapshot.Phase == PlaybackPhase.Loading;
    internal event Action? Changed;
    internal VideoCard(PageMediaReference reference, DocumentMediaSession session, CancellationToken lifetime)
    {
        this.reference = reference; this.session = session; this.lifetime = lifetime;
        playback = new(driver, action => View.DispatcherQueue.TryEnqueue(() => action()));
        playback.Changed += Refresh;
        downloading.Changed += () => View.DispatcherQueue.TryEnqueue(Refresh);
        driver.View.Height = 300;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var play = new Button { Content = "Play" }; var pause = new Button { Content = "Pause" };
        RiskButton.Set(play);
        play.Click += async (_, _) => await PlayAsync(); pause.Click += (_, _) => playback.Pause();
        actions.Children.Add(play); actions.Children.Add(pause);
        var sound = new ToggleSwitch { Header = "Sound", IsOn = false };
        sound.Toggled += (_, _) => playback.SetMuted(!sound.IsOn); actions.Children.Add(sound);
        View.Children.Add(new TextBlock { Text = reference.Label, TextWrapping = TextWrapping.Wrap });
        View.Children.Add(status); View.Children.Add(actions); View.Children.Add(driver.View);
    }
    private void Refresh()
    {
        if (isDisposed) return;
        var download = downloading.Snapshot;
        status.Text = download.IsBusy || download.Phase is OperationPhase.Error or OperationPhase.TimedOut
            ? "VIDEO · " + download.Phase.ToString().ToUpperInvariant()
            : "VIDEO · " + playback.Snapshot.Phase.ToString().ToUpperInvariant();
        Changed?.Invoke();
    }
    internal void SetEnabled(bool value)
    {
        View.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        if (isEnabled == value) return;
        isEnabled = value;
        if (!value) { downloading.Stop(); playback.SetSources([], false); }
    }
    internal async Task PlayAsync()
    {
        if (isDisposed || !isEnabled || downloading.Snapshot.IsBusy) return;
        if (playback.Snapshot.Source != null) { playback.Play(); return; }
        using var operation = downloading.Begin(TimeSpan.FromSeconds(90), lifetime);
        try
        {
            var file = await operation.RunAsync(token => session.GetVideoAsync(reference.Url, token));
            operation.Publish(() => playback.SetSources([file], false, reference.Loop));
        }
        catch (OperationCanceledException) { operation.Finish(OperationPhase.Stopped); }
        catch (Exception error) when (error is IOException or InvalidDataException or HttpRequestException or NotSupportedException or FormatException or ArgumentException or System.Runtime.InteropServices.COMException)
        { operation.Finish(OperationPhase.Error, "video." + error.GetType().Name); }
    }
    internal void Stop() { downloading.Stop(); playback.Pause(); }
    public void Dispose() { if (isDisposed) return; isDisposed = true; downloading.Stop(); playback.Dispose(); }
}
