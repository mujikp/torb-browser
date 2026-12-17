namespace TORB;

public sealed record PageMediaReference(string Url, PageMediaKind Kind, string Label, string? PosterUrl = null, bool Loop = false);
