using System.Text.Json;
using ConvenienceApps;
namespace TORB;

public sealed class AppearanceStore
{
    public static string DefaultDirectory => OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "TORB", "appearance")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TORB", "appearance");
    private readonly string directory;
    public AppearanceSettings Current { get; private set; } = new();
    public bool LoadFailed
    {
        get;
    }
    public string? BackgroundPath => Current.BackgroundFile is { } file ? Path.Combine(directory, file) : null;
    public AppearanceStore(string? directory = null)
    {
        this.directory = Path.GetFullPath(directory ?? DefaultDirectory);
        var path = Path.Combine(this.directory, "appearance.json");
        if (!File.Exists(path))
            return;
        try
        {
            if (new FileInfo(path).Length > 4096)
                throw new InvalidDataException();
            var value = JsonSerializer.Deserialize<AppearanceSettings>(File.ReadAllText(path)) ?? throw new InvalidDataException();
            Validate(value);
            Current = value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { LoadFailed = true; }
    }
    private static void Validate(AppearanceSettings value)
    {
        string[] colorKeys = ["text", "background", "strong", "link", "h1", "h2", "h3", "h4", "h5", "h6"];
        if (value.ReaderColors == null || value.ReaderColors.Count > 10 || value.ReaderColors.Any(pair =>
            !colorKeys.Contains(pair.Key) || pair.Value == null || pair.Value.Length != 7 || pair.Value[0] != '#' || !pair.Value.Skip(1).All(Uri.IsHexDigit)))
            throw new InvalidDataException("Invalid reading colors.");
        if (value.Language is not ("en" or "ja") || (value.ReaderFont?.Length ?? 0) > 100 ||
            !double.IsFinite(value.ReaderSize) || value.ReaderSize is < 8 or > 72 ||
            !double.IsFinite(value.ReaderSpacing) || value.ReaderSpacing is < -2 or > 20 ||
            !double.IsFinite(value.ReaderLineHeight) || value.ReaderLineHeight is < 1 or > 3)
            throw new InvalidDataException("Invalid language or reading preferences.");
        if (value.PageTransparency is { } transparency && (!double.IsFinite(transparency) || transparency is < 0 or > 1))
            throw new InvalidDataException("Invalid page transparency.");
        if (value.Mode is not ("light" or "dark" or "sepia") || !double.IsFinite(value.MenuOpacity) || value.MenuOpacity < 0 || value.MenuOpacity > .98)
            throw new InvalidDataException("外観設定を読み込めません。");
        if (!double.IsFinite(value.HoldSeconds) || value.HoldSeconds < 1 || value.HoldSeconds > 3600 || !double.IsFinite(value.FadeSeconds) || value.FadeSeconds < .1 || value.FadeSeconds > 30 || (value.SlideshowFolder != null && !Path.IsPathRooted(value.SlideshowFolder)) || (value.VideoFolder != null && !Path.IsPathRooted(value.VideoFolder)) || (value.VideoFolder != null && value.SlideshowFolder != null))
            throw new InvalidDataException("背景の切替設定が不正です。");
        if (value.VideoFile is { } videoFile && (!Path.IsPathRooted(videoFile) || videoFile.Length > 4096 || !MediaFiles.IsVideoFile(videoFile)))
            throw new InvalidDataException("動画ファイルの参照が不正です。");
        if (value.VideoFile != null && (value.VideoFolder != null || value.SlideshowFolder != null))
            throw new InvalidDataException("背景の動画ファイルとフォルダは同時に指定できません。");
        if (value.BackgroundFile is { } file && (file != Path.GetFileName(file) || !file.StartsWith("background-", StringComparison.Ordinal) || !file.EndsWith(".png", StringComparison.Ordinal)))
            throw new InvalidDataException("背景画像の参照が不正です。");
    }
    public void Save(AppearanceSettings value)
    {
        Validate(value);
        if (LoadFailed)
            throw new InvalidDataException("外観設定の原本を保持しています。設定ファイルを確認してください。");
        Directory.CreateDirectory(directory);
        var json = JsonSerializer.Serialize(value);
        if (System.Text.Encoding.UTF8.GetByteCount(json) > 4096) throw new InvalidDataException("外観設定の保存容量を超えています。");
        AtomicTextFile.WriteAllText(Path.Combine(directory, "appearance.json"), json);
        Current = value;
    }
    // UI decodes and validates dimensions, then re-encodes a static PNG before calling this.
    public void ImportPng(byte[] bytes)
    {
        if (bytes.Length < 24 || bytes.Length > 20 * 1024 * 1024 || !bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            throw new InvalidDataException("20MB以内の画像を選んでください。");
        if (LoadFailed)
            throw new InvalidDataException("外観設定の原本を保持しています。");
        Directory.CreateDirectory(directory);
        var name = "background-" + Guid.NewGuid().ToString("N") + ".png";
        var path = Path.Combine(directory, name);
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(true);
        }
        Save(Current with
        {
            BackgroundFile = name,
            SlideshowFolder = null,
            VideoFolder = null,
            VideoFile = null,
            ShowBackgroundImages = true
        });
    }
}
