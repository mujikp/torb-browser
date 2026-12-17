using System.Drawing;

namespace TORB;

public sealed record ThemePalette(Color Chrome, Color Surface, Color Text, Color Muted, Color Link, Color Border, Color Selection)
{
    public static ThemePalette For(string mode) => mode switch
    {
        "dark" => new(Color.FromArgb(24, 27, 34), Color.FromArgb(32, 36, 44), Color.FromArgb(236, 239, 245), Color.FromArgb(181, 190, 206), Color.FromArgb(143, 193, 255), Color.FromArgb(96, 111, 137), Color.FromArgb(58, 77, 108)),
        "sepia" => new(Color.FromArgb(235, 222, 198), Color.FromArgb(251, 242, 222), Color.FromArgb(61, 46, 29), Color.FromArgb(103, 84, 61), Color.FromArgb(48, 80, 121), Color.FromArgb(150, 126, 91), Color.FromArgb(214, 197, 162)),
        _ => new(Color.FromArgb(245, 246, 248), Color.White, Color.FromArgb(35, 42, 51), Color.FromArgb(83, 94, 110), Color.FromArgb(41, 79, 131), Color.FromArgb(125, 139, 158), Color.FromArgb(214, 227, 246))
    };
}
