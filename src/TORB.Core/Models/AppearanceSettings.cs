namespace TORB;

public sealed record AppearanceSettings(string Mode = "light", string? BackgroundFile = null, double MenuOpacity = .88, string? SlideshowFolder = null, double HoldSeconds = 15, double FadeSeconds = 2, bool RandomOrder = false, string? VideoFolder = null, string? VideoFile = null, bool ShowBackgroundImages = true, bool ShowBackgroundVideos = true, bool IsBackgroundMuted = true, bool ShowPageImages = false, bool ShowPageVideos = false)
{
    public IReadOnlyDictionary<string, string> ReaderColors { get; init; } = new Dictionary<string, string>();
    public bool PreferTransparentBackground { get; init; } = true;
    public double? PageTransparency { get; init; }
    public bool DefaultCssEnabled { get; init; }
    public bool DefaultScriptEnabled { get; init; }
    public bool AllowCssStylesheets { get; init; }
    public string Language { get; init; } = "en";
    public string? ReaderFont { get; init; }
    public bool IsReaderSizeCustom { get; init; }
    public bool IsReaderSpacingCustom { get; init; }
    public bool IsReaderLineHeightCustom { get; init; }
    public double ReaderSize { get; init; } = 13;
    public double ReaderSpacing { get; init; }
    public double ReaderLineHeight { get; init; } = 1.5;
}
