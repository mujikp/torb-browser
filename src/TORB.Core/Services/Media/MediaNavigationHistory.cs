namespace TORB;
internal sealed class MediaNavigationHistory
{
    private const int MAX_ENTRIES = 2000;
    private readonly List<string> entries = [];
    private int position = -1;
    internal string? Current => position < 0 ? null : entries[position];
    internal bool CanPrevious => position > 0;
    internal void Clear() { entries.Clear(); position = -1; }
    internal void Record(string file)
    {
        if (string.Equals(Current, file, StringComparison.OrdinalIgnoreCase)) return;
        if (position + 1 < entries.Count) entries.RemoveRange(position + 1, entries.Count - position - 1);
        entries.Add(file); position++;
        if (entries.Count > MAX_ENTRIES) { entries.RemoveAt(0); position--; }
    }
    internal bool TryPrevious(out string? file) => Move(-1, out file);
    internal bool TryNext(out string? file) => Move(1, out file);
    private bool Move(int direction, out string? file)
    {
        int target = position + direction;
        if (target < 0 || target >= entries.Count) { file = null; return false; }
        position = target; file = entries[position]; return true;
    }
}
