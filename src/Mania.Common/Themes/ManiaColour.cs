using System.Globalization;

namespace Mania.Common.Themes;

/// <summary>Sums on colours written as #RRGGBB.</summary>
public static class ManiaColour
{
    /// <summary>The colour as #RRGGBB in capitals, or null when the text isn't one.</summary>
    public static string? Valid(string? colour) =>
        colour is { Length: 7 } && colour[0] == '#' && colour.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0
            ? colour.ToUpperInvariant() : null;

    private static (byte R, byte G, byte B) Rgb(string colour)
    {
        var c = Valid(colour) ?? throw new ArgumentException($"\"{colour}\" isn't a colour such as #12AB34.", nameof(colour));
        return (byte.Parse(c.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(c.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(c.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    /// <summary>A colour part of the way from one to another: 0 gives the first, 1 the second.</summary>
    public static string Mix(string from, string to, double amount)
    {
        var (r1, g1, b1) = Rgb(from);
        var (r2, g2, b2) = Rgb(to);
        int Part(byte a, byte b) => (int)Math.Round(a + (b - a) * Math.Clamp(amount, 0, 1));
        return $"#{Part(r1, r2):X2}{Part(g1, g2):X2}{Part(b1, b2):X2}";
    }

    /// <summary>How bright a colour looks, from 0 (black) to 1 (white), as WCAG measures it.</summary>
    public static double Luminance(string colour)
    {
        var (r, g, b) = Rgb(colour);
        static double Linear(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(r) + 0.7152 * Linear(g) + 0.0722 * Linear(b);
    }

    /// <summary>The WCAG contrast between two colours, from 1 (the same) to 21. Words want 4.5 or more.</summary>
    public static double Contrast(string a, string b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>The colour, lightened towards white only as far as it takes to read against a dark background.</summary>
    public static string Readable(string colour, string background)
    {
        for (var step = 0; step <= 20; step++)
        {
            var lifted = Mix(colour, "#FFFFFF", step * 0.05);
            if (Contrast(lifted, background) >= 4.5)
                return lifted;
        }
        return "#FFFFFF";
    }
}
