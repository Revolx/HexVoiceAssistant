namespace HexVoiceAssistant;

public enum SmartSettingKind
{
    Integer,
    Boolean,
    Choice,
}

public enum SmartParseStatus
{
    /// <summary>Not an explicit app-setting instruction; the normal voice command path must handle the phrase.</summary>
    NotSmart,
    /// <summary>A supported app + setting + valid new value. FromValue is the spoken "from" when one was given.</summary>
    Parsed,
    /// <summary>A known app was addressed with a setting-change phrase, but that setting is not on the allowlist.</summary>
    UnknownSetting,
    /// <summary>A known app/setting was addressed but the new value is missing, malformed, out of range or the wrong kind.</summary>
    UnsupportedValue,
}

/// <summary>One allowlisted application. DisplayName is user-facing; Aliases are matched case-insensitively after normalisation.</summary>
public sealed record SmartAppDefinition(string Id, string DisplayName, string SupportedSettingsHint, IReadOnlyList<string> Aliases);

/// <summary>One allowlisted setting. Only these definitions can ever be read or written by Smart local actions.</summary>
public sealed class SmartSettingDefinition
{
    public required string AppId { get; init; }
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    /// <summary>Short label for result sentences ("Theme", "Click interval").</summary>
    public required string ShortName { get; init; }
    public required SmartSettingKind Kind { get; init; }
    public IReadOnlyList<string> Aliases { get; init; } = Array.Empty<string>();
    public int? Min { get; init; }
    public int? Max { get; init; }
    /// <summary>Optional alignment step (silence grace snaps to 250 ms steps, the same as its slider).</summary>
    public int? Step { get; init; }
    /// <summary>"ms" for millisecond settings; null otherwise.</summary>
    public string? Unit { get; init; }
    public IReadOnlyList<string> Choices { get; init; } = Array.Empty<string>();
    /// <summary>Normalised alias -> canonical choice ("dark mode" -> "Dark"). Canonical names are also accepted.</summary>
    public IReadOnlyDictionary<string, string> ChoiceAliases { get; init; } = new Dictionary<string, string>();

    public bool IsMilliseconds => Kind == SmartSettingKind.Integer && string.Equals(Unit, "ms", StringComparison.Ordinal);
}

/// <summary>
/// Allowlist catalog for Smart local actions (beta): exactly two apps and the settings smart actions may read or
/// change. Deliberately excludes Start/Stop, recording, hotkeys and every other OP Auto Clicker control, and excludes
/// Hex settings that are not part of this MVP (wake phrase, microphone, Windows startup, screenshots, ...).
/// Pure data: no UI, no I/O, no Win32.
/// </summary>
public static class SmartActionCatalog
{
    public const string HexAppId = "hex_voice_assistant";
    public const string OpAutoClickerAppId = "op_auto_clicker";

    public static readonly SmartAppDefinition HexApp = new(
        HexAppId,
        "Hex Voice Assistant",
        "theme, silence grace, minimize to tray, start listening on launch, check for updates on launch or compact volume bubble",
        new[] { "hex voice assistant", "hex voice assistant app", "hex assistant", "hex voice", "this app", "this application", "hex app", "hex" });

    public static readonly SmartAppDefinition OpAutoClickerApp = new(
        OpAutoClickerAppId,
        "OP Auto Clicker",
        "click interval, random offset, repeat count, cursor x, cursor y, mouse button or click type",
        new[] { "op auto clicker", "op auto clicker app", "op autoclicker", "op autoclicker app", "op autoclick", "op auto click", "auto clicker", "auto click", "op auto clicker 4", "op auto clicker 4 0" });

    public static IReadOnlyList<SmartAppDefinition> Apps { get; } = new[] { HexApp, OpAutoClickerApp };

    public static IReadOnlyList<SmartSettingDefinition> Settings { get; } = BuildSettings();

    /// <summary>Every app alias (display names included), longest first so "hex voice assistant" wins over "hex".</summary>
    public static IReadOnlyList<(string Alias, SmartAppDefinition App)> AppAliases { get; } = BuildAppAliases();

    public static SmartAppDefinition GetApp(string? appId) =>
        Apps.FirstOrDefault(app => string.Equals(app.Id, appId, StringComparison.Ordinal))
        ?? throw new ArgumentException("Unknown smart-action app id: " + (appId ?? "(null)"), nameof(appId));

    public static SmartSettingDefinition? GetSetting(string? appId, string? settingId) =>
        Settings.FirstOrDefault(setting => string.Equals(setting.AppId, appId, StringComparison.Ordinal) &&
                                           string.Equals(setting.Id, settingId, StringComparison.Ordinal));

    public static IReadOnlyList<SmartSettingDefinition> SettingsForApp(string appId) =>
        Settings.Where(setting => string.Equals(setting.AppId, appId, StringComparison.Ordinal)).ToArray();

    /// <summary>Exact alias/display-name/id resolution for a setting phrase such as "the click interval setting".</summary>
    public static SmartSettingDefinition? ResolveSetting(string appId, string? settingText)
    {
        var text = SmartActionText.Normalize(settingText);
        var changed = true;
        while (changed && text.Length > 0)
        {
            changed = false;
            foreach (var article in new[] { "the ", "my ", "a ", "an " })
            {
                if (text.StartsWith(article, StringComparison.Ordinal)) { text = text.Substring(article.Length).TrimStart(); changed = true; break; }
            }
        }
        foreach (var suffix in new[] { " setting", " option", " preference" })
        {
            if (text.EndsWith(suffix, StringComparison.Ordinal)) text = text.Substring(0, text.Length - suffix.Length).TrimEnd();
        }
        if (text.Length == 0) return null;
        foreach (var setting in SettingsForApp(appId))
        {
            foreach (var alias in AliasesFor(setting))
            {
                if (string.Equals(alias, text, StringComparison.Ordinal)) return setting;
            }
        }
        return null;
    }

    /// <summary>
    /// Finds the longest setting alias at the start of <paramref name="text"/> (after an optional article) and
    /// returns what follows. Matching known aliases first is what lets settings containing "to"/"on"
    /// ("minimize to tray", "start listening on launch") parse correctly.
    /// </summary>
    public static bool MatchSettingPrefix(string appId, string text, out SmartSettingDefinition setting, out string remainder)
    {
        setting = null!;
        remainder = string.Empty;
        var candidate = text.Trim();
        while (true)
        {
            var stripped = false;
            foreach (var article in new[] { "the ", "my ", "a ", "an " })
            {
                if (candidate.StartsWith(article, StringComparison.Ordinal)) { candidate = candidate.Substring(article.Length).TrimStart(); stripped = true; break; }
            }
            if (!stripped) break;
        }
        if (candidate.Length == 0) return false;
        var entries = new List<(string Alias, SmartSettingDefinition Setting)>();
        foreach (var def in SettingsForApp(appId))
        {
            foreach (var alias in AliasesFor(def)) entries.Add((alias, def));
        }
        foreach (var (alias, def) in entries.OrderByDescending(entry => entry.Alias.Length).ThenBy(entry => entry.Alias, StringComparer.Ordinal))
        {
            if (candidate.Length == alias.Length)
            {
                if (string.Equals(candidate, alias, StringComparison.Ordinal))
                {
                    setting = def;
                    remainder = string.Empty;
                    return true;
                }
            }
            else if (candidate.Length > alias.Length && candidate.StartsWith(alias, StringComparison.Ordinal) && candidate[alias.Length] == ' ')
            {
                setting = def;
                remainder = candidate.Substring(alias.Length + 1).TrimStart();
                return true;
            }
        }
        return false;
    }

    private static string[] AliasesFor(SmartSettingDefinition def)
    {
        var aliases = new List<string>();
        aliases.AddRange(def.Aliases);
        aliases.Add(SmartActionText.Normalize(def.Id));
        aliases.Add(SmartActionText.Normalize(def.DisplayName));
        aliases.Add(SmartActionText.Normalize(def.ShortName));
        return aliases.Where(alias => alias.Length > 0).Distinct(StringComparer.Ordinal).OrderByDescending(alias => alias.Length).ToArray();
    }

    private static IReadOnlyList<(string Alias, SmartAppDefinition App)> BuildAppAliases()
    {
        var entries = new List<(string Alias, SmartAppDefinition App)>();
        foreach (var app in Apps)
        {
            var rawAliases = app.Aliases.Concat(new[] { app.DisplayName });
            foreach (var raw in rawAliases)
            {
                var alias = SmartActionText.Normalize(raw);
                if (alias.Length == 0) continue;
                if (!entries.Any(entry => string.Equals(entry.Alias, alias, StringComparison.Ordinal))) entries.Add((alias, app));
            }
        }
        return entries.OrderByDescending(entry => entry.Alias.Length).ThenBy(entry => entry.Alias, StringComparer.Ordinal).ToArray();
    }

    private static string[] A(params string[] aliases) =>
        aliases.Select(SmartActionText.Normalize).Where(alias => alias.Length > 0).Distinct(StringComparer.Ordinal).OrderByDescending(alias => alias.Length).ToArray();

    private static IReadOnlyDictionary<string, string> ChoiceMap(params (string Choice, string[] Aliases)[] entries)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (choice, aliases) in entries)
        {
            foreach (var alias in aliases)
            {
                var key = SmartActionText.Normalize(alias);
                if (key.Length > 0) map[key] = choice;
            }
        }
        return map;
    }

    private static SmartSettingDefinition[] BuildSettings() => new[]
    {
        // ----- Hex Voice Assistant's own settings (applied through the real Settings state/controls) -----
        new SmartSettingDefinition
        {
            AppId = HexAppId,
            Id = "theme",
            DisplayName = "Theme",
            ShortName = "Theme",
            Kind = SmartSettingKind.Choice,
            Aliases = A("theme", "colour theme", "color theme", "appearance", "look", "theme mode", "colour scheme", "color scheme"),
            Choices = new[] { "System", "Light", "Dark", "Midnight", "Ocean", "Forest", "Blossom" },
            ChoiceAliases = ChoiceMap(
                ("System", new[] { "system mode", "system theme", "system colour scheme", "system color scheme", "follow windows", "follow system", "follow the system", "auto", "automatic", "auto theme" }),
                ("Light", new[] { "light mode", "light theme", "light colour scheme", "light color scheme", "bright", "bright mode" }),
                ("Dark", new[] { "dark mode", "dark theme", "dark colour scheme", "dark color scheme" }),
                ("Midnight", new[] { "midnight mode", "midnight theme" }),
                ("Ocean", new[] { "ocean mode", "ocean theme" }),
                ("Forest", new[] { "forest mode", "forest theme" }),
                ("Blossom", new[] { "blossom mode", "blossom theme" })),
        },
        new SmartSettingDefinition
        {
            AppId = HexAppId,
            Id = "silence_grace_ms",
            DisplayName = "Silence grace (milliseconds)",
            ShortName = "Silence grace",
            Kind = SmartSettingKind.Integer,
            Min = 250,
            Max = 10000,
            Step = 250,
            Unit = "ms",
            Aliases = A("silence grace", "silence grace period", "silence grace time", "silence timeout", "silence delay", "silence wait", "wait after silence", "grace period", "silence"),
        },
        new SmartSettingDefinition
        {
            AppId = HexAppId,
            Id = "minimize_to_tray",
            DisplayName = "Minimize to tray",
            ShortName = "Minimize to tray",
            Kind = SmartSettingKind.Boolean,
            Aliases = A("minimize to tray", "minimize to system tray", "minimize to the tray", "minimize to the system tray", "minimize on close", "minimize on close to tray", "tray on close", "minimize to tray when closed", "minimize to system tray when closed", "minimize to tray on close", "minimize to system tray on close"),
        },
        new SmartSettingDefinition
        {
            AppId = HexAppId,
            Id = "start_assistant_on_launch",
            DisplayName = "Start listening when this app opens",
            ShortName = "Start listening on launch",
            Kind = SmartSettingKind.Boolean,
            Aliases = A("start listening when this app opens", "start listening when the app opens", "start listening when hex opens", "start listening when hex voice assistant opens", "start assistant when this app opens", "start assistant when the app opens", "start listening on launch", "start listening when launched", "start assistant on launch", "start on launch", "auto start listening", "auto start on launch", "auto start listening on launch", "automatically start listening", "start listening automatically", "start listening at launch"),
        },
        new SmartSettingDefinition
        {
            AppId = HexAppId,
            Id = "check_for_updates_on_launch",
            DisplayName = "Check for updates when this app opens",
            ShortName = "Check for updates on launch",
            Kind = SmartSettingKind.Boolean,
            Aliases = A("check for updates on launch", "check for updates when this app opens", "check for updates when the app opens", "check for updates at launch", "check updates on launch", "check updates when this app opens", "update check on launch", "update check when this app opens", "automatic update check", "automatic update checks", "automatic updates check", "auto update check", "auto update checks", "automatic update checking"),
        },
        new SmartSettingDefinition
        {
            AppId = HexAppId,
            Id = "compact_volume_bubble",
            DisplayName = "Compact volume bubble",
            ShortName = "Compact volume bubble",
            Kind = SmartSettingKind.Boolean,
            Aliases = A("compact volume bubble", "compact volume bubble less intrusive", "compact bubble", "small volume bubble", "compact volume indicator", "compact volume wave", "small volume indicator", "compact waveform", "compact wave"),
        },

        // ----- OP Auto Clicker 4.0 settings (Win32 control ids are in OpAutoClickerAdapter) -----
        new SmartSettingDefinition
        {
            AppId = OpAutoClickerAppId,
            Id = "click_interval_ms",
            DisplayName = "Click interval (milliseconds)",
            ShortName = "Click interval",
            Kind = SmartSettingKind.Integer,
            Min = 0,
            Max = 999,
            Unit = "ms",
            Aliases = A("click interval", "click interval milliseconds", "click interval in milliseconds", "click interval ms", "click speed", "clicking interval", "clicking speed", "click delay", "click time", "millisecond", "milliseconds", "millisecond interval", "ms", "interval"),
        },
        new SmartSettingDefinition
        {
            AppId = OpAutoClickerAppId,
            Id = "random_offset_ms",
            DisplayName = "Random offset (milliseconds)",
            ShortName = "Random offset",
            Kind = SmartSettingKind.Integer,
            Min = 0,
            Max = 999,
            Unit = "ms",
            Aliases = A("random offset", "random offset milliseconds", "random offset in milliseconds", "random offset ms", "random variance", "random variance milliseconds", "random jitter", "jitter", "offset", "randomization", "random amount"),
        },
        new SmartSettingDefinition
        {
            AppId = OpAutoClickerAppId,
            Id = "repeat_count",
            DisplayName = "Repeat count",
            ShortName = "Repeat count",
            Kind = SmartSettingKind.Integer,
            Min = 1,
            Max = 999999,
            Aliases = A("repeat count", "repeat times", "repeat number", "repeat amount", "number of repeats", "number of repetitions", "repeat total", "how many times", "repeat", "times", "repetitions", "repeat clicks"),
        },
        new SmartSettingDefinition
        {
            AppId = OpAutoClickerAppId,
            Id = "cursor_x",
            DisplayName = "Cursor X position",
            ShortName = "Cursor X position",
            Kind = SmartSettingKind.Integer,
            Min = 0,
            Max = 99999,
            Aliases = A("cursor x", "cursor x position", "x position", "x coordinate", "cursor x coordinate", "position x", "cursor x pos", "x pos", "cursor position x", "cursor x location", "x location", "x axis"),
        },
        new SmartSettingDefinition
        {
            AppId = OpAutoClickerAppId,
            Id = "cursor_y",
            DisplayName = "Cursor Y position",
            ShortName = "Cursor Y position",
            Kind = SmartSettingKind.Integer,
            Min = 0,
            Max = 99999,
            Aliases = A("cursor y", "cursor y position", "y position", "y coordinate", "cursor y coordinate", "position y", "cursor y pos", "y pos", "cursor position y", "cursor y location", "y location", "y axis"),
        },
        new SmartSettingDefinition
        {
            AppId = OpAutoClickerAppId,
            Id = "mouse_button",
            DisplayName = "Mouse button",
            ShortName = "Mouse button",
            Kind = SmartSettingKind.Choice,
            Aliases = A("mouse button", "click button", "button", "mouse click button", "click mouse button", "mouse click", "which mouse button"),
            Choices = new[] { "Left", "Right", "Middle" },
            ChoiceAliases = ChoiceMap(
                ("Left", new[] { "left button", "left click", "left mouse button", "left mouse", "left side" }),
                ("Right", new[] { "right button", "right click", "right mouse button", "right mouse", "right side" }),
                ("Middle", new[] { "middle button", "middle click", "middle mouse button", "middle mouse", "scroll button", "wheel button", "wheel" })),
        },
        new SmartSettingDefinition
        {
            AppId = OpAutoClickerAppId,
            Id = "click_type",
            DisplayName = "Click type",
            ShortName = "Click type",
            Kind = SmartSettingKind.Choice,
            Aliases = A("click type", "click mode", "type of click", "click kind", "single or double click", "click style", "clicking type"),
            Choices = new[] { "Single", "Double" },
            ChoiceAliases = ChoiceMap(
                ("Single", new[] { "single click", "one click", "single press", "one press" }),
                ("Double", new[] { "double click", "two clicks", "two click", "double press", "two presses" })),
        },
    };
}
