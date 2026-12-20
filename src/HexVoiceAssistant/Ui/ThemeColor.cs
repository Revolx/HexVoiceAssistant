using System.Drawing;

namespace HexVoiceAssistant;

/// <summary>
/// Colour maths shared by the custom accent theme: hex parsing/formatting, HSV conversion (the colour wheel),
/// WCAG relative luminance/contrast, and the small contrast guard used to keep a chosen accent readable.
/// All members are pure so the custom-theme derivation can be unit tested without a desktop.
/// </summary>
public static class ThemeColor
{
    public const string DefaultAccentHex = "#7C5CFF";
    public const string DefaultGradientEndHex = "#FF6FB5";

    /// <summary>The dark ink used on bright accents; the alternative is white.</summary>
    public static readonly Color DarkInk = Color.FromArgb(255, 0x0B, 0x0E, 0x14);

    /// <summary>Returns a canonical upper-case #RRGGBB string for the colour (alpha is ignored).</summary>
    public static string ToHex(Color color) =>
        "#" + color.R.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)
            + color.G.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)
            + color.B.ToString("X2", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Parses #RRGGBB, RRGGBB, #RGB or RGB (case-insensitive, surrounding whitespace ignored).
    /// Returns false for anything else instead of guessing.
    /// </summary>
    public static bool TryParseHex(string? text, out Color color)
    {
        color = Color.Empty;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var raw = text.Trim();
        if (raw.StartsWith("#", StringComparison.Ordinal)) raw = raw.Substring(1);
        else if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) raw = raw.Substring(2);
        if (raw.Length == 3) raw = string.Concat(raw[0], raw[0], raw[1], raw[1], raw[2], raw[2]);
        if (raw.Length != 6) return false;
        foreach (var ch in raw)
        {
            if (!Uri.IsHexDigit(ch)) return false;
        }
        var rgb = int.Parse(raw, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture);
        color = Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        return true;
    }

    /// <summary>Parses a hex colour, falling back to another hex string (or the default accent) when invalid.</summary>
    public static Color ParseHex(string? text, string fallbackHex = DefaultAccentHex)
    {
        if (TryParseHex(text, out var color)) return color;
        if (TryParseHex(fallbackHex, out var fallback)) return fallback;
        return Color.FromArgb(255, 0x7C, 0x5C, 0xFF);
    }

    /// <summary>Canonicalises a stored hex string; invalid strings become the fallback (never null).</summary>
    public static string NormalizeHex(string? text, string fallbackHex = DefaultAccentHex)
    {
        if (TryParseHex(text, out var color)) return ToHex(color);
        return TryParseHex(fallbackHex, out var fallback) ? ToHex(fallback) : DefaultAccentHex;
    }

    /// <summary>WCAG 2.x relative luminance (sRGB, 0 = black, 1 = white).</summary>
    public static double Luminance(Color color)
    {
        static double Linear(byte channel)
        {
            var c = channel / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));
    }

    /// <summary>WCAG contrast ratio, from 1 (identical luminance) to 21 (black on white).</summary>
    public static double ContrastRatio(Color first, Color second)
    {
        var a = Luminance(first);
        var b = Luminance(second);
        var lighter = Math.Max(a, b);
        var darker = Math.Min(a, b);
        return (lighter + 0.05) / (darker + 0.05);
    }

    /// <summary>
    /// Picks white or <see cref="DarkInk"/> for text drawn over the supplied backgrounds: whichever has the
    /// higher worst-case WCAG contrast. Ties prefer white. Passing both gradient ends keeps button labels
    /// readable across the whole fill.
    /// </summary>
    public static Color ChooseInk(params Color[] backgrounds)
    {
        if (backgrounds is null || backgrounds.Length == 0) return Color.White;
        var whiteScore = double.MaxValue;
        var darkScore = double.MaxValue;
        foreach (var background in backgrounds)
        {
            if (background.A == 0) continue;
            whiteScore = Math.Min(whiteScore, ContrastRatio(Color.White, background));
            darkScore = Math.Min(darkScore, ContrastRatio(DarkInk, background));
        }
        if (whiteScore == double.MaxValue) return Color.White;
        return darkScore > whiteScore ? DarkInk : Color.White;
    }

    /// <summary>Blends two ARGB colours without changing alpha (amount 0 = from, 1 = to).</summary>
    public static Color Blend(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0d, 1d);
        return Color.FromArgb(
            from.A,
            (int)Math.Round(from.R + ((to.R - from.R) * amount)),
            (int)Math.Round(from.G + ((to.G - from.G) * amount)),
            (int)Math.Round(from.B + ((to.B - from.B) * amount)));
    }

    /// <summary>
    /// Moves the colour towards white (on a dark background) or black (on a light background) until it reaches
    /// the requested contrast ratio. Already-readable colours are returned unchanged, so normal choices are
    /// never altered.
    /// </summary>
    public static Color EnsureContrast(Color color, Color against, double minRatio)
    {
        if (minRatio <= 1d || ContrastRatio(color, against) >= minRatio) return color;
        var toward = Luminance(against) < 0.5 ? Color.White : Color.Black;
        if (ContrastRatio(toward, against) < minRatio) return toward;
        var low = 0d;
        var high = 1d;
        for (var i = 0; i < 24; i++)
        {
            var mid = (low + high) / 2d;
            if (ContrastRatio(Blend(color, toward, mid), against) >= minRatio) high = mid;
            else low = mid;
        }
        return Blend(color, toward, high);
    }

    /// <summary>
    /// Returns how far a surface may blend towards an accent before the foreground text drops below the
    /// requested contrast ratio. Used by the hero wash and the accent tints so bright/dark extremes never
    /// swallow the text: normal accents blend by the full desired amount, extreme ones are capped.
    /// </summary>
    public static double MaxSafeBlendAmount(Color from, Color to, double desiredAmount, Color foreground, double minContrast)
    {
        desiredAmount = Math.Clamp(desiredAmount, 0d, 1d);
        if (desiredAmount <= 0d) return 0d;
        if (ContrastRatio(Blend(from, to, desiredAmount), foreground) >= minContrast) return desiredAmount;
        if (ContrastRatio(from, foreground) < minContrast) return 0d;
        var low = 0d;
        var high = desiredAmount;
        for (var i = 0; i < 24; i++)
        {
            var mid = (low + high) / 2d;
            if (ContrastRatio(Blend(from, to, mid), foreground) >= minContrast) low = mid;
            else high = mid;
        }
        return low;
    }

    /// <summary>Converts RGB to HSV: hue in [0, 360), saturation and value in [0, 1].</summary>
    public static void RgbToHsv(Color color, out double hue, out double saturation, out double value)
    {
        var r = color.R / 255d;
        var g = color.G / 255d;
        var b = color.B / 255d;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        hue = 0d;
        if (delta > 1e-9)
        {
            if (max == r) hue = 60d * (((g - b) / delta) % 6d);
            else if (max == g) hue = 60d * (((b - r) / delta) + 2d);
            else hue = 60d * (((r - g) / delta) + 4d);
        }
        if (hue < 0d) hue += 360d;
        if (hue >= 360d) hue -= 360d;
        saturation = max <= 1e-9 ? 0d : delta / max;
        value = max;
    }

    /// <summary>Converts HSV (hue degrees, saturation 0-1, value 0-1) to an opaque RGB colour.</summary>
    public static Color HsvToRgb(double hue, double saturation, double value)
    {
        hue = ((hue % 360d) + 360d) % 360d;
        saturation = Math.Clamp(saturation, 0d, 1d);
        value = Math.Clamp(value, 0d, 1d);
        var chroma = value * saturation;
        var x = chroma * (1d - Math.Abs(((hue / 60d) % 2d) - 1d));
        var m = value - chroma;
        double r = 0d, g = 0d, b = 0d;
        switch ((int)Math.Floor(hue / 60d) % 6)
        {
            case 0: r = chroma; g = x; break;
            case 1: r = x; g = chroma; break;
            case 2: g = chroma; b = x; break;
            case 3: g = x; b = chroma; break;
            case 4: r = x; b = chroma; break;
            default: r = chroma; b = x; break;
        }
        return Color.FromArgb(
            255,
            (int)Math.Round((r + m) * 255d),
            (int)Math.Round((g + m) * 255d),
            (int)Math.Round((b + m) * 255d));
    }
}
