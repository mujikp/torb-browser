using AngleSharp.Dom;
using AngleSharp.Io;
namespace TORB;

internal sealed class NoPageCookies : ICookieProvider
{
    public string GetCookie(Url url) => "";
    // Page code must not acquire a cookie jar, including a transient one.
    public void SetCookie(Url url, string value)
    {
        BlockedWrites++;
    }
    internal int BlockedWrites
    {
        get; private set;
    }
}
