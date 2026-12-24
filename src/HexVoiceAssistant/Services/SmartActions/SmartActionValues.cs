using System.Globalization;
using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

/// <summary>
/// Pure value parsing, validation and display for smart-action settings. Integers accept digit-group commas;
/// millisecond settings accept an optional ms/millisecond unit; booleans accept on/off/enable/disable/true/false;
/// choices accept canonical names and the catalog aliases (e.g. "dark mode" -> Dark).
/// </summary>
public static class SmartActionValues
{
    // 1,000 / 300 with an optional ms unit (also "300ms" and "300 milli seconds" after normalisation).
    private static readonly Regex IntegerPattern = new(
        @"^(?<num>\d{1,3}(?:,\d{3})+|\d+)(?:\s*(?<unit>ms|milliseconds?|milli\s*seconds?))?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Parses a spoken/written value into the canonical stored form, or returns a helpful error.</summary>
    public static bool TryParse(SmartSettingDefinition def, string? raw, out string canonical, out string? error)
    {
        canonical = string.Empty;
        error = null;
        var text = SmartActionText.Normalize(raw);
        if (text.Length == 0)
        {
            error = "Say a new value for " + def.DisplayName + ". Use " + DescribeRule(def) + ".";
            return false;
        }

        switch (def.Kind)
        {
            case SmartSettingKind.Boolean:
                if (TryParseBoolean(text, out var flag))
                {
                    canonical = flag ? "true" : "false";
                    return true;
                }
                error = "\"" + DisplayRaw(raw) + "\" isn't an on or off value for " + def.DisplayName + ". Say on or off.";
                return false;

            case SmartSettingKind.Choice:
                if (TryResolveChoice(def, text, out canonical)) return true;
                error = "\"" + DisplayRaw(raw) + "\" isn't a supported value for " + def.DisplayName + ". Use " + DescribeRule(def) + ".";
                return false;

            default:
                return TryParseInteger(def, raw, text, out canonical, out error);
        }
    }

    private static bool TryParseInteger(SmartSettingDefinition def, string? raw, string text, out string canonical, out string? error)
    {
        canonical = string.Empty;
        error = null;
        var match = IntegerPattern.Match(text);
        if (!match.Success)
        {
            error = "\"" + DisplayRaw(raw) + "\" isn't a valid value for " + def.DisplayName + ". Use " + DescribeRule(def) + ".";
            return false;
        }
        var digits = match.Groups["num"].Value.Replace(",", string.Empty);
        if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            error = "\"" + DisplayRaw(raw) + "\" isn't a valid value for " + def.DisplayName + ". Use " + DescribeRule(def) + ".";
            return false;
        }
        if (!def.IsMilliseconds && match.Groups["unit"].Success)
        {
            error = def.DisplayName + " doesn't take a unit. Use " + DescribeRule(def) + ".";
            return false;
        }
        if (number < def.Min || number > def.Max)
        {
            error = def.DisplayName + " must be " + DescribeRule(def) + ". " + DisplayRaw(raw) + " is out of range.";
            return false;
        }
        if (def.Step is int step && step > 1 && def.Min is int min && (number - min) % step != 0)
        {
            error = def.DisplayName + " must be " + DescribeRule(def) + ". " + DisplayRaw(raw) + " isn't allowed.";
            return false;
        }
        canonical = number.ToString(CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>True when <paramref name="canonical"/> is already a canonical value for the definition (used defensively by adapters).</summary>
    public static bool IsValidCanonical(SmartSettingDefinition def, string? canonical) =>
        TryParse(def, canonical, out var normalized, out _) && string.Equals(normalized, canonical, StringComparison.Ordinal);

    /// <summary>Maps a normalised choice name or alias (e.g. "dark mode", "left click", "double") to its canonical choice.</summary>
    public static bool TryResolveChoice(SmartSettingDefinition def, string? raw, out string canonical)
    {
        canonical = string.Empty;
        var text = SmartActionText.Normalize(raw);
        while (text.StartsWith("the ", StringComparison.Ordinal)) text = text.Substring(4).TrimStart();
        if (text.Length == 0) return false;
        foreach (var choice in def.Choices)
        {
            if (string.Equals(choice, text, StringComparison.OrdinalIgnoreCase))
            {
                canonical = choice;
                return true;
            }
        }
        if (def.ChoiceAliases.TryGetValue(text, out var aliasChoice))
        {
            canonical = aliasChoice;
            return true;
        }
        return false;
    }

    /// <summary>Short display for confirmation values: "300 ms", "On", "Dark", "Left", "1,000 ms".</summary>
    public static string Format(SmartSettingDefinition def, string canonical)
    {
        if (def.Kind == SmartSettingKind.Boolean) return canonical == "true" ? "On" : "Off";
        if (def.Kind == SmartSettingKind.Integer && int.TryParse(canonical, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            var text = number.ToString("N0", CultureInfo.InvariantCulture);
            return def.IsMilliseconds ? text + " ms" : text;
        }
        return canonical;
    }

    /// <summary>
    /// Compact display for parenthetical "was ..." and "Instruction said from ..., current is ..." text:
    /// plain digits for millisecond settings ("was 200"), otherwise the normal value display ("was Left", "was Off").
    /// </summary>
    public static string FormatCompact(SmartSettingDefinition def, string canonical)
    {
        if (def.Kind == SmartSettingKind.Integer && int.TryParse(canonical, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            return number.ToString("N0", CultureInfo.InvariantCulture);
        return Format(def, canonical);
    }

    /// <summary>Spoken display used in "is already ..." sentences: "300 milliseconds", "on", "Dark".</summary>
    public static string FormatSpoken(SmartSettingDefinition def, string canonical)
    {
        if (def.Kind == SmartSettingKind.Boolean) return canonical == "true" ? "on" : "off";
        if (def.Kind == SmartSettingKind.Integer && int.TryParse(canonical, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            var text = number.ToString("N0", CultureInfo.InvariantCulture);
            return def.IsMilliseconds ? text + " milliseconds" : text;
        }
        return canonical;
    }

    /// <summary>Human description of the accepted values, used in refusal and retry messages.</summary>
    public static string DescribeRule(SmartSettingDefinition def)
    {
        switch (def.Kind)
        {
            case SmartSettingKind.Boolean:
                return "on or off";
            case SmartSettingKind.Choice:
                return "one of: " + string.Join(", ", def.Choices);
            default:
                var min = (def.Min ?? 0).ToString("N0", CultureInfo.InvariantCulture);
                var max = (def.Max ?? 0).ToString("N0", CultureInfo.InvariantCulture);
                var unit = def.IsMilliseconds ? " milliseconds" : string.Empty;
                if (def.Step is int step && step > 1)
                    return "a multiple of " + step.ToString("N0", CultureInfo.InvariantCulture) + " from " + min + " to " + max + unit;
                return "a whole number from " + min + " to " + max + unit;
        }
    }

    /// <summary>A concrete valid example for a definition (for messages and tests).</summary>
    public static string Example(SmartSettingDefinition def)
    {
        if (def.Kind == SmartSettingKind.Boolean) return "on";
        if (def.Kind == SmartSettingKind.Choice) return def.Choices.FirstOrDefault() ?? string.Empty;
        if (def.IsMilliseconds)
        {
            if (def.Step is int step && step > 1)
            {
                var min = def.Min ?? 0;
                var max = def.Max ?? 0;
                var candidate = Math.Min(max, Math.Max(min, 1000));
                return (min + (((candidate - min) / step) * step)).ToString(CultureInfo.InvariantCulture) + " ms";
            }
            return "300 ms";
        }
        return "10";
    }

    private static bool TryParseBoolean(string text, out bool value)
    {
        switch (text)
        {
            case "on":
            case "enable":
            case "enabled":
            case "true":
            case "yes":
                value = true;
                return true;
            case "off":
            case "disable":
            case "disabled":
            case "false":
            case "no":
                value = false;
                return true;
            default:
                value = false;
                return false;
        }
    }

    private static string DisplayRaw(string? raw)
    {
        var trimmed = (raw ?? string.Empty).Trim();
        return trimmed.Length == 0 ? "that" : trimmed;
    }
}
