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
    VolumeStatus,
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
    ScreenshotScheduled,
    ScreenshotCancel,
    ScreenshotAllMonitors,
    ScreenshotClipboard,
    ScreenshotShareX,
    ScreenOff,
    ShutdownScheduled,
    RestartScheduled,
    WindowCenter,
    WindowTopmostOn,
    WindowTopmostOff,
    BrightnessUp,
    BrightnessDown,
    BrightnessSet,
    BrightnessStatus,
    KeepAwakeOn,
    KeepAwakeOff,
    KeepAwakeStatus,
    // 0.53: Wi-Fi/Bluetooth radio toggles + status, audio output status/list/switch, per-app volume & mute over
    // Windows Core Audio sessions, and on-device screen reading (OCR; both Pro-gated) — all added below.
    WifiOn,
    WifiOff,
    WifiStatus,
    BluetoothOn,
    BluetoothOff,
    BluetoothStatus,
    AudioOutputStatus,
    AudioOutputList,
    AudioOutputSwitch,
    AppVolumeUp,
    AppVolumeDown,
    AppMute,
    AppUnmute,
    AppSetVolume,
    AppVolumeStatus,
    ScreenRead,
    ScreenReadCopy,
}
/// <summary>One built-in deterministic system/media/power/window command (Value: percent or monitor number; AppTarget: app/window target, settings URI or audio output name; Key: page/folder/info kind; ToggleIntent: the user asked to turn a settings-only feature on/off, so the shortcut must say it is opening Settings).</summary>
public sealed record SystemCommand(
    SystemCommandKind Kind,
    int Value = 0,
    string? AppTarget = null,
    bool Pause = false,
    string? Key = null,
    bool AllMonitors = false,
    bool ToggleIntent = false,
    bool AllAudio = false);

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
        ["defaultapps"] = "ms-settings:defaultapps",
        ["camera"] = "ms-settings:camera",
        ["microphoneprivacy"] = "ms-settings:privacy-microphone",
        ["locationprivacy"] = "ms-settings:privacy-location",
        ["vpn"] = "ms-settings:network-vpn",
        ["proxy"] = "ms-settings:network-proxy",
        ["advancednetwork"] = "ms-settings:network-advancedsettings",
        ["recovery"] = "ms-settings:recovery",
        ["optionalfeatures"] = "ms-settings:optionalfeatures",
        ["multitasking"] = "ms-settings:multitasking",
        ["clipboard"] = "ms-settings:clipboard",
        ["developers"] = "ms-settings:developers",
        ["signinoptions"] = "ms-settings:signinoptions",
        ["accessibility"] = "ms-settings:accessibility",
        ["lockscreen"] = "ms-settings:lockscreen",
        ["personalization"] = "ms-settings:personalization",
        // 0.53: Windows has no public Night light / Focus assist toggle API; these pages are the honest shortcut.
        ["nightlight"] = "ms-settings:nightlight",
        ["focusassist"] = "ms-settings:quiethours",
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
        ["defaultapps"] = "Default apps settings",
        ["camera"] = "Camera settings",
        ["microphoneprivacy"] = "Microphone privacy settings",
        ["locationprivacy"] = "Location privacy settings",
        ["vpn"] = "VPN settings",
        ["proxy"] = "Proxy settings",
        ["advancednetwork"] = "Advanced network settings",
        ["recovery"] = "Recovery settings",
        ["optionalfeatures"] = "Optional features",
        ["multitasking"] = "Multitasking settings",
        ["clipboard"] = "Clipboard settings",
        ["developers"] = "Developer settings",
        ["signinoptions"] = "Sign-in options",
        ["accessibility"] = "Accessibility settings",
        ["lockscreen"] = "Lock screen settings",
        ["personalization"] = "Personalization settings",
        ["nightlight"] = "Night light settings",
        ["focusassist"] = "Focus assist and Do not disturb settings",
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
        ["terminal"] = "Windows Terminal",
        ["powershell"] = "PowerShell",
        ["cmd"] = "Command Prompt",
        ["notepad"] = "Notepad",
        ["calculator"] = "Calculator",
        ["paint"] = "Paint",
        ["taskscheduler"] = "Task Scheduler",
        ["resourcemonitor"] = "Resource Monitor",
        ["computermanagement"] = "Computer Management",
        ["performancemonitor"] = "Performance Monitor",
        ["systeminformation"] = "System Information",
        ["diskcleanup"] = "Disk Cleanup",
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
            // 0.31 tools: fixed executables/MMC snap-ins; System32 absolute where those files live there.
            "terminal" => SystemTool("wt.exe", "wt.exe"),
            "powershell" => SystemTool(Path.Combine("WindowsPowerShell", "v1.0", "powershell.exe"), "powershell.exe"),
            "cmd" => SystemTool("cmd.exe", "cmd.exe"),
            "notepad" => SystemTool("notepad.exe", "notepad.exe"),
            "calculator" => SystemTool("calc.exe", "calc.exe"),
            "paint" => SystemTool("mspaint.exe", "mspaint.exe"),
            "taskscheduler" => SystemTool("taskschd.msc", "taskschd.msc"),
            "resourcemonitor" => SystemTool("resmon.exe", "resmon.exe"),
            "computermanagement" => SystemTool("compmgmt.msc", "compmgmt.msc"),
            "performancemonitor" => SystemTool("perfmon.exe", "perfmon.exe"),
            "systeminformation" => SystemTool("msinfo32.exe", "msinfo32.exe"),
            "diskcleanup" => SystemTool("cleanmgr.exe", "cleanmgr.exe"),
            _ => null,
        };
    }

    private static string SystemTool(string system32Relative, string fallback)
    {
        try
        {
            var full = Path.Combine(Environment.SystemDirectory, system32Relative);
            return File.Exists(full) ? full : fallback;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return fallback;
        }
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
    // 0.51: free, deterministic read-only volume status (current percent / muted). Apostrophes are optional:
    // "what's my volume" normalises to "what s my volume"; "whats my volume" stays one word. Never matches volume
    // up/down, mute/unmute, set volume, brightness or other built-ins.
    private static readonly Regex VolumeStatus = new(
        @"^(?:" +
        @"what(?:s|\s+s|\s+is)\s+my\s+(?:volume|sound)(?:\s+(?:level|status))?" +
        @"|what(?:s|\s+s|\s+is)\s+the\s+(?:volume|sound)(?:\s+(?:level|status))?" +
        @"|(?:the\s+|my\s+)?(?:volume|sound)\s+(?:level|status)" +
        @"|how\s+loud\s+is\s+(?:it|(?:the\s+|my\s+)?(?:volume|sound)|the\s+audio)" +
        @"|is\s+(?:it|(?:the\s+|my\s+)?(?:volume|sound|audio|output))\s+muted" +
        @"|am\s+i\s+muted" +
        @")$",
        RegexOptions.Compiled);

    // ----- 0.53: per-app volume & mute (free; Windows Core Audio sessions) -----
    // These run AFTER the global volume/mute forms above, so "mute", "mute volume", "volume up", "set volume to 30"
    // and "what's my volume" keep their exact existing behaviour. After VoiceCommandText normalisation an
    // apostrophe becomes a space ("Chrome's" -> "chrome s", "what's" -> "what s"), so each app target accepts an
    // optional trailing "s" possessive marker which the shared app-target cleanup removes. "all audio"/"everything"
    // (plus small synonyms) are captured as an app target here and mapped to AllAudio by TryAppAudioTarget.
    private static readonly Regex AppVolumeStatusWhat = new(
        @"^what(?:s|\s+s|\s+is)\s+(?<app>.+?)(?:\s+s)?\s+(?:volume|sound|audio)(?:\s+(?:level|status))?$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeStatusOf = new(
        @"^what(?:s|\s+s|\s+is)\s+the\s+(?:volume|sound|audio)(?:\s+(?:level|status))?\s+(?:of|for|on|in)\s+(?<app>.+)$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeStatusHowLoudFor = new(
        @"^how\s+loud\s+is\s+(?:the\s+)?(?:volume|sound|audio)(?:\s+level)?\s+(?:of|for|on|in)\s+(?<app>.+)$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeStatusHowLoud = new(
        @"^how\s+loud\s+is\s+(?<app>.+?)(?:\s+s)?(?:\s+(?:volume|sound|audio))?$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeStatusMutedOf = new(
        @"^is\s+(?:the\s+)?(?:volume|sound|audio)(?:\s+level)?\s+(?:of|for|on|in)\s+(?<app>.+?)\s+muted$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeStatusMuted = new(
        @"^is\s+(?<app>.+?)(?:\s+s)?(?:\s+(?:volume|sound|audio|output))?\s+muted$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeStatusNamed = new(
        @"^(?<app>.+?)(?:\s+s)?\s+(?:volume|sound|audio)\s+(?:level|status)$", RegexOptions.Compiled);

    private static readonly Regex AppMuteAudioFor = new(
        @"^(?:mute|silence)\s+(?:the\s+)?(?:audio|sound|volume)\s+(?:for|of|on|in|from)\s+(?<app>.+)$", RegexOptions.Compiled);
    private static readonly Regex AppMutePrefix = new(
        @"^(?:mute|silence)\s+(?:the\s+)?(?<app>.+?)(?:\s+s)?(?:\s+(?:audio|sound|volume))?$", RegexOptions.Compiled);
    private static readonly Regex AppUnmuteAudioFor = new(
        @"^(?:unmute|unsilence)\s+(?:the\s+)?(?:audio|sound|volume)\s+(?:for|of|on|in|from)\s+(?<app>.+)$", RegexOptions.Compiled);
    private static readonly Regex AppUnmutePrefix = new(
        @"^(?:unmute|unsilence)\s+(?:the\s+)?(?<app>.+?)(?:\s+s)?(?:\s+(?:audio|sound|volume))?$", RegexOptions.Compiled);

    private static readonly Regex AppSetVolumeFor = new(
        @"^(?:set|change|put|adjust|turn)\s+(?:the\s+)?(?:volume|sound|audio)(?:\s+level)?\s+(?:for|of|on|in)\s+(?<app>.+?)\s+(?:to|at)\s+(?<pct>\d{1,3})(?:\s*percent)?$", RegexOptions.Compiled);
    private static readonly Regex AppSetVolumeApp = new(
        @"^(?:set|change|put|adjust|turn)\s+(?:the\s+)?(?<app>.+?)(?:\s+s)?\s+(?:volume|sound|audio)(?:\s+level)?\s+(?:(?:to|at)\s+)?(?<pct>\d{1,3})(?:\s*percent)?$", RegexOptions.Compiled);
    private static readonly Regex AppSetVolumeTo = new(
        @"^(?:set|change|put|adjust|turn)\s+(?:the\s+)?(?<app>.+?)(?:\s+s)?(?:\s+(?:volume|sound|audio))?(?:\s+level)?\s+(?:to|at)\s+(?<pct>\d{1,3})(?:\s*percent)?$", RegexOptions.Compiled);
    private static readonly Regex AppSetVolumeBare = new(
        @"^(?<app>.+?)(?:\s+s)?\s+(?:volume|sound|audio)(?:\s+level)?\s+(?:(?:to|at)\s+)?(?<pct>\d{1,3})(?:\s*percent)?$", RegexOptions.Compiled);

    private static readonly Regex AppVolumeUpPrefix = new(
        @"^(?:turn\s+up|increase|raise|bump\s+up|bump|boost)\s+(?:the\s+)?(?<app>.+?)(?:\s+s)?\s+(?:volume|sound|audio)(?:\s+level)?(?:\s+up)?$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeDownPrefix = new(
        @"^(?:turn\s+down|decrease|lower|reduce|drop|bring\s+down)\s+(?:the\s+)?(?<app>.+?)(?:\s+s)?\s+(?:volume|sound|audio)(?:\s+level)?(?:\s+down)?$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeUpVerbFor = new(
        @"^(?:turn\s+up|increase|raise|bump\s+up|bump|boost)\s+(?:the\s+)?(?:volume|sound|audio)(?:\s+level)?\s+(?:for|of|on|in)\s+(?<app>.+)$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeDownVerbFor = new(
        @"^(?:turn\s+down|decrease|lower|reduce|drop|bring\s+down)\s+(?:the\s+)?(?:volume|sound|audio)(?:\s+level)?\s+(?:for|of|on|in)\s+(?<app>.+)$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeUpTurnFor = new(
        @"^turn\s+(?:the\s+)?(?:volume|sound|audio)(?:\s+level)?\s+up\s+(?:for|of|on|in)\s+(?<app>.+)$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeDownTurnFor = new(
        @"^turn\s+(?:the\s+)?(?:volume|sound|audio)(?:\s+level)?\s+down\s+(?:for|of|on|in)\s+(?<app>.+)$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeUpFor = new(
        @"^(?:turn\s+)?(?:the\s+)?(?:volume|sound|audio)\s+up\s+(?:for|of|on|in)\s+(?<app>.+)$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeDownFor = new(
        @"^(?:turn\s+)?(?:the\s+)?(?:volume|sound|audio)\s+down\s+(?:for|of|on|in)\s+(?<app>.+)$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeUpTurnApp = new(
        @"^turn\s+(?:the\s+)?(?<app>.+?)(?:\s+s)?\s+(?:volume|sound|audio)\s+up$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeDownTurnApp = new(
        @"^turn\s+(?:the\s+)?(?<app>.+?)(?:\s+s)?\s+(?:volume|sound|audio)\s+down$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeUpNamed = new(
        @"^(?<app>.+?)(?:\s+s)?\s+(?:volume|sound|audio)\s+up$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeDownNamed = new(
        @"^(?<app>.+?)(?:\s+s)?\s+(?:volume|sound|audio)\s+down$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeUpTurn = new(
        @"^turn\s+(?:the\s+)?(?<app>.+?)\s+up$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeDownTurn = new(
        @"^turn\s+(?:the\s+)?(?<app>.+?)\s+down$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeUpVerbApp = new(
        @"^(?:turn\s+up|increase|raise|bump\s+up|bump|boost)\s+(?:the\s+)?(?<app>.+)$", RegexOptions.Compiled);
    private static readonly Regex AppVolumeDownVerbApp = new(
        @"^(?:turn\s+down|decrease|lower|reduce|drop|bring\s+down)\s+(?:the\s+)?(?<app>.+)$", RegexOptions.Compiled);

    private static readonly Regex Sleep = new(@"^(?:sleep|sleep\s+(?:the\s+|my\s+)?(?:computer|pc)|put\s+(?:the\s+|my\s+)?(?:computer|pc)\s+to\s+sleep|go\s+to\s+sleep)$", RegexOptions.Compiled);
    private static readonly Regex SignOut = new(@"^(?:sign\s+out|log\s+off|log\s+out)(?:\s+of\s+(?:windows|my\s+pc|this\s+pc|the\s+pc))?$", RegexOptions.Compiled);
    private static readonly Regex Restart = new(@"^(?:restart|reboot)(?:\s+(?:the\s+|my\s+)?(?:computer|pc))?$", RegexOptions.Compiled);
    private static readonly Regex Shutdown = new(@"^(?:shut\s+down|shut\s+down\s+(?:the\s+|my\s+)?(?:computer|pc)|turn\s+off\s+(?:the\s+|my\s+)?(?:pc|computer)|power\s+off|power\s+off\s+(?:the\s+|my\s+)?(?:pc|computer))$", RegexOptions.Compiled);
    private static readonly Regex CancelShutdown = new(@"^(?:cancel|abort|stop)\s+shutdown$", RegexOptions.Compiled);
    private static readonly Regex Screenshot = new(@"^(?:take\s+a?\s?screen\s?shot|capture\s+(?:the\s+)?screen|screenshot)$", RegexOptions.Compiled);
    private static readonly Regex ScreenshotScheduledRegex = new(@"^(?:(?:take\s+)?(?:a\s+)?screenshot|capture\s+(?:the\s+)?screen)\s+(?:in|after)\s+(\d{1,5})\s*(seconds?|secs?|minutes?|mins?|hours?|hrs?)$", RegexOptions.Compiled);
    private static readonly Regex ScreenshotCancelRegex = new(@"^(?:cancel|stop)\s+(?:the\s+)?screenshot(?:\s+timer)?$", RegexOptions.Compiled);
    private static readonly Regex ScreenshotAllRegex = new(@"^(?:(?:take\s+)?(?:a\s+)?screenshot|capture(?:\s+the\s+screen)?)\s+(?:of\s+)?(?:all\s+(?:the\s+)?(?:monitors?|screens?|displays?)|all\s+screens?)$", RegexOptions.Compiled);
    private static readonly Regex ScreenshotClipboardRegex = new(@"^(?:copy\s+(?:a\s+|the\s+)?screenshot(?:\s+to\s+(?:the\s+)?clipboard)?|screenshot\s+to\s+(?:the\s+)?clipboard|capture\s+(?:the\s+)?screen\s+to\s+(?:the\s+)?clipboard)$", RegexOptions.Compiled);
    private static readonly Regex ScreenshotShareXRegex = new(@"^(?:take\s+(?:a\s+)?sharex\s+screenshot|sharex\s+screenshot|(?:take\s+)?(?:a\s+)?screenshot\s+(?:with|using)\s+sharex|use\s+sharex\s+to\s+take\s+(?:a\s+)?screenshot)$", RegexOptions.Compiled);
    // ---- 0.53 on-device screen reading (OCR; Pro-gated in VoiceAssistantService before execution) ----
    // Read: read [out|me|aloud] [all] [the|this|my|current|active] screen|display|monitor [text|contents];
    //       read [all] [the] text|contents on|from|of [the|this|my|current|active] screen|display|monitor;
    //       read [me|out] what's|what is on [my|the|this] screen|display|monitor;
    //       [tell me|say] what's|what is [currently] on [my|the|this] screen|display|monitor [right now].
    private static readonly Regex ScreenReadRegex = new(
        @"^(?:" +
        @"read(?:s)?\s+(?:(?:me|it|out|aloud|to\s+me)\s+)*(?:all\s+)?(?:(?:the|this|my|current|active)\s+){0,2}(?:screen|display|monitor)(?:\s+(?:text|contents?))?(?:\s+(?:to\s+me|for\s+me|out\s+loud|aloud))?" +
        @"|read(?:s)?\s+(?:(?:me|it|out|aloud|to\s+me)\s+)*(?:all\s+)?(?:(?:the|this|my|current|active)\s+){0,2}(?:text|contents?)\s+(?:on|from|of)\s+(?:(?:the|this|my|current|active)\s+){0,2}(?:screen|display|monitor)(?:\s+(?:to\s+me|for\s+me|out\s+loud|aloud))?" +
        @"|read(?:s)?\s+(?:(?:me|out|aloud)\s+)?what(?:s|\s+s|\s+is)\s+(?:currently\s+)?on\s+(?:(?:my|the|this)\s+)?(?:screen|display|monitor)(?:\s+(?:(?:right\s+)?now|at\s+the\s+moment))?(?:\s+(?:to\s+me|for\s+me|out\s+loud|aloud))?" +
        @"|(?:tell\s+me\s+|say\s+)?what(?:s|\s+s|\s+is)\s+(?:currently\s+)?on\s+(?:(?:my|the|this)\s+)?(?:screen|display|monitor)(?:\s+(?:(?:right\s+)?now|at\s+the\s+moment))?" +
        @")$",
        RegexOptions.Compiled);

    // Copy: copy [all] [the] text|contents from|on|of [the|this|my|current|active] screen|display|monitor [to (the) clipboard];
    //       copy [the|this|my] screen|display|monitor['s] text [to (the) clipboard];
    //       copy everything|what's|what is on|from [my|the|this] screen|display|monitor [to (the) clipboard].
    private static readonly Regex ScreenReadCopyRegex = new(
        @"^(?:cop(?:y|ies)\s+(?:" +
        @"(?:all\s+)?(?:(?:the|this|my|current)\s+){0,2}(?:text|contents?)\s+(?:on|from|of)\s+(?:(?:the|this|my|current|active)\s+){0,2}(?:screen|display|monitor)" +
        @"|(?:all\s+)?(?:(?:the|this|my|current)\s+){0,2}(?:screen|display|monitor)(?:\s+s)?\s+(?:text|contents?)" +
        @"|(?:everything|what(?:s|\s+s|\s+is))\s+(?:currently\s+)?(?:on|from|of)\s+(?:(?:my|the|this)\s+)?(?:screen|display|monitor)(?:\s+(?:(?:right\s+)?now|at\s+the\s+moment))?" +
        @"))(?:\s+to\s+(?:the\s+)?clipboard)?(?:\s+for\s+me)?$",
        RegexOptions.Compiled);

    private static readonly Regex ScreenOffRegex = new(@"^(?:turn\s+off\s+(?:the\s+|my\s+)?(?:screen|monitor|monitors|display|displays)|(?:screen|monitor|monitors|display|displays)\s+off)$", RegexOptions.Compiled);
    private static readonly Regex ScheduledShutdownRegex = new(@"^(?:shut\s*down|turn\s+off|power\s+off)(?:\s+(?:the\s+|my\s+)?(?:computer|pc))?\s+in\s+(\d{1,6})\s*(seconds?|secs?|minutes?|mins?|hours?|hrs?)$", RegexOptions.Compiled);
    private static readonly Regex ScheduledRestartRegex = new(@"^(?:restart|reboot)(?:\s+(?:the\s+|my\s+)?(?:computer|pc))?\s+in\s+(\d{1,6})\s*(seconds?|secs?|minutes?|mins?|hours?|hrs?)$", RegexOptions.Compiled);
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
    private static readonly Regex CenterActiveRegex = new(@"^(?:center|centre)\s+(?:(?:the\s+current|the\s+active|this|current|active|the)\s+)?window$", RegexOptions.Compiled);
    private static readonly Regex CenterNamedRegex = new(@"^(?:center|centre)\s+(.+)$", RegexOptions.Compiled);
    private static readonly Regex TopmostOnActiveRegex = new(@"^(?:keep\s+(?:(?:the\s+current|the\s+active|this|current|active|the)\s+)?window\s+on\s+top|pin\s+(?:(?:the\s+current|the\s+active|this|current|active|the)\s+)?window|always\s+on\s+top\s+(?:(?:the\s+current|the\s+active|this|current|active|the)\s+)?window|(?:(?:the\s+current|the\s+active|this|current|active|the)\s+)?window\s+always\s+on\s+top)$", RegexOptions.Compiled);
    private static readonly Regex TopmostOnNamedRegex = new(@"^(?:keep\s+(.+?)\s+on\s+top|pin\s+(.+)|always\s+on\s+top\s+(.+))$", RegexOptions.Compiled);
    private static readonly Regex TopmostOffActiveRegex = new(@"^(?:unpin\s+(?:(?:the\s+current|the\s+active|this|current|active|the)\s+)?window|stop\s+keeping\s+(?:(?:the\s+current|the\s+active|this|current|active|the)\s+)?window\s+on\s+top|take\s+(?:(?:the\s+current|the\s+active|this|current|active|the)\s+)?window\s+off\s+top|turn\s+off\s+always\s+on\s+top|always\s+on\s+top\s+off)$", RegexOptions.Compiled);
    private static readonly Regex TopmostOffNamedRegex = new(@"^(?:unpin\s+(.+)|stop\s+keeping\s+(.+?)\s+on\s+top|take\s+(.+?)\s+off\s+top|always\s+on\s+top\s+off\s+(.+))$", RegexOptions.Compiled);
    private static readonly Regex DriveInfoRegex = new(@"^(?:(?:how\s+much\s+(?:disk\s+)?space\s+is\s+left\s+on|how\s+much\s+free\s+space\s+(?:is\s+)?(?:left\s+)?on|free\s+space\s+on)\s+(?:the\s+)?(?:drive\s+)?([a-z])(?:\s+drive)?|([a-z])\s+drive\s+free\s+space)$", RegexOptions.Compiled);
    // 0.47-0.50: optional "on all monitors/screens/displays" suffix shared by the brightness up/down/set forms.
    private const string BrightnessAllMonitorsSuffix = @"(?:\s+on\s+all\s+(?:monitors?|screens?|displays?))?";

    // 0.50: natural screen/display/monitor brightness synonyms on top of the 0.31 forms.
    // Up: brightness up | (increase|raise|turn up|turn ... up) [the/my] [screen|display|monitor] brightness |
    //     [the/my] screen|display|monitor brightness up | brighter | brighten [the/my] screen|display|monitor.
    private static readonly Regex BrightnessUpRegex = new(
        @"^(?:" +
        @"brightness\s+up" +
        @"|increase\s+(?:(?:the|my)\s+)?(?:screen\s+|display\s+|monitor\s+)?brightness" +
        @"|raise\s+(?:(?:the|my)\s+)?(?:screen\s+|display\s+|monitor\s+)?brightness" +
        @"|turn\s+up\s+(?:(?:the|my)\s+)?(?:screen\s+|display\s+|monitor\s+)?brightness" +
        @"|turn\s+(?:(?:the|my)\s+)?(?:screen\s+|display\s+|monitor\s+)?brightness\s+up" +
        @"|(?:(?:the|my)\s+)?(?:screen|display|monitor)\s+brightness\s+up" +
        @"|brighter" +
        @"|brighten(?:\s+(?:(?:the|my)\s+)?(?:screen|display|monitor))?" +
        @")" + BrightnessAllMonitorsSuffix + @"$",
        RegexOptions.Compiled);

    // Down: brightness down | (decrease|lower|turn down|turn ... down) [the/my] [screen|display|monitor] brightness |
    //       [the/my] screen|display|monitor brightness down | dimmer | dim [the/my] screen|display|monitor.
    // Never matches "turn off the screen" / "screen off" (those need the word brightness or dim/brighten).
    private static readonly Regex BrightnessDownRegex = new(
        @"^(?:" +
        @"brightness\s+down" +
        @"|decrease\s+(?:(?:the|my)\s+)?(?:screen\s+|display\s+|monitor\s+)?brightness" +
        @"|lower\s+(?:(?:the|my)\s+)?(?:screen\s+|display\s+|monitor\s+)?brightness" +
        @"|turn\s+down\s+(?:(?:the|my)\s+)?(?:screen\s+|display\s+|monitor\s+)?brightness" +
        @"|turn\s+(?:(?:the|my)\s+)?(?:screen\s+|display\s+|monitor\s+)?brightness\s+down" +
        @"|(?:(?:the|my)\s+)?(?:screen|display|monitor)\s+brightness\s+down" +
        @"|dimmer" +
        @"|dim(?:\s+(?:(?:the|my)\s+)?(?:screen|display|monitor))?" +
        @")" + BrightnessAllMonitorsSuffix + @"$",
        RegexOptions.Compiled);

    // Set (0.50 adds screen/display/monitor forms; every alternative captures the percent as "pct"):
    //   [set/change/turn] [the/my] [screen|display|monitor] brightness [to] N [percent]
    //   [set/change/turn] [the/my] brightness on [the/my] screen|display|monitor to N
    //   [the/my] brightness on [the/my] screen|display|monitor to N / set brightness on all monitors to N / set all monitors brightness to N
    private static readonly Regex BrightnessSetRegex = new(
        @"^(?:" +
        @"(?:set|change|turn)\s+(?:(?:the|my)\s+)?(?:screen\s+|display\s+|monitor\s+)?brightness\s+(?:to\s+)?(?<pct>\d{1,3})(?:\s*percent)?" +
        @"|(?:(?:the|my)\s+)?(?:screen\s+|display\s+|monitor\s+)?brightness\s+(?:to\s+)?(?<pct>\d{1,3})(?:\s*percent)?" +
        @"|(?:set|change|turn)\s+(?:(?:the|my)\s+)?brightness\s+on\s+(?:(?:the|my)\s+)?(?:screen|display|monitor)\s+to\s+(?<pct>\d{1,3})(?:\s*percent)?" +
        @"|(?:(?:the|my)\s+)?brightness\s+on\s+(?:(?:the|my)\s+)?(?:screen|display|monitor)\s+to\s+(?<pct>\d{1,3})(?:\s*percent)?" +
        @"|set\s+(?:the\s+)?brightness\s+on\s+all\s+(?:monitors?|screens?|displays?)\s+to\s+(?<pct>\d{1,3})(?:\s*percent)?" +
        @"|set\s+all\s+(?:monitors?|screens?|displays?)\s+brightness\s+to\s+(?<pct>\d{1,3})(?:\s*percent)?" +
        @")" + BrightnessAllMonitorsSuffix + @"$",
        RegexOptions.Compiled);

    // Status: what's my [screen|display|monitor] brightness | what's the [screen|display|monitor] brightness |
    //         [the/my] screen|display|monitor brightness level|status | brightness level|status |
    //         how bright is [my|the] screen|display|monitor.
    private static readonly Regex BrightnessStatusRegex = new(
        @"^(?:" +
        @"what(?:\s+s|\s+is)\s+my\s+(?:(?:screen|display|monitor)\s+)?brightness" +
        @"|what(?:\s+s|\s+is)\s+the\s+(?:(?:screen|display|monitor)\s+)?brightness" +
        @"|(?:(?:the|my)\s+)?(?:screen|display|monitor)\s+brightness\s+(?:level|status)" +
        @"|brightness\s+(?:level|status)" +
        @"|how\s+bright\s+is\s+(?:(?:my|the)\s+)?(?:screen|display|monitor)" +
        @")$",
        RegexOptions.Compiled);

    // ---- keep awake ("Caffeine") — free, process-lifetime only; state lives in KeepAwakeService ----
    // ON: keep [me|my pc|the pc|my computer|the computer|this pc] awake | stay awake | prevent [the] sleep |
    //     keep [my|the] screen|display|monitor on | stop [the|my] pc|computer from sleeping.
    private static readonly Regex KeepAwakeOnRegex = new(
        @"^(?:" +
        @"keep\s+(?:me\s+|(?:(?:my|the|this)\s+)?(?:pc|computer)\s+)?awake" +
        @"|stay\s+awake" +
        @"|prevent\s+(?:(?:(?:the|my|this)\s+)?(?:pc|computer)\s+)?sleep(?:ing)?" +
        @"|prevent\s+(?:(?:the|my|this)\s+)?(?:pc|computer)\s+from\s+sleeping" +
        @"|keep\s+(?:(?:my|the|this)\s+)?(?:screen|display|monitor)\s+on" +
        @"|stop\s+(?:(?:the|my|this)\s+)?(?:pc|computer)\s+from\s+sleeping" +
        @")$",
        RegexOptions.Compiled);

    // OFF: stop keeping [me|the pc|my computer] awake | stop keep awake | allow sleep | let [the|my] pc|computer sleep |
    //      disable/turn off keep awake | you can sleep now | allow the pc to sleep | stop keeping the screen on.
    private static readonly Regex KeepAwakeOffRegex = new(
        @"^(?:" +
        @"stop\s+keeping\s+(?:me\s+|(?:(?:the|my|this)\s+)?(?:pc|computer)\s+)?awake" +
        @"|stop\s+keeping\s+(?:(?:the|my)\s+)?(?:screen|display|monitor)\s+on" +
        @"|stop\s+keep\s+awake" +
        @"|stop\s+staying\s+awake" +
        @"|(?:disable|turn\s+off)\s+keep\s+awake" +
        @"|allow\s+sleep" +
        @"|allow\s+(?:(?:the|my|this)\s+)?(?:pc|computer)\s+to\s+sleep" +
        @"|let\s+(?:(?:the|my|this)\s+)?(?:pc|computer)\s+(?:go\s+to\s+)?sleep" +
        @"|you\s+(?:can|may)\s+(?:go\s+to\s+)?sleep\s+now" +
        @")$",
        RegexOptions.Compiled);

    // STATUS: are you / am i keeping [the] pc|computer awake | is keep awake on|enabled|active |
    //         keep awake status|state | what's the keep awake status.
    private static readonly Regex KeepAwakeStatusRegex = new(
        @"^(?:" +
        @"(?:are\s+you|am\s+i)\s+keeping\s+(?:(?:the|my|this)\s+)?(?:pc|computer)\s+awake" +
        @"|is\s+keep\s+awake\s+(?:on|enabled|active)" +
        @"|(?:what(?:\s+s|\s+is)\s+the\s+)?keep\s+awake\s+(?:status|state)" +
        @")$",
        RegexOptions.Compiled);

    // ---- 0.53: Wi-Fi / Bluetooth radio toggles + status (WinRT Radio; free) ----
    // VoiceCommandText.Normalize maps "Wi-Fi"/"WiFi" to "wi fi"/"wifi", so the word pattern allows an optional space.
    private const string WifiWord = @"wi\s?fi";
    private const string BluetoothWord = @"bluetooth";
    private const string RadioDeterminer = @"(?:(?:the|my|our)\s+)?";
    private const string RadioSuffix = @"(?:\s+radio)?";

    // STATUS: what's my Wi-Fi status | Wi-Fi status | is Wi-Fi on/enabled/off/disabled | what's my Wi-Fi.
    private static readonly Regex WifiStatusRegex = new(
        @"^(?:" +
        @"(?:what(?:s|\s+s|\s+is)|tell\s+me|show\s+me|show|check)\s+" + RadioDeterminer + WifiWord + RadioSuffix + @"\s+(?:status|state)" +
        @"|(?:my\s+|the\s+)?" + WifiWord + RadioSuffix + @"\s+(?:status|state)" +
        @"|is\s+" + RadioDeterminer + WifiWord + RadioSuffix + @"\s+(?:currently\s+)?(?:on|off|enabled|disabled|turned\s+on|turned\s+off)" +
        @"|what(?:s|\s+s|\s+is)\s+" + RadioDeterminer + WifiWord + RadioSuffix + @"(?:\s+(?:status|state))?" +
        @")$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex BluetoothStatusRegex = new(
        @"^(?:" +
        @"(?:what(?:s|\s+s|\s+is)|tell\s+me|show\s+me|show|check)\s+" + RadioDeterminer + BluetoothWord + RadioSuffix + @"\s+(?:status|state)" +
        @"|(?:my\s+|the\s+)?" + BluetoothWord + RadioSuffix + @"\s+(?:status|state)" +
        @"|is\s+" + RadioDeterminer + BluetoothWord + RadioSuffix + @"\s+(?:currently\s+)?(?:on|off|enabled|disabled|turned\s+on|turned\s+off)" +
        @"|what(?:s|\s+s|\s+is)\s+" + RadioDeterminer + BluetoothWord + RadioSuffix + @"(?:\s+(?:status|state))?" +
        @")$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // ON: turn/switch/put on [the|my] Wi-Fi [radio] | turn/switch ... Wi-Fi on/back on/on again |
    //     enable/start/activate Wi-Fi | Wi-Fi on.
    private static readonly Regex WifiOnRegex = new(
        @"^(?:" +
        @"(?:turn|switch|put|shut)\s+on\s+" + RadioDeterminer + WifiWord + RadioSuffix +
        @"|(?:turn|switch|put)\s+" + RadioDeterminer + WifiWord + RadioSuffix + @"\s+(?:back\s+)?on(?:\s+again)?" +
        @"|(?:enable|start|activate)\s+" + RadioDeterminer + WifiWord + RadioSuffix +
        @"|" + WifiWord + RadioSuffix + @"\s+(?:back\s+)?on(?:\s+again)?" +
        @")$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // OFF: turn/switch/shut off [the|my] Wi-Fi [radio] | turn/switch ... Wi-Fi off/back off |
    //      disable/stop/deactivate Wi-Fi | Wi-Fi off.
    private static readonly Regex WifiOffRegex = new(
        @"^(?:" +
        @"(?:turn|switch|put|shut)\s+off\s+" + RadioDeterminer + WifiWord + RadioSuffix +
        @"|(?:turn|switch|put)\s+" + RadioDeterminer + WifiWord + RadioSuffix + @"\s+(?:back\s+)?off" +
        @"|(?:disable|stop|deactivate)\s+" + RadioDeterminer + WifiWord + RadioSuffix +
        @"|" + WifiWord + RadioSuffix + @"\s+(?:back\s+)?off" +
        @")$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex BluetoothOnRegex = new(
        @"^(?:" +
        @"(?:turn|switch|put|shut)\s+on\s+" + RadioDeterminer + BluetoothWord + RadioSuffix +
        @"|(?:turn|switch|put)\s+" + RadioDeterminer + BluetoothWord + RadioSuffix + @"\s+(?:back\s+)?on(?:\s+again)?" +
        @"|(?:enable|start|activate)\s+" + RadioDeterminer + BluetoothWord + RadioSuffix +
        @"|" + BluetoothWord + RadioSuffix + @"\s+(?:back\s+)?on(?:\s+again)?" +
        @")$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex BluetoothOffRegex = new(
        @"^(?:" +
        @"(?:turn|switch|put|shut)\s+off\s+" + RadioDeterminer + BluetoothWord + RadioSuffix +
        @"|(?:turn|switch|put)\s+" + RadioDeterminer + BluetoothWord + RadioSuffix + @"\s+(?:back\s+)?off" +
        @"|(?:disable|stop|deactivate)\s+" + RadioDeterminer + BluetoothWord + RadioSuffix +
        @"|" + BluetoothWord + RadioSuffix + @"\s+(?:back\s+)?off" +
        @")$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // ---- 0.53: audio output device status / list / switch by friendly name (default render endpoint; free) ----
    private const string AudioWord = @"(?:audio|sound)";
    private const string AudioDeterminer = @"(?:(?:my|the|our|current|active|default)\s+)*";
    private const string AudioDeviceWord = @"(?:output(?:\s+device)?|device|playback\s+device)";

    // STATUS: what's my audio output [device] | what audio output is active | which audio device is default |
    //         what's the default playback device | audio output status | audio output.
    private static readonly Regex AudioOutputStatusRegex = new(
        @"^(?:" +
        @"what(?:s|\s+s|\s+is)\s+" + AudioDeterminer + AudioWord + @"\s+" + AudioDeviceWord + @"(?:\s+(?:status|state))?" +
        @"|what(?:s|\s+s|\s+is)\s+" + AudioDeterminer + @"playback\s+device(?:\s+(?:status|state))?" +
        @"|what(?:s|\s+s|\s+is)\s+" + AudioDeterminer + @"(?:output|playback)\s+device(?:\s+(?:status|state))?" +
        @"|(?:what|which)\s+" + AudioDeterminer + @"(?:output|playback)\s+device\s+(?:is\s+(?:currently\s+)?(?:active|default|selected|on|being\s+used|in\s+use)|am\s+i\s+using)" +
        @"|(?:what|which)\s+" + AudioDeterminer + AudioWord + @"\s+" + AudioDeviceWord + @"\s+(?:is\s+(?:currently\s+)?(?:active|default|selected|on|being\s+used|in\s+use)|am\s+i\s+(?:using|hearing))" +
        @"|(?:" + AudioDeterminer + AudioWord + @"\s+" + AudioDeviceWord + @")\s+(?:status|state)" +
        @"|audio\s+output" +
        @"|audio\s+output\s+device" +
        @"|playback\s+device\s+(?:status|state)" +
        @"|what\s+am\s+i\s+listening\s+(?:on|through)" +
        @")$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // LIST: list/show [the|my|available] audio outputs/devices | what audio outputs are available/connected/there |
    //       what audio outputs do i have | audio outputs / available audio devices.
    private static readonly Regex AudioOutputListRegex = new(
        @"^(?:" +
        @"(?:list|show(?:\s+me)?|display)\s+(?:(?:all|the|my|our|available)\s+)*" + AudioWord + @"\s+(?:outputs|output\s+devices|devices|playback\s+devices)" +
        @"|(?:list|show(?:\s+me)?|display)\s+(?:(?:all|the|my|our|available)\s+)*playback\s+devices" +
        @"|(?:what|which)\s+" + AudioWord + @"\s+(?:outputs|output\s+devices|devices|playback\s+devices)\s+(?:(?:are|is)\s+)?(?:available|connected|there|do\s+i\s+have|can\s+i\s+use)" +
        @"|(?:what|which)\s+playback\s+devices\s+(?:(?:are|is)\s+)?(?:available|connected|there|do\s+i\s+have|can\s+i\s+use)" +
        @"|(?:(?:available|all)\s+)?" + AudioWord + @"\s+(?:outputs|output\s+devices|playback\s+devices)" +
        @"|(?:(?:available|all)\s+)?playback\s+devices" +
        @"|available\s+audio\s+devices" +
        @")$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // SWITCH: switch/change/set/move/route/send [the|my|default] audio [output [device]] to <name> |
    //         switch/change/set the output/playback device to <name> | use <name> [for audio] [as output].
    // Never matches bare "switch to <app>" (the existing app-launch path keeps that phrase).
    private static readonly Regex AudioOutputSwitchRegex = new(
        @"^(?:" +
        @"(?:switch|change|set|move|route|send|redirect|put)\s+" + AudioDeterminer + AudioWord + @"(?:\s+(?:output|device))?(?:\s+device)?\s+to\s+(?<device>.+)" +
        @"|(?:switch|change|set|move|route|send|put)\s+" + AudioDeterminer + @"(?:output|playback)(?:\s+device)?\s+to\s+(?<device>.+)" +
        @"|use\s+(?<device>.+?)\s+(?:for\s+(?:audio|sound|playback)|as\s+(?:the\s+|my\s+)?(?:audio\s+|sound\s+)?(?:output|output\s+device|playback\s+device))" +
        @"|use\s+(?<device>.+)" +
        @"|(?:switch|change)\s+to\s+(?<device>(?=(?:the\s+|my\s+|our\s+|a\s+)?(?:headphones?|headset|earphones?|earbuds?|airpods?|speakers?|sound\s?bar|hdmi|tv|display\s+audio|bluetooth|usb\s+audio|realtek)\b).+)" +
        @")$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // ---- 0.53: Night light / Focus assist: no public toggle API, so these phrases open the real Settings page ----
    // (SystemCommandKind.OpenSettingsPage with ToggleIntent=true); they must never claim the feature was toggled.
    private static readonly Regex NightLightSettingsRegex = new(
        @"^(?:" +
        @"(?:turn|switch|put)\s+(?:(?:the|my)\s+)?night\s?light\s+(?:back\s+)?(?:on|off)" +
        @"|(?:turn|switch|put)\s+(?:on|off)\s+(?:(?:the|my)\s+)?night\s?light" +
        @"|(?:enable|disable|start|stop|activate|deactivate|toggle)\s+(?:(?:the|my)\s+)?night\s?light" +
        @"|night\s?light\s+(?:on|off)" +
        @"|is\s+(?:(?:the|my)\s+)?night\s?light\s+(?:on|off|enabled|disabled)" +
        @"|night\s?light" +
        @")$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private const string FocusAssistWord = @"(?:focus\s+assist|focus\s+mode|do\s+not\s+disturb|dnd|quiet\s+hours)";
    private static readonly Regex FocusAssistSettingsRegex = new(
        @"^(?:" +
        @"(?:turn|switch|put)\s+(?:(?:the|my)\s+)?" + FocusAssistWord + @"\s+(?:back\s+)?(?:on|off)" +
        @"|(?:turn|switch|put)\s+(?:on|off)\s+(?:(?:the|my)\s+)?" + FocusAssistWord +
        @"|(?:enable|disable|start|stop|activate|deactivate|toggle)\s+(?:(?:the|my)\s+)?" + FocusAssistWord +
        @"|" + FocusAssistWord + @"\s+(?:on|off)" +
        @"|is\s+(?:(?:the|my)\s+)?" + FocusAssistWord + @"\s+(?:on|off|enabled|disabled)" +
        @"|" + FocusAssistWord +
        @")$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex AllMonitorsRegex = new(@"\ball\s+(?:monitors?|screens?|displays?)\b", RegexOptions.Compiled);

    private static readonly HashSet<string> GenericMediaTargets = new(StringComparer.Ordinal)
    {
        "music", "the music", "my music", "some music",
        "something", "anything", "a song", "song", "songs", "some songs",
        "a track", "track", "tracks", "media", "the media", "sound",
    };

    /// <summary>True when a spoken media target is only a generic word ("music", "a song", "something"), not an app.</summary>
    public static bool IsGenericMediaTarget(string? target) =>
        target is not null && GenericMediaTargets.Contains(VoiceCommandText.Normalize(target));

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
        // 0.31 additional settings pages.
        AddPhrases(map, "defaultapps", "open default apps settings", "open default apps");
        AddPhrases(map, "camera", "open camera settings", "open camera");
        AddPhrases(map, "microphoneprivacy", "open microphone privacy settings", "open microphone privacy", "open microphone settings", "open mic privacy settings", "open mic settings", "open mic privacy");
        AddPhrases(map, "locationprivacy", "open location privacy settings", "open location privacy", "open location settings");
        AddPhrases(map, "vpn", "open vpn settings", "open vpn");
        AddPhrases(map, "proxy", "open proxy settings", "open proxy");
        AddPhrases(map, "advancednetwork", "open advanced network settings", "open advanced network", "open network advanced settings");
        AddPhrases(map, "recovery", "open recovery settings", "open recovery");
        AddPhrases(map, "optionalfeatures", "open optional features settings", "open optional features", "open windows optional features");
        AddPhrases(map, "multitasking", "open multitasking settings", "open multitasking");
        AddPhrases(map, "clipboard", "open clipboard settings", "open clipboard");
        AddPhrases(map, "developers", "open developer settings", "open developers settings", "open developer mode", "open developers");
        AddPhrases(map, "signinoptions", "open sign in options", "open sign in options settings", "open signin options", "open signin options settings", "open login options", "open sign in settings");
        AddPhrases(map, "accessibility", "open accessibility settings", "open accessibility");
        AddPhrases(map, "lockscreen", "open lock screen settings", "open lock screen");
        AddPhrases(map, "personalization", "open personalization settings", "open personalization");
        // 0.53: Night light / Focus assist only have Settings pages (no public toggle API), so "open ..." and the
        // honest toggle-intent shortcut both land on these fixed URIs.
        AddPhrases(map, "nightlight", "open night light settings", "open nightlight settings", "open the night light settings", "open night light", "open nightlight", "night light settings", "nightlight settings");
        AddPhrases(map, "focusassist", "open focus assist settings", "open focus assist", "open focus mode settings", "open focus mode", "open do not disturb settings", "open do not disturb", "open do not disturb mode", "open quiet hours", "open quiet hours settings", "open focus assist and do not disturb settings", "open focus assist do not disturb settings", "focus assist settings", "do not disturb settings");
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
        // 0.31 Windows tools: fixed whitelisted targets, opened via the existing OpenSystemFolder path/log.
        AddPhrases(map, "terminal", "open windows terminal", "open terminal", "open wt");
        AddPhrases(map, "powershell", "open powershell", "open power shell");
        AddPhrases(map, "cmd", "open command prompt", "open cmd", "open command line");
        AddPhrases(map, "notepad", "open notepad");
        AddPhrases(map, "calculator", "open calculator");
        AddPhrases(map, "paint", "open paint");
        AddPhrases(map, "taskscheduler", "open task scheduler");
        AddPhrases(map, "resourcemonitor", "open resource monitor");
        AddPhrases(map, "computermanagement", "open computer management");
        AddPhrases(map, "performancemonitor", "open performance monitor");
        AddPhrases(map, "systeminformation", "open system information");
        AddPhrases(map, "diskcleanup", "open disk cleanup");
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
        AddPhrases(map, "cpu", "what cpu do i have", "what processor do i have", "what's my cpu", "what is my processor", "what's my processor");
        AddPhrases(map, "cpuusage", "how much cpu is being used", "cpu usage", "what's my cpu usage", "what is my cpu usage");
        AddPhrases(map, "windowsversion", "what version of windows", "what windows version", "windows version", "what version of windows am i running");
        // "computer name" is reduced to "name" by the wake-word strip, so accept both the full and stripped forms.
        AddPhrases(map, "computername", "what's my computer name", "what is my computer name", "what's my pc name", "computer name", "what is my pc name", "name");
        AddPhrases(map, "screen", "what's my screen resolution", "screen resolution", "what is my display resolution", "what's my display resolution");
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
        if (VolumeStatus.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.VolumeStatus); return true; }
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

        // ---- per-app volume & mute (0.53; Core Audio sessions; free; global forms above win) ----
        if (TryParseAppAudio(text, out var appAudioCommand) && appAudioCommand is not null)
        {
            command = appAudioCommand;
            return true;
        }

        // ---- monitor brightness (DDC/CI; active monitor, optional "on all monitors") ----
        if (BrightnessUpRegex.IsMatch(text))
        {
            command = new SystemCommand(SystemCommandKind.BrightnessUp, AllMonitors: AllMonitorsRegex.IsMatch(text));
            return true;
        }
        if (BrightnessDownRegex.IsMatch(text))
        {
            command = new SystemCommand(SystemCommandKind.BrightnessDown, AllMonitors: AllMonitorsRegex.IsMatch(text));
            return true;
        }
        if (BrightnessStatusRegex.IsMatch(text))
        {
            command = new SystemCommand(SystemCommandKind.BrightnessStatus, AllMonitors: AllMonitorsRegex.IsMatch(text));
            return true;
        }
        var brightnessSet = BrightnessSetRegex.Match(text);
        if (brightnessSet.Success && int.TryParse(brightnessSet.Groups["pct"].Value, out var brightnessPercent))
        {
            command = new SystemCommand(SystemCommandKind.BrightnessSet, Math.Clamp(brightnessPercent, 0, 100), AllMonitors: AllMonitorsRegex.IsMatch(text));
            return true;
        }

        // ---- keep awake ("Caffeine"; free, process-lifetime only; state lives in KeepAwakeService) ----
        // STATUS is checked before OFF/ON so "is keep awake on" reports status instead of matching an ON phrase.
        if (KeepAwakeStatusRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.KeepAwakeStatus); return true; }
        if (KeepAwakeOffRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.KeepAwakeOff); return true; }
        if (KeepAwakeOnRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.KeepAwakeOn); return true; }

        // ---- 0.53: Wi-Fi / Bluetooth radio toggles + status (free; WinRT Radio API via the executor's seam) ----
        // STATUS is checked before OFF/ON so "is Wi-Fi on" reports the state instead of matching a toggle phrase.
        if (WifiStatusRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.WifiStatus); return true; }
        if (BluetoothStatusRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.BluetoothStatus); return true; }
        if (WifiOffRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.WifiOff); return true; }
        if (WifiOnRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.WifiOn); return true; }
        if (BluetoothOffRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.BluetoothOff); return true; }
        if (BluetoothOnRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.BluetoothOn); return true; }


        // ---- 0.53: Night light / Focus assist / Do not disturb: no public toggle API. Never pretend to toggle:
        // route every "turn on/off ..." phrase to the real Settings page with honest "opening settings" wording. ----
        if (NightLightSettingsRegex.IsMatch(text) && SystemCommandLocations.SettingsUri("nightlight") is { } nightLightUri)
        {
            command = new SystemCommand(SystemCommandKind.OpenSettingsPage, AppTarget: nightLightUri, Key: "nightlight", ToggleIntent: true);
            return true;
        }
        if (FocusAssistSettingsRegex.IsMatch(text) && SystemCommandLocations.SettingsUri("focusassist") is { } focusAssistUri)
        {
            command = new SystemCommand(SystemCommandKind.OpenSettingsPage, AppTarget: focusAssistUri, Key: "focusassist", ToggleIntent: true);
            return true;
        }

        // ---- power / recycle / hibernate ----
        if (CancelShutdown.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.CancelShutdown); return true; }
        if (Sleep.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Sleep); return true; }
        if (Hibernate.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Hibernate); return true; }
        if (EmptyRecycleBin.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.EmptyRecycleBin); return true; }
        var scheduledShutdown = ScheduledShutdownRegex.Match(text);
        if (scheduledShutdown.Success && TryConvertDelayToSeconds(scheduledShutdown.Groups[1].Value, scheduledShutdown.Groups[2].Value, out var shutdownSeconds))
        {
            command = new SystemCommand(SystemCommandKind.ShutdownScheduled, shutdownSeconds);
            return true;
        }
        var scheduledRestart = ScheduledRestartRegex.Match(text);
        if (scheduledRestart.Success && TryConvertDelayToSeconds(scheduledRestart.Groups[1].Value, scheduledRestart.Groups[2].Value, out var restartSeconds))
        {
            command = new SystemCommand(SystemCommandKind.RestartScheduled, restartSeconds);
            return true;
        }
        if (SignOut.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.SignOut); return true; }
        if (Restart.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Restart); return true; }
        if (Shutdown.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Shutdown); return true; }
        if (ScreenOffRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.ScreenOff); return true; }
        if (ScreenshotCancelRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.ScreenshotCancel); return true; }
        var scheduledScreenshot = ScreenshotScheduledRegex.Match(text);
        if (scheduledScreenshot.Success && TryConvertDelayToSeconds(scheduledScreenshot.Groups[1].Value, scheduledScreenshot.Groups[2].Value, out var screenshotSeconds))
        {
            command = new SystemCommand(SystemCommandKind.ScreenshotScheduled, screenshotSeconds);
            return true;
        }
        if (ScreenshotShareXRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.ScreenshotShareX); return true; }
        if (ScreenshotAllRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.ScreenshotAllMonitors); return true; }
        if (ScreenshotClipboardRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.ScreenshotClipboard); return true; }
        if (Screenshot.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Screenshot); return true; }

        // ---- 0.53 on-device screen reading (OCR; Pro-gated in VoiceAssistantService BEFORE any capture/dialog) ----
        if (ScreenReadCopyRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.ScreenReadCopy); return true; }
        if (ScreenReadRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.ScreenRead); return true; }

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

        if (CenterActiveRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.WindowCenter); return true; }
        var centerNamed = CenterNamedRegex.Match(text);
        if (centerNamed.Success)
        {
            var target = VoiceCommandText.CleanRequestedTarget(centerNamed.Groups[1].Value).Trim();
            if (target.Length > 0) { command = new SystemCommand(SystemCommandKind.WindowCenter, AppTarget: target); return true; }
        }
        // OFF phrases are checked before ON phrases: "always on top off <app>" must not parse as ON <app>.
        if (TopmostOffActiveRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.WindowTopmostOff); return true; }
        var topmostOffNamed = TopmostOffNamedRegex.Match(text);
        if (topmostOffNamed.Success)
        {
            var target = FirstMatchedGroup(topmostOffNamed, 4);
            if (target.Length > 0) { command = new SystemCommand(SystemCommandKind.WindowTopmostOff, AppTarget: target); return true; }
        }
        if (TopmostOnActiveRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.WindowTopmostOn); return true; }
        var topmostOnNamed = TopmostOnNamedRegex.Match(text);
        if (topmostOnNamed.Success)
        {
            var target = FirstMatchedGroup(topmostOnNamed, 3);
            if (target.Length > 0) { command = new SystemCommand(SystemCommandKind.WindowTopmostOn, AppTarget: target); return true; }
        }

        // ---- 0.53: default audio output: read-only status/list, then switch by friendly name (free) ----
        // Parsed after the screenshot/power/window commands so the generic "use <device>" form cannot shadow an
        // existing built-in (e.g. "use ShareX to take a screenshot" stays ScreenshotShareX).
        if (AudioOutputStatusRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.AudioOutputStatus); return true; }
        if (AudioOutputListRegex.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.AudioOutputList); return true; }
        var audioSwitch = AudioOutputSwitchRegex.Match(text);
        if (audioSwitch.Success)
        {
            var deviceTarget = VoiceCommandText.CleanRequestedTarget(audioSwitch.Groups["device"].Value).Trim();
            // Do not read a bare number/percent as a device name: "set the sound to 30" is not an output switch.
            var numericOnlyTarget = Regex.IsMatch(deviceTarget, @"^\d{1,3}\s*(?:%|percent)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (deviceTarget.Length > 0 && !numericOnlyTarget)
            {
                command = new SystemCommand(SystemCommandKind.AudioOutputSwitch, AppTarget: deviceTarget);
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
        var driveMatch = DriveInfoRegex.Match(text);
        if (driveMatch.Success)
        {
            var letter = driveMatch.Groups[1].Success ? driveMatch.Groups[1].Value : driveMatch.Groups[2].Value;
            command = new SystemCommand(SystemCommandKind.SystemInfo, Key: "drive", AppTarget: letter.ToUpperInvariant());
            return true;
        }
        return false;
    }

    private static string FirstMatchedGroup(Match match, int lastGroup)
    {
        for (var index = 1; index <= lastGroup && index < match.Groups.Count; index++)
        {
            if (match.Groups[index].Success)
            {
                var target = VoiceCommandText.CleanRequestedTarget(match.Groups[index].Value).Trim();
                if (target.Length > 0) return target;
            }
        }
        return string.Empty;
    }

    private static bool TryConvertDelayToSeconds(string countText, string unit, out int seconds)
    {
        seconds = 0;
        if (!long.TryParse(countText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var count)) return false;
        var normalizedUnit = unit.Trim().ToLowerInvariant();
        var multiplier = normalizedUnit.StartsWith("h", StringComparison.Ordinal) ? 3600L : normalizedUnit.StartsWith("m", StringComparison.Ordinal) ? 60L : 1L;
        var total = count * multiplier;
        seconds = total > int.MaxValue ? int.MaxValue : (int)Math.Max(0, total);
        return true;
    }

    // ----- 0.53: per-app volume & mute parsing helpers -----

    private static bool TryParseAppAudio(string text, out SystemCommand? command)
    {
        command = null;

        // mute / unmute: "mute Chrome", "mute Chrome's audio", "mute the audio for Chrome", "unmute all audio".
        if (AppAudioCommand(AppMuteAudioFor.Match(text), SystemCommandKind.AppMute) is { } muteFor) { command = muteFor; return true; }
        if (AppAudioCommand(AppMutePrefix.Match(text), SystemCommandKind.AppMute) is { } mutePrefix) { command = mutePrefix; return true; }
        if (AppAudioCommand(AppUnmuteAudioFor.Match(text), SystemCommandKind.AppUnmute) is { } unmuteFor) { command = unmuteFor; return true; }
        if (AppAudioCommand(AppUnmutePrefix.Match(text), SystemCommandKind.AppUnmute) is { } unmutePrefix) { command = unmutePrefix; return true; }

        // set: "set Spotify volume to 30%", "set Spotify to 30%", "set the volume for Spotify to 30", "Spotify volume 30".
        if (AppSetVolumeCommand(AppSetVolumeFor.Match(text)) is { } setFor) { command = setFor; return true; }
        if (AppSetVolumeCommand(AppSetVolumeApp.Match(text)) is { } setApp) { command = setApp; return true; }
        if (AppSetVolumeCommand(AppSetVolumeTo.Match(text)) is { } setTo) { command = setTo; return true; }
        if (AppSetVolumeCommand(AppSetVolumeBare.Match(text)) is { } setBare) { command = setBare; return true; }

        // status: "what's Chrome's volume?", "Chrome volume status", "how loud is Chrome?", "is Chrome muted?".
        if (AppAudioCommand(AppVolumeStatusWhat.Match(text), SystemCommandKind.AppVolumeStatus) is { } statusWhat) { command = statusWhat; return true; }
        if (AppAudioCommand(AppVolumeStatusOf.Match(text), SystemCommandKind.AppVolumeStatus) is { } statusOf) { command = statusOf; return true; }
        if (AppAudioCommand(AppVolumeStatusHowLoudFor.Match(text), SystemCommandKind.AppVolumeStatus) is { } statusLoudFor) { command = statusLoudFor; return true; }
        if (AppAudioCommand(AppVolumeStatusHowLoud.Match(text), SystemCommandKind.AppVolumeStatus) is { } statusLoud) { command = statusLoud; return true; }
        if (AppAudioCommand(AppVolumeStatusMutedOf.Match(text), SystemCommandKind.AppVolumeStatus) is { } statusMutedOf) { command = statusMutedOf; return true; }
        if (AppAudioCommand(AppVolumeStatusMuted.Match(text), SystemCommandKind.AppVolumeStatus) is { } statusMuted) { command = statusMuted; return true; }
        if (AppAudioCommand(AppVolumeStatusNamed.Match(text), SystemCommandKind.AppVolumeStatus) is { } statusNamed) { command = statusNamed; return true; }

        // per-app volume up/down: "Chrome volume up", "turn Chrome volume up", "lower Chrome's volume", "turn up Chrome".
        return TryParseAppAudioDirection(text, out command);
    }

    private static SystemCommand? AppAudioCommand(Match match, SystemCommandKind kind)
    {
        if (!match.Success) return null;
        if (!TryAppAudioTarget(match.Groups["app"].Value, out var target, out var allAudio)) return null;
        return new SystemCommand(kind, AppTarget: allAudio ? null : target, AllAudio: allAudio);
    }

    private static SystemCommand? AppSetVolumeCommand(Match match)
    {
        if (!match.Success) return null;
        if (!int.TryParse(match.Groups["pct"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var percent)) return null;
        if (!TryAppAudioTarget(match.Groups["app"].Value, out var target, out var allAudio)) return null;
        return new SystemCommand(SystemCommandKind.AppSetVolume, Math.Clamp(percent, 0, 100), AppTarget: allAudio ? null : target, AllAudio: allAudio);
    }

    private static bool TryParseAppAudioDirection(string text, out SystemCommand? command)
    {
        command = null;
        Match match;
        if ((match = AppVolumeUpPrefix.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeUp, out command);
        if ((match = AppVolumeDownPrefix.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeDown, out command);
        if ((match = AppVolumeUpVerbFor.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeUp, out command);
        if ((match = AppVolumeDownVerbFor.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeDown, out command);
        if ((match = AppVolumeUpTurnFor.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeUp, out command);
        if ((match = AppVolumeDownTurnFor.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeDown, out command);
        if ((match = AppVolumeUpFor.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeUp, out command);
        if ((match = AppVolumeDownFor.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeDown, out command);
        if ((match = AppVolumeUpTurnApp.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeUp, out command);
        if ((match = AppVolumeDownTurnApp.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeDown, out command);
        if ((match = AppVolumeUpNamed.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeUp, out command);
        if ((match = AppVolumeDownNamed.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeDown, out command);
        if ((match = AppVolumeUpTurn.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeUp, out command);
        if ((match = AppVolumeDownTurn.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeDown, out command);
        if ((match = AppVolumeUpVerbApp.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeUp, out command);
        if ((match = AppVolumeDownVerbApp.Match(text)).Success) return AppVolumeDirectionCommand(match, SystemCommandKind.AppVolumeDown, out command);
        return false;
    }

    private static bool AppVolumeDirectionCommand(Match match, SystemCommandKind kind, out SystemCommand? command)
    {
        command = null;
        if (!TryAppAudioTarget(match.Groups["app"].Value, out var target, out var allAudio)) return false;
        command = new SystemCommand(kind, AppTarget: allAudio ? null : target, AllAudio: allAudio);
        return true;
    }

    /// <summary>Cleans a captured app target, recognises the explicit all-audio fallback, and rejects phrases that belong to other built-ins.</summary>
    private static bool TryAppAudioTarget(string? raw, out string target, out bool allAudio)
    {
        target = AppAudioTargets.Clean(raw);
        allAudio = false;
        if (target.Length == 0) return false;
        if (AppAudioTargets.IsAll(target)) { allAudio = true; return true; }
        if (IsReservedAppAudioTarget(target)) return false;
        return true;
    }

    /// <summary>
    /// Targets that must keep their existing handler: any brightness phrase (0.31/0.50 DDC/CI commands), concise timer
    /// phrases ("set timer to 30", handled earlier by the timer parser in the voice pipeline), and bare volume/audio
    /// vocabulary with no app name (the global volume forms above, or phrases that stay unmatched exactly as before).
    /// </summary>
    private static bool IsReservedAppAudioTarget(string target)
    {
        if (target.Contains("brightness", StringComparison.Ordinal)) return true;
        if (target == "timer" || target.EndsWith(" timer", StringComparison.Ordinal)) return true;
        // A verb at the start belongs to the set/change/turn patterns (a malformed "set the sound to 30" must not be
        // re-read as an app called "set the"); only the verb-less "Spotify volume 30" form may start with an app name.
        if (target.StartsWith("set ", StringComparison.Ordinal) || target.StartsWith("change ", StringComparison.Ordinal) ||
            target.StartsWith("turn ", StringComparison.Ordinal) || target.StartsWith("put ", StringComparison.Ordinal) ||
            target.StartsWith("adjust ", StringComparison.Ordinal) || target.StartsWith("make ", StringComparison.Ordinal)) return true;
        var words = target.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return true;
        return words.All(word => word is "volume" or "sound" or "audio" or "brightness" or "level" or "output" or
            "it" or "this" or "that" or "them" or "these" or "those" or "all" or "everything" or
            "screen" or "display" or "monitor" or "off" or "on" or "pc" or "computer" or "laptop" or
            "the" or "my" or "a" or "an");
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
