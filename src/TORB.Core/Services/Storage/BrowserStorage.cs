namespace TORB;
internal sealed class BrowserStorage
{
    internal DomainPermissionStore Domains { get; }
    internal AppearanceStore Appearance { get; }
    internal BookmarkStore Bookmarks { get; }
    internal SiteRuleStore Sections { get; }
    internal BrowserStorage(string? root = null)
    {
        Domains = new(root ?? Path.GetDirectoryName(AppearanceStore.DefaultDirectory)!);
        if (root == null)
        {
            Appearance = new AppearanceStore();
            Bookmarks = new BookmarkStore(UserStorage.BookmarksFile());
            Sections = new SiteRuleStore();
            return;
        }
        root = Path.GetFullPath(root);
        Appearance = new AppearanceStore(Path.Combine(root, "appearance"));
        Bookmarks = new BookmarkStore(Path.Combine(root, "bookmarks.json"));
        Sections = new SiteRuleStore(Path.Combine(root, "site-rules.json"));
    }
}
