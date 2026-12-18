using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
namespace TORB.Desktop;
internal static class NativeImages
{
    internal static async Task<BitmapImage> LoadAsync(byte[] png)
    {
        using var stream = new MemoryStream(png, false).AsRandomAccessStream();
        var image = new BitmapImage();
        await image.SetSourceAsync(stream);
        return image;
    }
}
