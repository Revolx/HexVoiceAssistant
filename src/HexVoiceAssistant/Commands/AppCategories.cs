namespace HexVoiceAssistant;

/// <summary>Conservative, name-based categories shown in the command editor's installed-app picker.</summary>
public enum AppCategory
{
    Other = 0,
    Browsers,
    Communication,
    Games,
    Media,
    Productivity,
    Utilities,
}

/// <summary>
/// Derives an app-picker category from an installed app's name, aliases, and target file name. Rules are deliberately
/// conservative: very ambiguous words are avoided, a category only matches whole words/phrases, and anything unknown
/// falls back to <see cref="AppCategory.Other"/> instead of being guessed into a wrong section.
/// </summary>
public static class AppCategories
{
    public const string AllLabel = "All";

    /// <summary>Order of the category filter chips and of grouped sections (All is always shown first).</summary>
    public static IReadOnlyList<AppCategory> DisplayOrder { get; } = new[]
    {
        AppCategory.Browsers,
        AppCategory.Communication,
        AppCategory.Games,
        AppCategory.Media,
        AppCategory.Productivity,
        AppCategory.Utilities,
        AppCategory.Other,
    };

    private static readonly string[] BrowserKeywords =
    {
        "chrome", "chromium", "google chrome", "chrome beta", "chrome dev", "chrome canary",
        "firefox", "firefox developer edition", "firefox nightly", "microsoft edge", "msedge", "edge",
        "brave", "brave browser", "opera", "opera gx", "vivaldi", "arc", "tor browser", "duckduckgo",
        "waterfox", "librewolf", "floorp", "pale moon", "internet explorer", "yandex", "samsung internet",
    };

    private static readonly string[] CommunicationKeywords =
    {
        "discord", "discord canary", "discord ptb", "slack", "teams", "microsoft teams", "zoom", "zoom workplace",
        "whatsapp", "telegram", "signal", "skype", "messenger", "outlook", "microsoft outlook", "thunderbird",
        "wechat", "viber", "google chat", "phone link", "your phone", "mail", "windows mail", "mattermost",
        "rocket chat", "google meet", "webex", "bluejeans", "irc", "hexchat", "mumble", "teamspeak",
    };

    private static readonly string[] GameKeywords =
    {
        "steam", "epic games", "epic games launcher", "gog galaxy", "gog", "ea app", "ea desktop", "ea",
        "origin", "ubisoft connect", "ubisoft", "uplay", "battle net", "battlenet", "xbox", "xbox app",
        "xbox game bar", "game bar", "riot client", "riot games", "rockstar games", "rockstar games launcher",
        "itch", "minecraft", "minecraft launcher", "roblox", "roblox player", "playstation", "solitaire",
        "solitaire collection", "chess", "minesweeper", "hearthstone", "league of legends", "valorant",
        "fortnite", "overwatch", "dota", "dota 2", "counter strike", "counter strike 2", "cs2",
        "game pass", "xbox game pass", "games", "game",
    };

    private static readonly string[] MediaKeywords =
    {
        "spotify", "vlc", "vlc media player", "media player", "windows media player", "media player classic",
        "itunes", "apple music", "apple tv", "audacity", "obs studio", "obs", "netflix", "photos",
        "microsoft photos", "groove music", "movies and tv", "movies tv", "clipchamp", "winamp", "twitch",
        "podcast", "podcasts", "amazon music", "deezer", "tidal", "soundcloud", "davinci resolve",
        "photoshop", "adobe photoshop", "gimp", "blender", "canva", "capcut", "krita", "inkscape",
        "music", "video", "player", "media", "photo", "camera", "recorder", "streamlabs", "foobar2000",
        "mpv", "kodi", "plex", "paint", "paint 3d", "paint net", "affinity", "lightroom", "premiere",
        "after effects", "audition", "illustrator", "indesign", "movies",
    };

    private static readonly string[] ProductivityKeywords =
    {
        "word", "microsoft word", "excel", "microsoft excel", "powerpoint", "microsoft powerpoint", "onenote",
        "microsoft onenote", "office", "microsoft 365", "microsoft office", "office hub", "notepad",
        "notepad plus plus", "wordpad", "vs code", "visual studio code", "visual studio code insiders",
        "visual studio", "sublime text", "sublime", "obsidian", "notion", "evernote", "trello", "asana",
        "todoist", "to do", "microsoft to do", "planner", "microsoft planner", "acrobat", "adobe acrobat",
        "adobe reader", "foxit", "pdf", "docs", "sheets", "slides", "markdown", "typora",
        "microsoft project", "microsoft visio", "microsoft publisher", "microsoft access", "writer",
        "libreoffice", "openoffice", "onlyoffice", "wps office", "code", "draw io", "xmind", "miro",
        "figma", "sketch", "sticky notes", "notes", "calendar", "journal", "whiteboard", "microsoft whiteboard",
        "onedrive", "dropbox", "google drive", "sharepoint",
    };

    private static readonly string[] UtilityKeywords =
    {
        "calculator", "settings", "task manager", "control panel", "file explorer", "explorer",
        "command prompt", "terminal", "windows terminal", "powershell", "windows powershell", "snipping tool",
        "snip and sketch", "clock", "alarms", "weather", "magnifier", "narrator", "on screen keyboard",
        "live captions", "disk cleanup", "registry editor", "regedit", "device manager", "services",
        "7 zip", "7 zip file manager", "7 zip help", "winrar", "ccleaner", "everything", "powertoys",
        "power toys", "nvidia", "nvidia control panel", "nvidia app", "amd software", "intel", "bluetooth",
        "security", "windows security", "defender", "antivirus", "vpn", "remote desktop",
        "remote desktop connection", "quick assist", "system information", "event viewer", "recovery",
        "pc manager", "auto clicker", "autoclicker", "op auto clicker", "utility", "utilities", "tools",
        "file manager", "backup", "diagnostic", "driver", "cleaner", "manager", "control", "monitor",
        "device", "disk", "partition", "zip", "uninstall", "task scheduler", "resource monitor",
        "performance monitor", "system configuration", "msconfig", "startup", "network", "printer", "scanner",
        "fax", "mcafee", "norton", "avast", "avg", "malwarebytes", "kaspersky", "bitdefender", "eset",
    };

    public static string Label(AppCategory category) => category switch
    {
        AppCategory.Browsers => "Browsers",
        AppCategory.Communication => "Communication",
        AppCategory.Games => "Games",
        AppCategory.Media => "Media",
        AppCategory.Productivity => "Productivity",
        AppCategory.Utilities => "Utilities",
        _ => "Other",
    };

    /// <summary>"All" for a null filter, otherwise the category label.</summary>
    public static string FilterLabel(AppCategory? category) => category is null ? AllLabel : Label(category.Value);

    public static AppCategory Classify(InstalledAppChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        return Classify(choice.Name, choice.Aliases, choice.Target);
    }

    /// <summary>Classifies an app from its display name, aliases, and target path/EXE name.</summary>
    public static AppCategory Classify(string? name, IEnumerable<string>? aliases = null, string? target = null)
    {
        var texts = new List<string>();
        AddText(texts, name);
        if (aliases is not null)
        {
            foreach (var alias in aliases) AddText(texts, alias);
        }
        AddText(texts, TargetStem(target));

        foreach (var text in texts)
        {
            var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (Matches(tokens, BrowserKeywords)) return AppCategory.Browsers;
            if (Matches(tokens, CommunicationKeywords)) return AppCategory.Communication;
            if (Matches(tokens, GameKeywords)) return AppCategory.Games;
            if (Matches(tokens, MediaKeywords)) return AppCategory.Media;
            if (Matches(tokens, ProductivityKeywords)) return AppCategory.Productivity;
            if (Matches(tokens, UtilityKeywords)) return AppCategory.Utilities;
        }
        return AppCategory.Other;
    }

    /// <summary>One category section for the grouped "All" view (category plus its apps).</summary>
    public sealed record AppCategoryGroup(AppCategory Category, IReadOnlyList<InstalledAppChoice> Apps);

    /// <summary>
    /// Groups apps into category sections in <see cref="DisplayOrder"/> (empty categories are omitted) while preserving the
    /// input order within each section. Shared by the List and Compact views so both group identically.
    /// </summary>
    public static IReadOnlyList<AppCategoryGroup> Group(IReadOnlyList<InstalledAppChoice> apps)
    {
        ArgumentNullException.ThrowIfNull(apps);
        var groups = new List<AppCategoryGroup>();
        foreach (var category in DisplayOrder)
        {
            var matching = new List<InstalledAppChoice>();
            foreach (var app in apps)
            {
                if (Classify(app) == category) matching.Add(app);
            }
            if (matching.Count > 0) groups.Add(new AppCategoryGroup(category, matching));
        }
        return groups;
    }

    /// <summary>How many apps belong to a category (<paramref name="category"/> null = all apps).</summary>
    public static int Count(IReadOnlyList<InstalledAppChoice> apps, AppCategory? category)
    {
        ArgumentNullException.ThrowIfNull(apps);
        if (category is null) return apps.Count;
        var count = 0;
        foreach (var app in apps)
        {
            if (Classify(app) == category.Value) count++;
        }
        return count;
    }

    /// <summary>
    /// Applies the selected category filter and then the normal installed-app search/ranking. An empty query returns
    /// every app in the category (never capped); a non-empty query returns ranked matches capped at <paramref name="limit"/>.
    /// </summary>
    public static IReadOnlyList<InstalledAppChoice> Filter(IReadOnlyList<InstalledAppChoice> apps, AppCategory? category, string? query, int limit = 60)
    {
        ArgumentNullException.ThrowIfNull(apps);
        if (category is null) return InstalledAppSearch.Search(apps, query, limit);
        var subset = new List<InstalledAppChoice>();
        foreach (var app in apps)
        {
            if (Classify(app) == category.Value) subset.Add(app);
        }
        return InstalledAppSearch.Search(subset, query, limit);
    }

    private static void AddText(List<string> texts, string? value)
    {
        var normalized = VoiceCommandText.Normalize(value);
        if (normalized.Length > 0) texts.Add(normalized);
    }

    private static string? TargetStem(string? target)
    {
        var text = (target ?? string.Empty).Trim().Trim('"');
        if (text.Length == 0 || text.Contains("://", StringComparison.Ordinal) ||
            text.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            return Path.GetFileNameWithoutExtension(text.Replace('/', '\\'));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static bool Matches(string[] tokens, string[] keywords)
    {
        foreach (var keyword in keywords)
        {
            var parts = keyword.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || parts.Length > tokens.Length) continue;
            for (var start = 0; start <= tokens.Length - parts.Length; start++)
            {
                var matched = true;
                for (var offset = 0; offset < parts.Length; offset++)
                {
                    if (!string.Equals(tokens[start + offset], parts[offset], StringComparison.Ordinal))
                    {
                        matched = false;
                        break;
                    }
                }
                if (matched) return true;
            }
        }
        return false;
    }
}
