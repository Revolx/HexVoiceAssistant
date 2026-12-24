using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

/// <summary>Result of parsing one voice transcript as a smart local action.</summary>
public sealed class SmartParseResult
{
    public SmartParseStatus Status { get; init; } = SmartParseStatus.NotSmart;
    public string? AppId { get; init; }
    public string? SettingId { get; init; }
    /// <summary>Canonical new value (integer digits, "true"/"false", or a canonical choice name).</summary>
    public string? Value { get; init; }
    /// <summary>Canonical spoken "from" value when the instruction included one, even if it does not match the current value.</summary>
    public string? FromValue { get; init; }
    /// <summary>Helpful refusal text for UnknownSetting / UnsupportedValue (null for Parsed / NotSmart).</summary>
    public string? Message { get; init; }
    /// <summary>
    /// True when the instruction used the 0.44 "open &lt;app&gt; and ..." form (for example "open OP Auto Clicker and
    /// change the milliseconds to 300"). Only then may the UI open a closed supported app before reading the setting.
    /// </summary>
    public bool OpensApp { get; init; }

    public SmartSettingDefinition? Setting => SmartActionCatalog.GetSetting(AppId, SettingId);
    public bool IsSmart => Status != SmartParseStatus.NotSmart;

    public static SmartParseResult NotSmart { get; } = new() { Status = SmartParseStatus.NotSmart };

    /// <summary>Copy of this result flagged as coming from the "open APP and ..." form.</summary>
    public SmartParseResult WithOpensApp() => new()
    {
        Status = Status,
        AppId = AppId,
        SettingId = SettingId,
        Value = Value,
        FromValue = FromValue,
        Message = Message,
        OpensApp = true,
    };
}

/// <summary>
/// Deterministic on-device intent parser for App actions (beta). It is NOT a language model: it recognises only
/// explicit app-setting instructions in the allowlisted forms, e.g.
///   in OP Auto Clicker change the millisecond from 200 to 300
///   in Hex Voice Assistant change theme to Light
///   change theme in Hex Voice Assistant to Dark
///   turn off minimize to tray in this app
///   open OP Auto Clicker and change the milliseconds to 300
///   open Hex Voice Assistant then turn the theme to Light
/// and returns <see cref="SmartParseStatus.NotSmart"/> for everything else so normal voice commands are untouched.
/// A clearly addressed known app with an unsupported setting or bad value returns UnknownSetting / UnsupportedValue
/// (with a helpful message) so the service can refuse without falling through to the app-launch fallback.
/// A bare "open APP" (no setting change) or an unsupported app ("open notepad and ...") is always NotSmart.
/// </summary>
public static class SmartActionParser
{
    private static readonly Regex ChangeVerb = new(
        @"^(?:change|set|update|adjust|modify)\s+(?<rest>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex ToggleStateFirst = new(
        @"^(?:turn|switch)\s+(?<state>on|off)\s+(?<setting>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex ToggleEnable = new(
        @"^(?<verb>enable|disable)\s+(?<setting>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex ToggleStateLast = new(
        @"^(?:turn|switch)\s+(?<setting>.+?)\s+(?<state>on|off)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex FromTo = new(
        @"^from\s+(?<old>.+?)\s+to\s+(?<new>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex FromOnly = new(
        @"^from\s+(?<old>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex ToOnly = new(
        @"^to\s+(?<new>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex GenericFromTo = new(
        @"^(?<setting>.+?)\s+from\s+(?<old>.+?)\s+to\s+(?<new>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex GenericTo = new(
        @"^(?<setting>.+?)\s+to\s+(?<new>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex GenericFrom = new(
        @"^(?<setting>.+?)\s+from\s+(?<old>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // 0.44: "turn the click type to double" / "switch the mouse button to right" — the same setting -> value
    // instruction as "set", for choice (or any other) settings. Only tried after the on/off toggle forms so
    // "turn minimize to tray off" keeps its toggle meaning.
    private static readonly Regex TurnToVerb = new(
        @"^(?:turn|switch)\s+(?<setting>.+?)\s+to\s+(?<new>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // 0.44: "open <app> [and|then] <instruction>". The app alias is matched longest-first after the leading article.
    private static readonly Regex OpenAppForm = new(
        @"^open(?:\s+up)?\s+(?<rest>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly string[] LeadingArticles = { "the ", "my ", "a ", "an " };
    private static readonly string[] TrailingSettingWords = { " setting", " option", " preference" };
    private static readonly string[] LeadingValueWords = { "setting ", "option ", "value ", "preference " };

    /// <summary>Parses one transcript. Never throws for null/empty/punctuation-only input.</summary>
    public static SmartParseResult Parse(string? transcript)
    {
        var text = SmartActionText.Normalize(transcript);
        if (text.Length == 0) return SmartParseResult.NotSmart;

        if (!TryExtractApp(text, out var app, out var body, out var opensApp)) return SmartParseResult.NotSmart;
        body = SmartActionText.StripPoliteness(body.Trim());
        if (body.Length == 0) return SmartParseResult.NotSmart;

        var result = ParseInstruction(app, body);
        // The "open APP and ..." form only becomes a smart action when the instruction itself is smart (Parsed) or a
        // known app's unsupported setting/value (UnknownSetting / UnsupportedValue). A bare "open OP Auto Clicker" or
        // "open notepad and change ..." is NotSmart and is handled by the normal open / voice command flow.
        return opensApp && result.Status != SmartParseStatus.NotSmart ? result.WithOpensApp() : result;
    }

    private static SmartParseResult ParseInstruction(SmartAppDefinition app, string body)
    {
        var change = ChangeVerb.Match(body);
        if (change.Success) return ParseChange(app, change.Groups["rest"].Value.Trim());

        var stateFirst = ToggleStateFirst.Match(body);
        if (stateFirst.Success) return BuildToggle(app, stateFirst.Groups["setting"].Value, stateFirst.Groups["state"].Value == "on");

        var enable = ToggleEnable.Match(body);
        if (enable.Success) return BuildToggle(app, enable.Groups["setting"].Value, enable.Groups["verb"].Value == "enable");

        var stateLast = ToggleStateLast.Match(body);
        if (stateLast.Success) return BuildToggle(app, stateLast.Groups["setting"].Value, stateLast.Groups["state"].Value == "on");

        var turnTo = TurnToVerb.Match(body);
        if (turnTo.Success)
            return ParseChange(app, turnTo.Groups["setting"].Value.Trim() + " to " + turnTo.Groups["new"].Value.Trim());

        return SmartParseResult.NotSmart;
    }

    // ----- app extraction ---------------------------------------------------------------

    private static bool TryExtractApp(string text, out SmartAppDefinition app, out string body, out bool opensApp)
    {
        app = null!;
        body = string.Empty;
        opensApp = false;

        // Form 0 (0.44): "open <app> [and|then] <instruction>", e.g. "open OP Auto Clicker and change the
        // milliseconds to 300". A bare "open <app>" (no change) or "open <app> and <something else>" stays NotSmart
        // so the normal open command / voice pipeline handles it. "open notepad and ..." never matches an allowlisted app.
        var open = OpenAppForm.Match(text);
        if (open.Success)
        {
            var rest = StripLeadingArticle(open.Groups["rest"].Value);
            if (TryMatchApp(rest, out var found, out var remainder))
            {
                var after = StripOpenConnector(remainder);
                if (after.Length == 0) return false; // "open OP Auto Clicker" is a normal open command
                app = found;
                body = after;
                opensApp = true;
                return true;
            }
        }

        // Form A: "in <app> <instruction>". The alias is consumed longest-first, so "hex voice assistant" wins over "hex".
        if (text.StartsWith("in ", StringComparison.Ordinal) || text.StartsWith("inside ", StringComparison.Ordinal))
        {
            var prefixLength = text.StartsWith("inside ", StringComparison.Ordinal) ? 7 : 3;
            var rest = StripLeadingArticle(text.Substring(prefixLength));
            if (TryMatchApp(rest, out var found, out var remainder) && remainder.Length > 0)
            {
                app = found;
                body = remainder;
                return true;
            }
            if (TryMatchApp(rest, out _, out _)) return false; // "in Hex Voice Assistant" alone is not an instruction
        }

        // Form B: "<instruction> in <app> [to ... | from ...]" (e.g. "change theme in Hex Voice Assistant to Dark",
        // "turn minimize to tray off in this app"). Try each " in " because settings may contain the word "in"
        // ("click interval in milliseconds").
        var search = 0;
        while (true)
        {
            var index = text.IndexOf(" in ", search, StringComparison.Ordinal);
            if (index < 0) break;
            search = index + 4;
            var before = text.Substring(0, index).Trim();
            if (before.Length == 0) continue;
            var rest = StripLeadingArticle(text.Substring(index + 4));
            if (!TryMatchApp(rest, out var found, out var remainder)) continue;
            if (!IsTailMarker(remainder)) continue;
            app = found;
            body = (before + " " + remainder).Trim();
            return body.Length > 0;
        }
        return false;
    }

    /// <summary>Drops the spoken connector between "open APP" and the instruction ("and", "then", "and then", or nothing).</summary>
    private static string StripOpenConnector(string remainder)
    {
        var trimmed = remainder.TrimStart();
        foreach (var connector in new[] { "and then ", "then ", "and " })
        {
            if (trimmed.StartsWith(connector, StringComparison.Ordinal)) return trimmed.Substring(connector.Length).TrimStart();
        }
        return trimmed;
    }

    private static string StripLeadingArticle(string text)
    {
        var trimmed = text.TrimStart();
        foreach (var article in new[] { "the app ", "the ", "my ", "a ", "an " })
        {
            if (trimmed.StartsWith(article, StringComparison.Ordinal)) return trimmed.Substring(article.Length).TrimStart();
        }
        return trimmed;
    }

    private static bool TryMatchApp(string text, out SmartAppDefinition app, out string remainder)
    {
        foreach (var (alias, candidate) in SmartActionCatalog.AppAliases)
        {
            if (text.Length == alias.Length && string.Equals(text, alias, StringComparison.Ordinal))
            {
                app = candidate;
                remainder = string.Empty;
                return true;
            }
            if (text.Length > alias.Length && text.StartsWith(alias, StringComparison.Ordinal) && text[alias.Length] == ' ')
            {
                app = candidate;
                remainder = text.Substring(alias.Length + 1).TrimStart();
                return true;
            }
        }
        app = null!;
        remainder = string.Empty;
        return false;
    }

    /// <summary>Text that may legitimately follow the app alias in the setting-first form.</summary>
    private static bool IsTailMarker(string remainder)
    {
        if (remainder.Length == 0) return true;
        if (remainder is "to" or "from" or "on" or "off") return true;
        return remainder.StartsWith("to ", StringComparison.Ordinal) ||
               remainder.StartsWith("from ", StringComparison.Ordinal) ||
               remainder.StartsWith("on ", StringComparison.Ordinal) ||
               remainder.StartsWith("off ", StringComparison.Ordinal);
    }

    // ----- change verb ------------------------------------------------------------------

    private static SmartParseResult ParseChange(SmartAppDefinition app, string rest)
    {
        if (rest.Length == 0) return SmartParseResult.NotSmart;

        // A known setting alias at the start wins, so aliases containing "to"/"on" ("minimize to tray",
        // "start listening on launch") are not split on their internal words.
        if (SmartActionCatalog.MatchSettingPrefix(app.Id, rest, out var definition, out var tail))
        {
            tail = StripLeadingValueWords(tail);
            if (IsChangeTail(tail))
            {
                if (!TrySplitChangeTail(tail, out var oldText, out var newText))
                    return Unsupported(app, definition, "Say a new value for " + definition.DisplayName + ". Use " + SmartActionValues.DescribeRule(definition) + ".");
                return BuildParsed(app, definition, oldText, newText);
            }
        }

        // Unknown setting (or an unusual phrase around a known one): split generically so the app can be told
        // exactly what is not supported instead of falling through to an app-launch fallback.
        var candidate = StripLeadingSettingArticles(rest);
        string settingText;
        string? oldValue = null;
        string? newValue = null;
        var fromTo = GenericFromTo.Match(candidate);
        if (fromTo.Success)
        {
            settingText = fromTo.Groups["setting"].Value;
            oldValue = fromTo.Groups["old"].Value;
            newValue = fromTo.Groups["new"].Value;
        }
        else
        {
            var to = GenericTo.Match(candidate);
            if (to.Success)
            {
                settingText = to.Groups["setting"].Value;
                newValue = to.Groups["new"].Value;
            }
            else
            {
                var from = GenericFrom.Match(candidate);
                if (from.Success)
                {
                    settingText = from.Groups["setting"].Value;
                    oldValue = from.Groups["old"].Value;
                }
                else settingText = candidate;
            }
        }

        var cleaned = CleanSettingText(settingText);
        var resolved = SmartActionCatalog.ResolveSetting(app.Id, cleaned);
        if (resolved is null) return UnknownSetting(app, cleaned);
        return BuildParsed(app, resolved, oldValue, newValue);
    }

    private static string StripLeadingValueWords(string text)
    {
        var trimmed = text.TrimStart();
        foreach (var word in LeadingValueWords)
        {
            if (trimmed.StartsWith(word, StringComparison.Ordinal)) return trimmed.Substring(word.Length).TrimStart();
        }
        return trimmed;
    }

    private static bool IsChangeTail(string tail) =>
        tail.Length == 0 || tail is "to" or "from" ||
        tail.StartsWith("to ", StringComparison.Ordinal) || tail.StartsWith("from ", StringComparison.Ordinal);

    /// <summary>Splits the text after a known setting into its spoken old/new values. Returns false when it is not a value clause.</summary>
    private static bool TrySplitChangeTail(string tail, out string? oldText, out string? newText)
    {
        oldText = null;
        newText = null;
        if (tail.Length == 0 || tail is "to" or "from") return true;
        if (tail.StartsWith("to ", StringComparison.Ordinal))
        {
            newText = tail.Substring(3).Trim();
            return true;
        }
        var fromTo = FromTo.Match(tail);
        if (fromTo.Success)
        {
            oldText = fromTo.Groups["old"].Value.Trim();
            newText = fromTo.Groups["new"].Value.Trim();
            return true;
        }
        var from = FromOnly.Match(tail);
        if (from.Success)
        {
            oldText = from.Groups["old"].Value.Trim();
            return true;
        }
        return false;
    }

    private static string StripLeadingSettingArticles(string text)
    {
        var candidate = text.Trim();
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var article in LeadingArticles)
            {
                if (candidate.StartsWith(article, StringComparison.Ordinal))
                {
                    candidate = candidate.Substring(article.Length).TrimStart();
                    changed = true;
                    break;
                }
            }
        }
        return candidate;
    }

    private static string CleanSettingText(string text)
    {
        var candidate = StripLeadingSettingArticles(text);
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var suffix in TrailingSettingWords)
            {
                if (candidate.EndsWith(suffix, StringComparison.Ordinal))
                {
                    candidate = candidate.Substring(0, candidate.Length - suffix.Length).TrimEnd();
                    changed = true;
                    break;
                }
            }
        }
        return candidate;
    }

    // ----- toggle verbs -----------------------------------------------------------------

    private static SmartParseResult BuildToggle(SmartAppDefinition app, string rawSetting, bool on)
    {
        var cleaned = CleanSettingText(rawSetting);
        var definition = SmartActionCatalog.ResolveSetting(app.Id, cleaned);
        if (definition is null) return UnknownSetting(app, cleaned);
        if (definition.Kind != SmartSettingKind.Boolean)
        {
            return Unsupported(app, definition, "Can't turn " + definition.ShortName + " on or off in " + app.DisplayName +
                                                "; it must be " + SmartActionValues.DescribeRule(definition) + ".");
        }
        return new SmartParseResult
        {
            Status = SmartParseStatus.Parsed,
            AppId = app.Id,
            SettingId = definition.Id,
            Value = on ? "true" : "false",
            FromValue = null,
        };
    }

    // ----- result builders --------------------------------------------------------------

    private static SmartParseResult BuildParsed(SmartAppDefinition app, SmartSettingDefinition definition, string? oldText, string? newText)
    {
        if (string.IsNullOrWhiteSpace(newText))
            return Unsupported(app, definition, "Say a new value for " + definition.DisplayName + ". Use " + SmartActionValues.DescribeRule(definition) + ".");

        if (!SmartActionValues.TryParse(definition, newText, out var canonical, out var error))
            return Unsupported(app, definition, error ?? ("Use " + SmartActionValues.DescribeRule(definition) + "."));

        string? fromValue = null;
        if (!string.IsNullOrWhiteSpace(oldText) && SmartActionValues.TryParse(definition, oldText, out var fromCanonical, out _))
            fromValue = fromCanonical;

        return new SmartParseResult
        {
            Status = SmartParseStatus.Parsed,
            AppId = app.Id,
            SettingId = definition.Id,
            Value = canonical,
            FromValue = fromValue,
        };
    }

    private static SmartParseResult UnknownSetting(SmartAppDefinition app, string rawSetting)
    {
        var shown = rawSetting.Length > 0 ? rawSetting : "that setting";
        return new SmartParseResult
        {
            Status = SmartParseStatus.UnknownSetting,
            AppId = app.Id,
            Message = "App actions can't change \"" + shown + "\" in " + app.DisplayName +
                      ". Supported settings are: " + app.SupportedSettingsHint + ".",
        };
    }

    private static SmartParseResult Unsupported(SmartAppDefinition app, SmartSettingDefinition? definition, string message) =>
        new()
        {
            Status = SmartParseStatus.UnsupportedValue,
            AppId = app.Id,
            SettingId = definition?.Id,
            Message = message,
        };
}
