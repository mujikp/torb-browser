using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
namespace TORB.Desktop;
internal sealed partial class BrowserWindow
{
    private void AddColorSettings()
    {
        foreach (string key in new[] { "text", "background", "strong", "link", "h1", "h2", "h3", "h4", "h5", "h6" })
        {
            var row = Row();
            row.Children.Add(CommandAsync("Color: " + key, () => ChooseColorAsync(key)));
            row.Children.Add(CommandAsync("Reset", async () =>
            {
                var colors = new Dictionary<string, string>(Appearance.ReaderColors); colors.Remove(key);
                await UpdateAppearanceAsync(Appearance with { ReaderColors = colors }, true);
            }, risk: true));
            settingsBody.Children.Add(row);
        }
    }
    private async Task ChooseColorAsync(string key)
    {
        var picker = new ColorPicker { IsAlphaEnabled = false, IsMoreButtonVisible = false, Color = document?.ReadColor(key) ?? Microsoft.UI.Colors.Black };
        var dialog = new ContentDialog { Title = T("Color: " + key), Content = picker, PrimaryButtonText = T("Apply"), CloseButtonText = T("Cancel"), XamlRoot = root.XamlRoot };
        if (await ShowModalAsync(dialog, runtime.Lifetime) != ContentDialogResult.Primary) return;
        var colors = new Dictionary<string, string>(Appearance.ReaderColors) { [key] = $"#{picker.Color.R:X2}{picker.Color.G:X2}{picker.Color.B:X2}" };
        await UpdateAppearanceAsync(Appearance with { ReaderColors = colors }, true);
    }
}
