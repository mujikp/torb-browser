using Microsoft.UI.Xaml.Media;
namespace TORB.Desktop;
internal static class LocalFonts
{
    internal static readonly string[] Names = ReadNames();
    private static string[] ReadNames()
    {
        using var fonts = new System.Drawing.Text.InstalledFontCollection();
        return fonts.Families.Select(font => font.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray();
    }
    internal static FontFamily Resolve(string? requested)
    {
        // HTML font families never become font URIs or filesystem paths.
        var name = requested?.Split(',').Select(part => part.Trim(' ', '\'', '"'))
            .Select(part => Names.FirstOrDefault(local => local.Equals(part, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault(local => local != null);
        return new FontFamily(name ?? "Segoe UI");
    }
}
