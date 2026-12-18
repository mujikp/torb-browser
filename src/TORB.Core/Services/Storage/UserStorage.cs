using ConvenienceApps;
namespace TORB;

internal static class UserStorage
{
    internal static string BookmarksFile()
    {
        var file = Path.Combine(Path.GetDirectoryName(AppearanceStore.DefaultDirectory)!, "bookmarks.json");
        var previous = Path.Combine(AppContext.BaseDirectory, "data", "bookmarks.json");
        if (!File.Exists(file) && File.Exists(previous))
        {
            var old = new BookmarkStore(previous);
            if (old.LoadFailed)
                return previous;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            AtomicTextFile.WriteAllText(file, File.ReadAllText(previous));
        }
        return file;
    }
}
