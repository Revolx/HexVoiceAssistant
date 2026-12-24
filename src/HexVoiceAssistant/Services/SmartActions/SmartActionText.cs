using System.Text;
using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

/// <summary>
/// Pure text helpers for App actions (beta): transcript normalisation (case, punctuation, politeness),
/// value display and the exact user-facing wording used by confirmations, results and the harness.
/// </summary>
public static class SmartActionText
{
    public const string ConfirmationTitle = "Apply app action?";
    public const string ConfirmLabel = "Apply change";
    public const string CancelLabel = "Cancel";
    public const string OtherAppWarning = "This changes a setting in another app. Nothing is clicked, and clicking is never started.";

    /// <summary>
    /// Lowercases the transcript, turns most punctuation into spaces (keeping digit-group commas and a
    /// minus sign in front of a number so invalid negative values are rejected rather than read as positive),
    /// collapses whitespace and drops leading/trailing politeness ("please", "thanks", "could you").
    /// </summary>
    public static string Normalize(string? transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript)) return string.Empty;
        var lower = transcript.Trim().ToLowerInvariant().Replace('\u2019', '\'').Replace('\u2018', '\'');
        var builder = new StringBuilder(lower.Length + 1);
        for (var i = 0; i < lower.Length; i++)
        {
            var c = lower[i];
            if (char.IsLetterOrDigit(c)) builder.Append(c);
            else if (c == ',' && i > 0 && i + 1 < lower.Length && char.IsDigit(lower[i - 1]) && char.IsDigit(lower[i + 1])) builder.Append(',');
            else if (c == '-' && i + 1 < lower.Length && char.IsDigit(lower[i + 1]) && (i == 0 || !char.IsLetterOrDigit(lower[i - 1]))) builder.Append('-');
            else builder.Append(' ');
        }
        var collapsed = Regex.Replace(builder.ToString(), @"\s+", " ").Trim();
        return StripPoliteness(collapsed);
    }

    /// <summary>Removes leading/trailing spoken politeness and acknowledgement words from an already normalised phrase.</summary>
    public static string StripPoliteness(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        var changed = true;
        while (changed && words.Count > 0)
        {
            changed = false;
            if (words[0] is "please" or "kindly" or "ok" or "okay")
            {
                words.RemoveAt(0);
                changed = true;
            }
            else if (words.Count >= 2 && words[0] is "can" or "could" or "would" or "will" && words[1] == "you")
            {
                words.RemoveRange(0, 2);
                changed = true;
            }
        }
        changed = true;
        while (changed && words.Count > 0)
        {
            changed = false;
            var last = words[^1];
            if (last is "please" or "thanks" or "ok" or "okay")
            {
                words.RemoveAt(words.Count - 1);
                changed = true;
            }
            else if (words.Count >= 2 && last == "you" && words[^2] == "thank")
            {
                words.RemoveRange(words.Count - 2, 2);
                changed = true;
            }
        }
        return string.Join(' ', words);
    }

    /// <summary>"OP Auto Clicker's Click interval is already 300 milliseconds." / "Theme is already Dark."</summary>
    public static string Already(SmartSettingDefinition def, string current)
    {
        var app = SmartActionCatalog.GetApp(def.AppId);
        if (def.AppId == SmartActionCatalog.OpAutoClickerAppId)
            return app.DisplayName + "'s " + def.ShortName + " is already " + SmartActionValues.FormatSpoken(def, current) + ".";
        return def.ShortName + " is already " + SmartActionValues.FormatSpoken(def, current) + ".";
    }

    /// <summary>Result notification after a read-back-verified change.</summary>
    public static string Applied(SmartSettingDefinition def, string oldValue, string newValue)
    {
        var app = SmartActionCatalog.GetApp(def.AppId);
        if (def.AppId == SmartActionCatalog.OpAutoClickerAppId)
            return "Set " + app.DisplayName + " " + def.DisplayName + " to " + SmartActionValues.Format(def, newValue) +
                   " (was " + SmartActionValues.FormatCompact(def, oldValue) + ").";
        if (def.Kind == SmartSettingKind.Boolean)
            return def.ShortName + " turned " + (newValue == "true" ? "on" : "off") + ".";
        return def.ShortName + " set to " + SmartActionValues.Format(def, newValue) + ".";
    }

    /// <summary>
    /// Exact confirmation body: app, setting display, current -> new, an optional note when the spoken
    /// "from" differs from the real current value, and the other-app warning for OP Auto Clicker.
    /// </summary>
    public static string ConfirmationMessage(SmartSettingDefinition def, string current, string target, string? fromValue = null)
    {
        var app = SmartActionCatalog.GetApp(def.AppId);
        var builder = new StringBuilder();
        builder.Append("App: ").Append(app.DisplayName).Append('\n');
        builder.Append("Setting: ").Append(def.DisplayName).Append('\n');
        builder.Append("Current: ").Append(SmartActionValues.Format(def, current)).Append(" \u2192 New: ").Append(SmartActionValues.Format(def, target)).Append('\n');
        if (fromValue is not null && !string.Equals(fromValue, current, StringComparison.Ordinal))
            builder.Append("Instruction said from ").Append(SmartActionValues.FormatCompact(def, fromValue)).Append(", current is ").Append(SmartActionValues.FormatCompact(def, current)).Append(".\n");
        if (def.AppId == SmartActionCatalog.OpAutoClickerAppId)
            builder.Append(OtherAppWarning);
        return builder.ToString().TrimEnd('\n');
    }

    /// <summary>The themed ConfirmActionDialog payload for a smart action (title, body, button labels).</summary>
    public static SmartConfirmation BuildConfirmation(SmartSettingDefinition def, string current, string target, string? fromValue = null) =>
        new(ConfirmationTitle, ConfirmationMessage(def, current, target, fromValue), ConfirmLabel, CancelLabel, Danger: false);
}
