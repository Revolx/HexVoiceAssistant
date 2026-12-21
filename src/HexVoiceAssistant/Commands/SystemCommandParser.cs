using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

public enum SystemCommandKind
{
    MediaPlayPause,
    MediaNext,
    MediaPrevious,
    MediaStop,
    MediaApp,
    VolumeUp,
    VolumeDown,
    Mute,
    Unmute,
    SetVolume,
    Sleep,
    SignOut,
    Restart,
    Shutdown,
    CancelShutdown,
    Screenshot,
    WindowMaximize,
    WindowRestore,
    WindowSnapLeft,
    WindowSnapRight,
    WindowMoveNextMonitor,
    WindowMovePreviousMonitor,
    WindowMoveMonitor,
    OpenSettingsPage,
    OpenSystemFolder,
    EmptyRecycleBin,
    Hibernate,
    SystemInfo,
}

/// <summary>One built-in deterministic system/media/power/window command (Value: percent or monitor number; AppTarget: app/window target or settings URI; Key: page/folder/info kind).</summary>
public sealed record SystemCommand(
    SystemCommandKind Kind,
    int Value = 0,
    string? AppTarget = null,
    bool Pause = false,
    string? Key = null);

/// <summary>Wording/severity MainForm passes to its themed ConfirmActionDialog.</summary>
public sealed record SystemConfirmation(string Title, string Message, string ConfirmLabel, bool Danger);

/// <summary>Fixed whitelists for the settings URIs and common folders/tools (no arbitrary user strings/shells).</summary>
public static class SystemCommandLocations
{
    public static readonly IReadOnlyDictionary<string, string> SettingsUris = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["windows"] = "ms-settings:",
        ["bluetooth"] = "ms-settings:bluetooth",
        ["wifi"] = "ms-settings:network-wifi",
        ["display"] = "ms-settings:display",
        ["sound"] = "ms-settings:sound",
        ["windowsupdate"] = "ms-settings:windowsupdate",
        ["startupapps"] = "ms-settings:startupapps",
        ["notifications"] = "ms-settings:notifications",
        ["powersleep"] = "ms-settings:powersleep",
        ["storagesense"] = "ms-settings:storagesense",
        ["keyboard"] = "ms-settings:keyboard",
        ["mousetouchpad"] = "ms-settings:mousetouchpad",
        ["appsfeatures"] = "ms-settings:appsfeatures",
        ["dateandtime"] = "ms-settings:dateandtime",
        ["regionlanguage"] = "ms-settings:regionlanguage",
        ["taskbar"] = "ms-settings:taskbar",
        ["privacy"] = "ms-settings:privacy",
    };

    public static readonly IReadOnlyDictionary<string, string> SettingsLabels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["windows"] = "Windows settings",
        ["bluetooth"] = "Bluetooth settings",
        ["wifi"] = "Wi-Fi settings",
        ["display"] = "Display settings",
        ["sound"] = "Sound settings",
        ["windowsupdate"] = "Windows Update settings",
        ["startupapps"] = "Startup apps settings",
        ["notifications"] = "Notification settings",
        ["powersleep"] = "Power settings",
        ["storagesense"] = "Storage settings",
        ["keyboard"] = "Keyboard settings",
        ["mousetouchpad"] = "Mouse settings",
        ["appsfeatures"] = "Installed apps",
        ["dateandtime"] = "Date and time settings",
        ["regionlanguage"] = "Language settings",
        ["taskbar"] = "Taskbar settings",
        ["privacy"] = "Privacy settings",
    };

    public static readonly IReadOnlyDictionary<string, string> FolderLabels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["documents"] = "Documents",
        ["pictures"] = "Pictures",
        ["videos"] = "Videos",
        ["music"] = "Music",
        ["desktop"] = "Desktop",
        ["home"] = "Home folder",
        ["recyclebin"] = "Recycle Bin",
        ["controlpanel"] = "Control Panel",
        ["devicemanager"] = "Device Manager",
        ["services"] = "Services",
        ["diskmanagement"] = "Disk Management",
        ["eventviewer"] = "Event Viewer",
    };

    public static bool IsKnownSettingsKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) && SettingsUris.TryGetValue(key, out var uri) &&
        uri.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase);

    public static string? SettingsUri(string? key) =>
        key is not null && SettingsUris.TryGetValue(key, out var uri) && uri.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase) ? uri : null;

    /// <summary>Fixed folder/shell targets; never accepts caller-supplied arbitrary paths.</summary>
    public static string? ResolveFolderTarget(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        static string Special(Environment.SpecialFolder folder) => Environment.GetFolderPath(folder);
        return key switch
        {
            "documents" => Special(Environment.SpecialFolder.MyDocuments),
            "pictures" => Special(Environment.SpecialFolder.MyPictures),
            "videos" => Special(Environment.SpecialFolder.MyVideos),
            "music" => Special(Environment.SpecialFolder.MyMusic),
            "desktop" => Special(Environment.SpecialFolder.DesktopDirectory),
            "home" => Special(Environment.SpecialFolder.UserProfile),
            "recyclebin" => "shell:RecycleBinFolder",
            "controlpanel" => Path.Combine(Environment.SystemDirectory, "control.exe"),
            "devicemanager" => Path.Combine(Environment.SystemDirectory, "devmgmt.msc"),
            "services" => Path.Combine(Environment.SystemDirectory, "services.msc"),
            "diskmanagement" => Path.Combine(Environment.SystemDirectory, "diskmgmt.msc"),
            "eventviewer" => Path.Combine(Environment.SystemDirectory, "eventvwr.msc"),
            _ => null,
        };
    }
}

/// <summary>
/// Pure phrase parser for built-in deterministic controls: media, volume, power, screenshot, window placement,
/// Windows settings pages, common folders/tools, Empty Recycle Bin/hibernate and read-only system info. No LLM,
/// network or transcription. It deliberately does NOT match bare "stop"/"cancel", "close X"/"lock"/"open X",
/// existing "minimize ..."/"restore all ..." or "show desktop"; the service runs it before the catalog and Start
/// Menu fallbacks so the new phrases win over Unmatched.
/// </summary>
public static class SystemCommandParser
{
    private static readonly Regex MediaPlay = new(@"^(?:play|resume)(?:\s+(?:some\s+)?(?:music|media|something|anything|a\s+song|songs?|a\s+track|tracks?|the\s+music|my\s+music))?$", RegexOptions.Compiled);
    private static readonly Regex MediaPause = new(@"^pause(?:\s+(?:the\s+|my\s+)?(?:music|media|something|a\s+song|songs?|a\s+track|tracks?))?$", RegexOptions.Compiled);
    private static readonly Regex MediaNext = new(@"^(?:skip|next)(?:\s+(?:a\s+|the\s+)?(?:song|track|music|media))?$", RegexOptions.Compiled);
    private static readonly Regex MediaPrevious = new(@"^(?:previous|last)(?:\s+(?:a\s+|the\s+)?(?:song|track|music|media))?$", RegexOptions.Compiled);
    private static readonly Regex MediaStop = new(@"^stop\s+(?:the\s+)?(?:music|media|sound)$", RegexOptions.Compiled);

    private static readonly Regex VolumeUp = new(@"^(?:turn\s+(?:the\s+)?volume\s+up|turn\s+it\s+up|turn\s+up\s+(?:the\s+)?volume|volume\s+up|increase\s+(?:the\s+)?volume|louder|raise\s+(?:the\s+)?volume)$", RegexOptions.Compiled);
    private static readonly Regex VolumeDown = new(@"^(?:turn\s+(?:the\s+)?volume\s+down|turn\s+it\s+down|turn\s+down\s+(?:the\s+)?volume|volume\s+down|decrease\s+(?:the\s+)?volume|lower\s+(?:the\s+)?volume|quieter)$", RegexOptions.Compiled);
    private static readonly Regex Mute = new(@"^mute(?:\s+(?:the\s+)?(?:volume|sound|audio|it))?$", RegexOptions.Compiled);
    private static readonly Regex Unmute = new(@"^unmute(?:\s+(?:the\s+)?(?:volume|sound|audio|it))?$", RegexOptions.Compiled);
    private static readonly Regex SetVolume = new(@"^(?:(?:set|change|turn)\s+)?(?:the\s+)?volume\s+(?:to\s+)?(\d{1,3})(?:\s*(?:%|percent))?$", RegexOptions.Compiled);

    private static readonly Regex Sleep = new(@"^(?:sleep|sleep\s+(?:the\s+|my\s+)?(?:computer|pc)|put\s+(?:the\s+|my\s+)?(?:computer|pc)\s+to\s+sleep|go\s+to\s+sleep)$", RegexOptions.Compiled);
    private static readonly Regex SignOut = new(@"^(?:sign\s+out|log\s+off|log\s+out)(?:\s+of\s+(?:windows|my\s+pc|this\s+pc|the\s+pc))?$", RegexOptions.Compiled);
    private static readonly Regex Restart = new(@"^(?:restart|reboot)(?:\s+(?:the\s+|my\s+)?(?:computer|pc))?$", RegexOptions.Compiled);
    private static readonly Regex Shutdown = new(@"^(?:shut\s+down|shut\s+down\s+(?:the\s+|my\s+)?(?:computer|pc)|turn\s+off\s+(?:the\s+|my\s+)?(?:pc|computer)|power\s+off|power\s+off\s+(?:the\s+|my\s+)?(?:pc|computer))$", RegexOptions.Compiled);
    private static readonly Regex CancelShutdown = new(@"^(?:cancel|abort|stop)\s+shutdown$", RegexOptions.Compiled);
    private static readonly Regex Screenshot = new(@"^(?:take\s+a?\s?screen\s?shot|capture\s+(?:the\s+)?screen|screenshot)$", RegexOptions.Compiled);
    private static readonly Regex Hibernate = new(@"^(?:hibernate|hibernate\s+(?:this\s+|the\s+|my\s+)?(?:computer|pc))$", RegexOptions.Compiled);
    private static readonly Regex EmptyRecycleBin = new(@"^(?:empty|clear)\s+(?:the\s+)?recycle\s+bin$", RegexOptions.Compiled);

    private static readonly Regex MediaApp = new(@"^(play|resume|pause)\s+(.+)$", RegexOptions.Compiled);

    private static readonly Regex MaximizeActive = new(@"^(?:maximize|maximise|full\s?screen)\s+(?:(?:the\s+current|the\s+active|this|current|active|the)\s+)?window$", RegexOptions.Compiled);
    private static readonly Regex MaximizeNamed = new(@"^(?:maximize|maximise|full\s?screen)\s+(.+)$", RegexOptions.Compiled);
    private static readonly Regex RestoreActive = new(@"^(?:restore|unmaximize|unmaximise|unminimize|unminimise)\s+(?:(?:the\s+current|the\s+active|this|current|active|the)\s+)?window$", RegexOptions.Compiled);
    private static readonly Regex RestoreNamed = new(@"^(?:restore|unmaximize|unmaximise|unminimize|unminimise)\s+(.+)$", RegexOptions.Compiled);
    private static readonly Regex SnapActive = new(@"^snap\s+(?:(?:(?:the\s+current|the\s+active|this|current|active|the)\s+)?window\s+)?(?:to\s+)?(?:the\s+)?(left|right)$", RegexOptions.Compiled);
    private static readonly Regex SnapNamed = new(@"^snap\s+(.+?)\s+(?:to\s+)?(?:the\s+)?(left|right)$", RegexOptions.Compiled);
    private static readonly Regex MoveActive = new(@"^move\s+(?:(?:the\s+current|the\s+active|this|current|active|the)\s+)?window\s+to\s+(.+)$", RegexOptions.Compiled);
    private static readonly Regex MoveNamed = new(@"^move\s+(.+?)\s+to\s+(.+)$", RegexOptions.Compiled);
    private static readonly Regex MonitorNumberRegex = new(@"^(?:monitor|screen)(?:\s+number)?\s+(\d{1,2})$", RegexOptions.Compiled);

    private static readonly HashSet<string> GenericMediaTargets = new(StringComparer.Ordinal)
    {
        "music", "the music", "my music", "some music",
        "something", "anything", "a song", "song", "songs", "some songs",
        "a track", "track", "tracks", "media", "the media", "sound",
    };

    private static readonly Dictionary<string, string> SettingsPhrases = BuildSettingsPhrases();
    private static readonly Dictionary<string, string> FolderPhrases = BuildFolderPhrases();
    private static readonly Dictionary<string, string> InfoPhrases = BuildInfoPhrases();

    private static void AddPhrases<T>(Dictionary<string, T> dictionary, T value, params string[] phrases)
    {
        foreach (var phrase in phrases)
        {
            var normalized = VoiceCommandText.Normalize(phrase);
            if (normalized.Length > 0) dictionary[normalized] = value;
        }
    }

    private static Dictionary<string, string> BuildSettingsPhrases()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        AddPhrases(map, "windows", "open Windows settings");
        AddPhrases(map, "bluetooth", "open Bluetooth settings");
        AddPhrases(map, "wifi", "open Wi-Fi settings", "open WiFi settings", "open network settings");
        AddPhrases(map, "display", "open display settings");
        AddPhrases(map, "sound", "open sound settings", "open audio settings");
        AddPhrases(map, "windowsupdate", "open Windows Update settings");
        AddPhrases(map, "startupapps", "open startup apps settings");
        AddPhrases(map, "notifications", "open notification settings", "open notifications settings");
        AddPhrases(map, "powersleep", "open power settings", "open power and sleep settings");
        AddPhrases(map, "storagesense", "open storage settings");
        AddPhrases(map, "keyboard", "open keyboard settings");
        AddPhrases(map, "mousetouchpad", "open mouse settings");
        AddPhrases(map, "appsfeatures", "open installed apps", "open apps and features");
        AddPhrases(map, "dateandtime", "open date and time settings");
        AddPhrases(map, "regionlanguage", "open language settings");
        AddPhrases(map, "taskbar", "open taskbar settings");
        AddPhrases(map, "privacy", "open privacy settings");
        return map;
    }

    private static Dictionary<string, string> BuildFolderPhrases()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        AddPhrases(map, "documents", "open documents", "open my documents", "open documents folder");
        AddPhrases(map, "pictures", "open pictures", "open my pictures", "open pictures folder");
        AddPhrases(map, "videos", "open videos", "open my videos", "open videos folder", "open movies", "open movies folder");
        AddPhrases(map, "music", "open music", "open my music", "open music folder");
        AddPhrases(map, "desktop", "open desktop", "open my desktop");
        AddPhrases(map, "home", "open home folder", "open user folder");
        AddPhrases(map, "recyclebin", "open recycle bin", "open the recycle bin", "open recyclebin");
        AddPhrases(map, "controlpanel", "open control panel");
        AddPhrases(map, "devicemanager", "open device manager");
        AddPhrases(map, "services", "open services");
        AddPhrases(map, "diskmanagement", "open disk management");
        AddPhrases(map, "eventviewer", "open event viewer");
        return map;
    }

    private static Dictionary<string, string> BuildInfoPhrases()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        AddPhrases(map, "time", "what time is it", "what's the time", "whats the time", "tell me the time", "what time is it now");
        AddPhrases(map, "date", "what's the date", "whats the date", "what is today's date", "what is todays date", "what day is it", "what's today's date");
        AddPhrases(map, "disk", "how much disk space is left", "how much space is left", "free disk space", "disk space");
        AddPhrases(map, "memory", "how much memory is free", "how much ram is free", "memory usage", "ram usage");
        AddPhrases(map, "ip", "what's my ip address", "what is my ip", "my ip address", "what's my ip", "whats my ip", "whats my ip address");
        AddPhrases(map, "uptime", "how long has my pc been running", "how long has my computer been running", "system uptime", "uptime");
        AddPhrases(map, "battery", "battery level", "what's my battery", "how much battery", "battery status");
        // "computer status" is reduced to "status" by VoiceCommandText's wake-word strip ("computer "), so accept both.
        AddPhrases(map, "status", "system status", "computer status", "status", "how is my pc doing", "how is my computer doing");
        return map;
    }

    public static bool TryParse(string? transcript, out SystemCommand? command)
    {
        command = null;
        var text = VoiceCommandText.PrepareCommandText(transcript);
        if (text.Length == 0) return false;

        // ---- media ----
        if (MediaStop.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.MediaStop); return true; }
        if (MediaNext.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.MediaNext); return true; }
        if (MediaPrevious.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.MediaPrevious); return true; }
        if (MediaPlay.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.MediaPlayPause); return true; }
        if (MediaPause.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.MediaPlayPause); return true; }

        var appMatch = MediaApp.Match(text);
        if (appMatch.Success)
        {
            var verb = appMatch.Groups[1].Value;
            var target = VoiceCommandText.CleanRequestedTarget(appMatch.Groups[2].Value).Trim();
            if (target.Length > 0 && !GenericMediaTargets.Contains(target))
            {
                command = new SystemCommand(SystemCommandKind.MediaApp, AppTarget: target, Pause: verb == "pause");
                return true;
            }
            command = new SystemCommand(SystemCommandKind.MediaPlayPause);
            return true;
        }

        // ---- volume ----
        if (VolumeUp.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.VolumeUp); return true; }
        if (VolumeDown.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.VolumeDown); return true; }
        if (Mute.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Mute); return true; }
        if (Unmute.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Unmute); return true; }
        var setVolume = SetVolume.Match(text);
        if (setVolume.Success && int.TryParse(setVolume.Groups[1].Value, out var percent))
        {
            command = new SystemCommand(SystemCommandKind.SetVolume, Math.Clamp(percent, 0, 100));
            return true;
        }

        // ---- power / recycle / hibernate ----
        if (CancelShutdown.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.CancelShutdown); return true; }
        if (Sleep.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Sleep); return true; }
        if (Hibernate.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Hibernate); return true; }
        if (EmptyRecycleBin.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.EmptyRecycleBin); return true; }
        if (SignOut.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.SignOut); return true; }
        if (Restart.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Restart); return true; }
        if (Shutdown.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Shutdown); return true; }
        if (Screenshot.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Screenshot); return true; }

        // ---- window management (active window or a named running app; never launches) ----
        if (MaximizeActive.IsMatch(text))
        {
            command = new SystemCommand(SystemCommandKind.WindowMaximize);
            return true;
        }
        var maximizeMatch = MaximizeNamed.Match(text);
        if (maximizeMatch.Success)
        {
            var target = VoiceCommandText.CleanRequestedTarget(maximizeMatch.Groups[1].Value).Trim();
            if (target.Length > 0) { command = new SystemCommand(SystemCommandKind.WindowMaximize, AppTarget: target); return true; }
        }
        if (RestoreActive.IsMatch(text))
        {
            command = new SystemCommand(SystemCommandKind.WindowRestore);
            return true;
        }
        var restoreMatch = RestoreNamed.Match(text);
        if (restoreMatch.Success)
        {
            var target = VoiceCommandText.CleanRequestedTarget(restoreMatch.Groups[1].Value).Trim();
            var normalizedTarget = VoiceCommandText.Normalize(target);
            // Keep the existing "restore all [windows/apps]" built-in (VoiceCommandParser RestoreAll) intact.
            var reserved = normalizedTarget.Length == 0 || normalizedTarget == "all" || normalizedTarget == "everything" ||
                           normalizedTarget.StartsWith("all ", StringComparison.Ordinal);
            if (!reserved) { command = new SystemCommand(SystemCommandKind.WindowRestore, AppTarget: target); return true; }
        }
        if (SnapActive.IsMatch(text))
        {
            var left = SnapActive.Match(text).Groups[1].Value == "left";
            command = new SystemCommand(left ? SystemCommandKind.WindowSnapLeft : SystemCommandKind.WindowSnapRight);
            return true;
        }
        var snapMatch = SnapNamed.Match(text);
        if (snapMatch.Success)
        {
            var target = VoiceCommandText.CleanRequestedTarget(snapMatch.Groups[1].Value).Trim();
            if (target.Length > 0)
            {
                var left = snapMatch.Groups[2].Value == "left";
                command = new SystemCommand(left ? SystemCommandKind.WindowSnapLeft : SystemCommandKind.WindowSnapRight, AppTarget: target);
                return true;
            }
        }
        var moveActive = MoveActive.Match(text);
        if (moveActive.Success)
        {
            if (TryParseMonitorDestination(moveActive.Groups[1].Value, out var monitorNumber, out var direction))
            {
                command = MoveCommand(monitorNumber, direction);
                return true;
            }
            return false;
        }
        var moveNamed = MoveNamed.Match(text);
        if (moveNamed.Success)
        {
            var target = VoiceCommandText.CleanRequestedTarget(moveNamed.Groups[1].Value).Trim();
            if (target.Length > 0 && TryParseMonitorDestination(moveNamed.Groups[2].Value, out var monitorNumber, out var direction))
            {
                command = MoveCommand(monitorNumber, direction, target);
                return true;
            }
        }

        // ---- settings pages / common folders / read-only system info (fixed normalized phrase dictionaries) ----
        var lookup = text.StartsWith("open the ", StringComparison.Ordinal) ? "open " + text[9..] : text;
        if (SettingsPhrases.TryGetValue(lookup, out var settingsKey) &&
            SystemCommandLocations.SettingsUri(settingsKey) is { } settingsUri)
        {
            command = new SystemCommand(SystemCommandKind.OpenSettingsPage, AppTarget: settingsUri, Key: settingsKey);
            return true;
        }
        if (FolderPhrases.TryGetValue(lookup, out var folderKey) && SystemCommandLocations.FolderLabels.ContainsKey(folderKey))
        {
            command = new SystemCommand(SystemCommandKind.OpenSystemFolder, Key: folderKey);
            return true;
        }
        if (InfoPhrases.TryGetValue(text, out var infoKind))
        {
            command = new SystemCommand(SystemCommandKind.SystemInfo, Key: infoKind);
            return true;
        }
        return false;
    }

    public static SystemCommand? Parse(string? transcript) => TryParse(transcript, out var command) ? command : null;

    private static SystemCommand MoveCommand(int? monitorNumber, int direction, string? target = null)
    {
        if (monitorNumber.HasValue) return new SystemCommand(SystemCommandKind.WindowMoveMonitor, monitorNumber.Value, target);
        return new SystemCommand(direction >= 0 ? SystemCommandKind.WindowMoveNextMonitor : SystemCommandKind.WindowMovePreviousMonitor, AppTarget: target);
    }

    private static bool TryParseMonitorDestination(string destination, out int? monitorNumber, out int direction)
    {
        monitorNumber = null;
        direction = 1;
        var text = VoiceCommandText.Normalize(destination);
        if (text.Length == 0) return false;
        switch (text)
        {
            case "next monitor":
            case "next screen":
            case "the next monitor":
            case "the next screen":
            case "other monitor":
            case "other screen":
            case "the other monitor":
            case "the other screen":
            case "another monitor":
            case "another screen":
                direction = 1;
                return true;
            case "previous monitor":
            case "previous screen":
            case "the previous monitor":
            case "the previous screen":
            case "last monitor":
            case "last screen":
                direction = -1;
                return true;
        }
        var match = MonitorNumberRegex.Match(text);
        if (match.Success && int.TryParse(match.Groups[1].Value, out var number))
        {
            monitorNumber = number;
            return true;
        }
        return false;
    }
}
