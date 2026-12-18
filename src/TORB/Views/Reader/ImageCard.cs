using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
namespace TORB.Desktop;
internal sealed class ImageCard
{
    internal StackPanel View { get; } = new() { Margin = new Thickness(0, 8, 0, 8) };
    private readonly Image image = new() { Stretch = Stretch.Uniform, MaxWidth = 1000, MaxHeight = 720, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button retry = new() { Content = "Retry image", Visibility = Visibility.Collapsed };
    private readonly OperationChannel loading = new();
    private readonly PageMediaReference reference;
    private readonly DocumentMediaSession session;
    private readonly CancellationToken lifetime;
    private bool hasImage;
    internal bool IsLoading => loading.Snapshot.IsBusy;
    internal event Action? Changed;
    internal ImageCard(PageMediaReference reference, DocumentMediaSession session, CancellationToken lifetime)
    {
        this.reference = reference; this.session = session; this.lifetime = lifetime;
        View.Children.Add(status); View.Children.Add(image); View.Children.Add(retry);
        retry.Click += async (_, _) => await LoadAsync();
        loading.Changed += () => View.DispatcherQueue.TryEnqueue(Refresh);
    }
    private void Refresh()
    {
        var snapshot = loading.Snapshot;
        status.Text = hasImage ? reference.Label : "IMAGE · " + snapshot.Phase.ToString().ToUpperInvariant();
        retry.Visibility = snapshot.Phase is OperationPhase.Error or OperationPhase.TimedOut or OperationPhase.Stopped ? Visibility.Visible : Visibility.Collapsed;
        Changed?.Invoke();
    }
    internal void SetEnabled(bool isEnabled)
    {
        View.Visibility = isEnabled ? Visibility.Visible : Visibility.Collapsed;
        if (!isEnabled) { Stop(); return; }
        if (!hasImage && !loading.Snapshot.IsBusy) _ = LoadAsync();
    }
    private async Task LoadAsync()
    {
        if (lifetime.IsCancellationRequested || loading.Snapshot.IsBusy) return;
        using var operation = loading.Begin(TimeSpan.FromSeconds(25), lifetime);
        try
        {
            var raster = await operation.RunAsync(token => session.GetImageAsync(reference.Url, token));
            var source = await operation.RunAsync(_ => NativeImages.LoadAsync(raster.Png));
            operation.Publish(() => { image.Source = source; hasImage = true; });
        }
        catch (OperationCanceledException) { operation.Finish(OperationPhase.Stopped); }
        catch (Exception error) when (error is IOException or InvalidDataException or HttpRequestException or NotSupportedException or FormatException or ArgumentException or System.Runtime.InteropServices.COMException)
        { operation.Finish(OperationPhase.Error, "image." + error.GetType().Name); }
    }
    internal void Stop() => loading.Stop();
}
