using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
namespace TORB.Desktop;
internal sealed partial class BrowserWindow
{
    private AppearanceSettings PageAppearance => Appearance with
    {
        ShowPageImages = Appearance.ShowPageImages || runtime.ActiveTab.Resources?.AutoImages == true,
        ShowPageVideos = Appearance.ShowPageVideos || runtime.ActiveTab.Resources?.AutoVideos == true
    };
    private AppearanceSettings CssAppearance => isReadingPriority ? PageAppearance : PageAppearance with { PageTransparency = 1 };
    private async Task RefreshCssAppearanceAsync()
    {
        if (!runtime.IsReady || runtime.CurrentPage is not { IsCssEnabled: true } page) return;
        var version = runtime.DocumentVersion;
        var offset = await cssDocument.ReadScrollAsync();
        if (isClosing || version != runtime.DocumentVersion || !runtime.IsReady) return;
        await cssDocument.ShowAsync(page, runtime.CurrentTransport, CssAppearance, offset ?? runtime.ActiveTab.ScrollOffset, runtime.ActiveTab.Resources);
    }
    private AppearanceSettings ReaderAppearance(TextPage page) => page.IsCssEnabled
        ? Appearance with { ShowPageImages = false, ShowPageVideos = false } : PageAppearance;
    private void RefreshCssStatus()
    {
        if (isClosing) return;
        bool hasCss = runtime.CurrentPage?.IsCssEnabled == true;
        bool hasFailed = cssDocument.Rendering.Snapshot.Phase is OperationPhase.Error or OperationPhase.TimedOut or OperationPhase.Stopped || cssDocument.Warning?.StartsWith("css.process.") == true;
        bool isPending = cssDocument.Rendering.Snapshot.IsBusy;
        scroll.Visibility = !hasCss || hasFailed || isPending ? Visibility.Visible : Visibility.Collapsed;
        cssDocument.View.IsHitTestVisible = !isPending;
        cssDocument.View.Visibility = hasCss && !hasFailed ? Visibility.Visible : Visibility.Collapsed;
        RefreshStatus();
        if (!isPending && hasCss) OfferResources();
    }
    private void AppendCssStatus()
    {
        if (runtime.CurrentPage?.IsCssEnabled != true) return;
        var render = cssDocument.Rendering.Snapshot;
        string detail = render.IsBusy ? "CSS LOADING" : render.Phase is OperationPhase.Error or OperationPhase.TimedOut or OperationPhase.Stopped
            ? "CSS " + render.Phase.ToString().ToUpperInvariant() + " · READING VIEW · " + render.ErrorCode
            : cssDocument.Warning == "css.host.blocked" ? "CSS · HOST BLOCKED" : cssDocument.Warning != null ? "CSS · " + cssDocument.Warning : "";
        if (detail.Length > 0) feedback.Text += " · " + detail;
    }
    private async Task PlayCssVideoAsync(PageMediaReference reference, CancellationToken token)
    {
        var media = new DocumentMediaSession(runtime.CurrentTransport, runtime.ActiveTab.Resources);
        using var card = new VideoCard(reference, media, token);
        card.SetEnabled(true);
        var dialog = new ContentDialog { Title = reference.Label, Content = card.View, CloseButtonText = T("Close") };
        dialog.Opened += async (_, _) => await card.PlayAsync();
        try { await ShowModalAsync(dialog, token); }
        finally { card.Stop(); card.SetEnabled(false); await media.CloseAsync(); }
    }
}
