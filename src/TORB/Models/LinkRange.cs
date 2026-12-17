using System.Drawing;

namespace TORB;

public record LinkRange(int Start, int Length, string Url, string FontFamily = "Times New Roman", decimal FontSize = 12, decimal LineHeight = 1.2m);
