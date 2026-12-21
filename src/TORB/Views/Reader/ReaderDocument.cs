using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.UI.Text;
namespace TORB.Desktop;
internal sealed partial class ReaderDocument : IAsyncDisposable
{
    internal RichTextBlock View { get; } = new() { IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap, MaxWidth = 1100, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly DocumentMediaSession media;
    private readonly CancellationTokenSource lifetime = new();
    private readonly List<(Inline Text, int Start, int Length)> textInlines = [];
    private readonly List<ImageCard> imageCards = [];
    private readonly List<VideoCard> videoCards = [];
    private bool isDisposed, areImagesEnabled, areVideosEnabled;
    private readonly Paragraph paragraph = new();
    private readonly List<(Inline Item, PageMediaKind? Kind)> content = [];
    internal int PendingMedia => imageCards.Count(card => card.IsLoading) + videoCards.Count(card => card.IsLoading);
    internal event Action? MediaChanged;
    private void OnMediaChanged() => MediaChanged?.Invoke();
    private AppearanceSettings settings;
    internal ReaderDocument(TextPage page, TorWebClient transport, AppearanceSettings settings, Func<string, Task> navigate, PageResources? resources = null)
    {
        this.settings = settings;
        media = new(transport, resources);
        View.FontFamily = LocalFonts.Resolve(settings.ReaderFont ?? page.BodyStyle?.FontFamily);
        View.FontSize = (settings.IsReaderSizeCustom ? settings.ReaderSize : (double?)page.BodyStyle?.FontSize ?? settings.ReaderSize) * 96 / 72;
        View.LineHeight = View.FontSize * (settings.IsReaderLineHeightCustom ? settings.ReaderLineHeight : (double?)page.BodyStyle?.LineHeight ?? settings.ReaderLineHeight);
        View.CharacterSpacing = (int)Math.Round(settings.ReaderSpacing / settings.ReaderSize * 1000);
        View.Foreground = Brush(ReadColor("text") ?? (settings.Mode == "dark" ? Windows.UI.Color.FromArgb(255, 240, 240, 240) : Windows.UI.Color.FromArgb(255, 25, 27, 30)));
        View.Blocks.Add(paragraph);
        int textOffset = 0;
        foreach (var span in page.Spans)
        {
            if (span.Media is { } reference)
            {
                if (resources?.Allows(new Uri(reference.Url), reference.Kind.ToString()) == false) continue;
                var card = CreateMedia(reference);
                if (card != null) content.Add((new InlineUIContainer { Child = card }, reference.Kind));
                continue;
            }
            Inline text = CreateText(span, navigate);
            textInlines.Add((text, textOffset, span.Text.Length));
            textOffset += span.Text.Length;
            paragraph.Inlines.Add(text); content.Add((text, null));
        }
        SetMedia(settings.ShowPageImages, settings.ShowPageVideos);
    }
    private Inline CreateText(TextSpan span, Func<string, Task> navigate)
    {
        var run = new Run { Text = span.Text, Foreground = View.Foreground, FontWeight = span.Bold || span.Heading > 0 ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            FontStyle = span.Italic ? FontStyle.Italic : FontStyle.Normal };
        if (span.Heading > 0) run.FontSize = View.FontSize * (1.8 - .15 * Math.Clamp(span.Heading - 1, 0, 5));
        if (span.Site is { } style)
        {
            run.FontFamily = LocalFonts.Resolve(settings.ReaderFont ?? style.FontFamily);
            if (!settings.IsReaderSizeCustom) run.FontSize = (double)style.FontSize * 96 / 72;
            run.CharacterSpacing = (int)Math.Round((settings.IsReaderSpacingCustom ? settings.ReaderSpacing : (double)style.LetterSpacing) / (run.FontSize * .75) * 1000);
        }
        if (ReadColor(span.Heading > 0 ? "h" + span.Heading : span.Bold || span.Emphasis ? "strong" : "text") is { } overrideColor)
            run.Foreground = Brush(overrideColor);
        else if (span.Site is { } site) run.Foreground = Brush(Windows.UI.Color.FromArgb(site.Color.A, site.Color.R, site.Color.G, site.Color.B));
        if (span.Link == null) return run;
        var link = new Hyperlink { Foreground = Brush(ReadColor("link") ?? (settings.Mode == "dark" ? Windows.UI.Color.FromArgb(255, 158, 205, 255) : Windows.UI.Color.FromArgb(255, 20, 68, 130))) };
        run.ClearValue(TextElement.ForegroundProperty);
        link.Inlines.Add(run);
        link.Click += async (_, _) => { if (!isDisposed) await navigate(span.Link); };
        return link;
    }
    internal Windows.UI.Color? ReadColor(string key) => settings.ReaderColors.TryGetValue(key, out var hex)
        ? Windows.UI.Color.FromArgb(255, Convert.ToByte(hex.Substring(1, 2), 16), Convert.ToByte(hex.Substring(3, 2), 16), Convert.ToByte(hex.Substring(5, 2), 16)) : null;
    private static SolidColorBrush Brush(Windows.UI.Color color) => new(color);
    internal void SetReadingPriority(bool isEnabled)
    {
        View.TextHighlighters.Clear();
        if (!isEnabled) return;
        byte opacity = (byte)(settings.MenuOpacity * 255);
        var tint = settings.Mode == "dark" ? Windows.UI.Color.FromArgb(opacity, 24, 27, 32) : Windows.UI.Color.FromArgb(opacity, 248, 246, 240);
        var colors = new Dictionary<Windows.UI.Color, TextHighlighter>();
        foreach (var (text, start, length) in textInlines)
        {
            if (length == 0) continue;
            var foreground = text.Foreground as SolidColorBrush ?? (SolidColorBrush)View.Foreground;
            if (!colors.TryGetValue(foreground.Color, out var highlight))
            {
                highlight = new TextHighlighter { Background = Brush(tint), Foreground = foreground };
                colors.Add(foreground.Color, highlight); View.TextHighlighters.Add(highlight);
            }
            // TextRange counts text characters; TextPointer offsets also include element boundaries.
            // Inline UI containers do not consume characters in this native highlight index.
            highlight.Ranges.Add(new TextRange { StartIndex = start, Length = length });
        }
    }
    internal void SetMedia(bool hasImages, bool hasVideos)
    {
        if (areImagesEnabled == hasImages && areVideosEnabled == hasVideos) return;
        foreach (var card in imageCards) card.SetEnabled(hasImages);
        foreach (var card in videoCards) card.SetEnabled(hasVideos);
        int visibleIndex = 0;
        foreach (var (item, kind) in content)
        {
            if (kind == null) { visibleIndex++; continue; }
            bool shouldShow = kind == PageMediaKind.Image ? hasImages : hasVideos;
            bool isAttached = paragraph.Inlines.Contains(item);
            // Collapsing a child does not remove its cached inline object metrics from the text layout.
            if (shouldShow && !isAttached) paragraph.Inlines.Insert(visibleIndex, item);
            else if (!shouldShow && isAttached) paragraph.Inlines.Remove(item);
            if (shouldShow) visibleIndex++;
        }
        if (areVideosEnabled && !hasVideos) _ = media.ClearVideosAsync();
        areImagesEnabled = hasImages; areVideosEnabled = hasVideos;
    }
    private UIElement? CreateMedia(PageMediaReference reference)
    {
        if (reference.Kind == PageMediaKind.Image && imageCards.Count < 12)
        { var card = new ImageCard(reference, media, lifetime.Token); card.Changed += OnMediaChanged; imageCards.Add(card); return card.View; }
        if (reference.Kind == PageMediaKind.Video && videoCards.Count < 4)
        { var card = new VideoCard(reference, media, lifetime.Token); card.Changed += OnMediaChanged; videoCards.Add(card); return card.View; }
        return null;
    }
    internal void StopMedia()
    {
        foreach (var card in imageCards) card.Stop();
        foreach (var card in videoCards) card.Stop();
    }
    public async ValueTask DisposeAsync()
    {
        if (isDisposed) return;
        isDisposed = true; lifetime.Cancel();
        foreach (var card in videoCards) card.Dispose();
        media.Cancel(); await media.CloseAsync(); lifetime.Dispose();
    }
}
