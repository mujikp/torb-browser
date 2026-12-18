namespace TORB;

internal sealed record RuntimeLimits
{
    internal TimeSpan Navigation { get; init; } = TimeSpan.FromSeconds(30);
    internal TimeSpan TorNavigation { get; init; } = TimeSpan.FromSeconds(120);
    internal TimeSpan Presentation { get; init; } = TimeSpan.FromSeconds(8);
    internal TimeSpan Connection { get; init; } = TimeSpan.FromMinutes(3);
    internal TimeSpan Images { get; init; } = TimeSpan.FromSeconds(25);
    internal TimeSpan Video { get; init; } = TimeSpan.FromSeconds(90);
}
