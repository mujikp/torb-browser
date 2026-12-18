using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
namespace TORB.Desktop;
internal sealed class NativeBackground : IDisposable
{
    internal Grid View { get; } = new() { IsHitTestVisible = false };
    private readonly Image back = new() { Stretch = Stretch.UniformToFill };
    private readonly Image front = new() { Stretch = Stretch.UniformToFill };
    private readonly NativePlaybackDriver driver = new();
    internal PlaybackController Playback { get; }
    private readonly DispatcherTimer hold = new();
    private readonly CancellationTokenSource lifetime = new();
    private Storyboard? fading;
    private AppearanceSettings settings = new();
    private string? selectedSource;
    private string[] images = [], videoFiles = [];
    private int index;
    private readonly MediaNavigationHistory imageHistory = new();
    private long imageGeneration;
    internal event Action? Changed;
    internal bool CanGoPrevious => images.Length > 0 ? images.Length > 1 && (!settings.RandomOrder || imageHistory.Current != null && (imageHistory.CanPrevious || !string.Equals(images[index], imageHistory.Current, StringComparison.OrdinalIgnoreCase))) : Playback.CanGoPrevious;
    private long generation;
    internal event Action<string>? Failed;

    internal NativeBackground()
    {
        View.Children.Add(back); View.Children.Add(front); View.Children.Add(driver.View);
        Playback = new(driver, action => View.DispatcherQueue.TryEnqueue(() => action()));
        hold.Tick += async (_, _) => { hold.Stop(); await AdvanceAsync(); };
    }
    internal void Retry() { selectedSource = null; Playback.Play(); }
    internal async Task ApplyAsync(AppearanceSettings value, string? backgroundPath)
    {
        var previousSettings = settings;
        settings = value;
        bool isVideo = value.VideoFile != null || value.VideoFolder != null;
        Playback.SetMuted(value.IsBackgroundMuted);
        Playback.SetVisible(isVideo && value.ShowBackgroundVideos);
        front.Visibility = back.Visibility = !isVideo && value.ShowBackgroundImages ? Visibility.Visible : Visibility.Collapsed;
        string? source = value.VideoFile ?? value.VideoFolder ?? value.SlideshowFolder ?? backgroundPath;
        if (source == selectedSource)
        {
            if (isVideo) Playback.SetSources(videoFiles, value.RandomOrder, skipsUnavailable: true);
            if (!isVideo && (previousSettings.HoldSeconds != value.HoldSeconds || previousSettings.ShowBackgroundImages != value.ShowBackgroundImages)) Schedule();
            return;
        }
        selectedSource = source;
        long request = ++generation;
        hold.Stop(); fading?.Stop(); back.Source = null; imageHistory.Clear(); ++imageGeneration;
        try
        {
            videoFiles = isVideo ? (value.VideoFile is { } file ? [file] : await Task.Run(() => MediaFiles.List(value.VideoFolder!, true), lifetime.Token)) : [];
            if (request != generation || lifetime.IsCancellationRequested) return;
            Playback.SetSources(videoFiles, value.RandomOrder, skipsUnavailable: true);
            if (isVideo) { images = []; front.Source = null; return; }
            images = value.SlideshowFolder is { } folder ? await Task.Run(() => MediaFiles.List(folder, false), lifetime.Token) : backgroundPath is { } image ? [image] : [];
            if (request != generation || lifetime.IsCancellationRequested) return;
            index = value.RandomOrder && images.Length > 1 ? Random.Shared.Next(images.Length) : 0;
            if (images.Length == 0) { front.Source = null; return; }
            await ShowImageAsync(request, false);
        }
        catch (OperationCanceledException) { hold.Stop(); }
        catch (Exception error) when (error is IOException or InvalidDataException or FormatException or UnauthorizedAccessException or NotSupportedException or ArgumentException or System.Runtime.InteropServices.COMException)
        { if (request == generation) Failed?.Invoke("background.open"); }
    }
    private void Schedule()
    {
        hold.Stop();
        if (images.Length < 2 || !settings.ShowBackgroundImages) return;
        hold.Interval = TimeSpan.FromSeconds(settings.HoldSeconds);
        hold.Start();
    }
    internal Task NextAsync()
    {
        if (images.Length > 0) { hold.Stop(); return AdvanceAsync(); }
        Playback.Next(); return Task.CompletedTask;
    }
    internal Task PreviousAsync()
    {
        if (images.Length > 0) { hold.Stop(); return AdvanceAsync(true); }
        Playback.Previous(); return Task.CompletedTask;
    }
    private async Task AdvanceAsync(bool isPrevious = false)
    {
        if (images.Length < 2 || lifetime.IsCancellationRequested) return;
        if (isPrevious)
        {
            if (settings.RandomOrder)
            {
                string? previous = imageHistory.Current;
                if (string.Equals(images[index], previous, StringComparison.OrdinalIgnoreCase) && !imageHistory.TryPrevious(out previous)) { Schedule(); return; }
                if (previous == null) { Schedule(); return; }
                index = Array.IndexOf(images, previous);
            }
            else index = (index - 1 + images.Length) % images.Length;
        }
        else if (settings.RandomOrder && imageHistory.TryNext(out var next)) index = Array.IndexOf(images, next);
        else index = MediaFiles.Next(index, images.Length, settings.RandomOrder);
        long request = generation; Changed?.Invoke();
        try { await ShowImageAsync(request, true); }
        catch (OperationCanceledException) { hold.Stop(); }
        catch (Exception error) when (error is IOException or InvalidDataException or FormatException or UnauthorizedAccessException or NotSupportedException or ArgumentException or System.Runtime.InteropServices.COMException)
        { if (request == generation) { Failed?.Invoke("background.image"); Schedule(); } }
    }
    private async Task ShowImageAsync(long request, bool shouldFade)
    {
        string file = images[index]; long imageRequest = ++imageGeneration;
        var png = await Task.Run(() => SafeRasterDecoder.EncodeBackground(file), lifetime.Token);
        var source = await NativeImages.LoadAsync(png);
        if (request != generation || imageRequest != imageGeneration || lifetime.IsCancellationRequested) return;
        imageHistory.Record(file); Changed?.Invoke();
        fading?.Stop(); back.Source = front.Source; front.Source = source;
        front.Opacity = 1;
        if (!shouldFade || back.Source == null) { Schedule(); return; }
        var fade = new DoubleAnimation { From = 0, To = 1, Duration = new Duration(TimeSpan.FromSeconds(settings.FadeSeconds)) };
        Storyboard.SetTarget(fade, front); Storyboard.SetTargetProperty(fade, "Opacity");
        fading = new Storyboard(); fading.Children.Add(fade);
        fading.Completed += (_, _) => { if (request == generation && imageRequest == imageGeneration) { back.Source = null; Schedule(); } };
        fading.Begin();
    }
    public void Dispose()
    {
        ++generation; lifetime.Cancel(); hold.Stop(); fading?.Stop(); Playback.Dispose();
        front.Source = back.Source = null;
        lifetime.Dispose();
    }
}
