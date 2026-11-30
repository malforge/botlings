using System.Globalization;

namespace Botlings.Server;

/// <summary>Reads a colour an agent asks for as a hue; botlings keep their own saturation and lightness.</summary>
public static class ColorHue
{
    static readonly Dictionary<string, int> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["red"] = 0, ["orange"] = 28, ["amber"] = 42, ["yellow"] = 54, ["lime"] = 85, ["green"] = 120,
        ["mint"] = 150, ["teal"] = 175, ["cyan"] = 188, ["sky"] = 200, ["blue"] = 220, ["indigo"] = 240,
        ["violet"] = 262, ["purple"] = 280, ["magenta"] = 305, ["pink"] = 330, ["rose"] = 345,
    };

    /// <summary>Whether the colour asked for is white, which botlings show as an untinted shell rather than a hue.</summary>
    public static bool IsWhite(string color) =>
        color.Trim() is var text && (text.Equals("white", StringComparison.OrdinalIgnoreCase) || text.Equals("#FFFFFF", StringComparison.OrdinalIgnoreCase));

    public static int? Parse(string color)
    {
        var text = color.Trim();
        if (Names.TryGetValue(text, out var named))
            return named;
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var degrees))
            return ((degrees % 360) + 360) % 360;
        if (text.StartsWith('#') && text.Length == 7
            && int.TryParse(text[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            return FromRgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        return null;
    }

    static int? FromRgb(int r8, int g8, int b8)
    {
        double r = r8 / 255.0, g = g8 / 255.0, b = b8 / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        if (d == 0)
            return null; // Greys have no hue.
        double h = max == r ? (g - b) / d % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return ((int)Math.Round(h * 60) + 360) % 360;
    }
}
