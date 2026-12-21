using System.Globalization;
namespace TORB;
internal static class CssReadingStyle
{
    internal static string Build(AppearanceSettings settings)
    {
        var declarations = new List<string>();
        string Number(double value) => value.ToString(CultureInfo.InvariantCulture);
        if (settings.ReaderFont is { } font) declarations.Add("font-family:" + Quote(font) + "!important");
        if (settings.IsReaderSizeCustom) declarations.Add("font-size:" + Number(settings.ReaderSize) + "pt!important");
        if (settings.IsReaderSpacingCustom) declarations.Add("letter-spacing:" + Number(settings.ReaderSpacing) + "pt!important");
        if (settings.IsReaderLineHeightCustom) declarations.Add("line-height:" + Number(settings.ReaderLineHeight) + "!important");
        var rules = new List<string> { "body,body *{" + string.Join(';', declarations) + "}" };
        foreach (var pair in settings.ReaderColors)
        {
            string selector = pair.Key switch { "text" => "body,body *:not(a)", "background" => "html,body", "strong" => "strong,b,em,mark", "link" => "a", _ => pair.Key };
            rules.Add(selector + "{" + (pair.Key=="background" ? "background-color:" : "color:") + pair.Value + "!important}");
        }
        if (settings.PreferTransparentBackground)
        {
            var tint = settings.ReaderColors.GetValueOrDefault("background") ??
                (settings.Mode == "dark" ? "#181b20" : settings.Mode == "sepia" ? "#f5ebd2" : "#ffffff");
            double opacity = settings.PageTransparency is { } transparency ? 1 - transparency : settings.MenuOpacity;
            string alpha = ((byte)Math.Round(opacity * 255)).ToString("X2", CultureInfo.InvariantCulture);
            // Important rules in a layer outrank unlayered site rules without fading text or links.
            rules.Add("@layer torb{html:root{background:" + tint + alpha + "!important}body,body *,*::before,*::after{background:transparent!important}}");
        }
        return string.Join('\n', rules);
    }
    private static string Quote(string value) => "\"" + string.Concat(value.Select(character => character is '\\' or '\"' or '<' or '>' or '\n' or '\r' ? "\\" + ((int)character).ToString("x", CultureInfo.InvariantCulture) + " " : character.ToString())) + "\"";
}
