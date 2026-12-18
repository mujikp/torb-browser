using Windows.Storage.Pickers;
namespace TORB.Desktop;
internal sealed partial class BrowserWindow
{
    private async Task PickBackgroundAsync(string kind)
    {
        try
        {
            nint handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
            if (kind is "images" or "videos")
            {
                var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.PicturesLibrary }; picker.FileTypeFilter.Add("*");
                WinRT.Interop.InitializeWithWindow.Initialize(picker, handle);
                var folder = await picker.PickSingleFolderAsync();
                if (folder == null) return;
                await UpdateAppearanceAsync(Appearance with { BackgroundFile = null, SlideshowFolder = kind == "images" ? folder.Path : null, VideoFolder = kind == "videos" ? folder.Path : null, VideoFile = null, ShowBackgroundImages = true, ShowBackgroundVideos = true });
                return;
            }
            var filePicker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.PicturesLibrary };
            foreach (var extension in kind == "image" ? new[] { ".png", ".jpg", ".jpeg" } : new[] { ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm" }) filePicker.FileTypeFilter.Add(extension);
            WinRT.Interop.InitializeWithWindow.Initialize(filePicker, handle);
            var file = await filePicker.PickSingleFileAsync();
            if (file == null) return;
            if (kind == "video")
                await UpdateAppearanceAsync(Appearance with { BackgroundFile = null, SlideshowFolder = null, VideoFolder = null, VideoFile = file.Path, ShowBackgroundVideos = true });
            else
            {
                var png = await Task.Run(() => SafeRasterDecoder.EncodeBackground(file.Path));
                runtime.Storage.Appearance.ImportPng(png);
                await background.ApplyAsync(Appearance, runtime.Storage.Appearance.BackgroundPath);
                RefreshLanguage();
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException or FormatException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Runtime.InteropServices.COMException)
        { mediaFeedback.Text = "BACKGROUND · ERROR · " + error.GetType().Name; }
    }
}
