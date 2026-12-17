namespace TORB;

public sealed record AppearanceSettings(string Mode = "light", string? BackgroundFile = null, double MenuOpacity = .88, string? SlideshowFolder = null, double HoldSeconds = 15, double FadeSeconds = 2, bool RandomOrder = false, string? VideoFolder = null, string? VideoFile = null, bool ShowBackgroundImages = true, bool ShowBackgroundVideos = true, bool IsBackgroundMuted = true, bool ShowPageImages = false, bool ShowPageVideos = false);
