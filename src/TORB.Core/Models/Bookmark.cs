using System.Drawing;

namespace TORB;

public sealed record Bookmark(string Title, string Url)
{
    public override string ToString() => Title;
}
