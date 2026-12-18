namespace TORB;

public static class MediaFiles
{
    public static bool IsVideoFile(string path) => new[] { ".mp4", ".m4v", ".mov", ".mkv", ".webm", ".avi", ".wmv" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    public static string[] List(string folder, bool video) => Directory.EnumerateFiles(folder).Where(p => (video ? new[] { ".mp4", ".m4v", ".mov", ".mkv", ".webm", ".avi", ".wmv" } : new[] { ".jpg", ".jpeg", ".png" }).Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase)).Take(2000).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
    public static int Next(int current, int count, bool random) => count < 2 ? 0 : random ? (current + 1 + Random.Shared.Next(count - 1)) % count : (current + 1) % count;
}
