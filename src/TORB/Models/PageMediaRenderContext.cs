namespace TORB;

public sealed record PageMediaRenderContext(int ViewportWidth, IReadOnlyDictionary<string, InlineImageData> Images, bool ShowImages, bool ShowVideos);
