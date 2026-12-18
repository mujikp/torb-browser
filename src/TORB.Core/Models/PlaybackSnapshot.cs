namespace TORB;
internal sealed record PlaybackSnapshot(PlaybackPhase Phase, string? Source)
{
    internal bool IsReady { get; init; }
    internal bool IsPlayRequested { get; init; }
    internal bool IsMuted { get; init; } = true;
    internal bool IsVisible { get; init; } = true;
    internal string? ErrorCode { get; init; }
    internal string? SkippedSource { get; init; }
    internal string? SkippedError { get; init; }
    internal int SkippedCount { get; init; }
}
