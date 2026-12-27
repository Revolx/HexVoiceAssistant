using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemCommandParser029Tests
{
    private static SystemCommand Parse(string transcript)
    {
        Assert.True(SystemCommandParser.TryParse(transcript, out var command), "Expected a system command: " + transcript);
        return command!;
    }

    // ----- window management: active window -----

    [Theory]
    [InlineData("maximize this window", SystemCommandKind.WindowMaximize)]
    [InlineData("maximize current window", SystemCommandKind.WindowMaximize)]
    [InlineData("maximize active window", SystemCommandKind.WindowMaximize)]
    [InlineData("maximise this window", SystemCommandKind.WindowMaximize)]
    [InlineData("full screen this window", SystemCommandKind.WindowMaximize)]
    [InlineData("fullscreen current window", SystemCommandKind.WindowMaximize)]
    [InlineData("maximize the window", SystemCommandKind.WindowMaximize)]
    [InlineData("maximize window", SystemCommandKind.WindowMaximize)]
    [InlineData("restore this window", SystemCommandKind.WindowRestore)]
    [InlineData("restore the window", SystemCommandKind.WindowRestore)]
    [InlineData("unmaximize this window", SystemCommandKind.WindowRestore)]
    [InlineData("unminimize current window", SystemCommandKind.WindowRestore)]
    [InlineData("snap this window left", SystemCommandKind.WindowSnapLeft)]
    [InlineData("snap this window to the left", SystemCommandKind.WindowSnapLeft)]
    [InlineData("snap current window right", SystemCommandKind.WindowSnapRight)]
    [InlineData("snap active window to the right", SystemCommandKind.WindowSnapRight)]
    [InlineData("snap left", SystemCommandKind.WindowSnapLeft)]
    [InlineData("snap right", SystemCommandKind.WindowSnapRight)]
    [InlineData("snap to the left", SystemCommandKind.WindowSnapLeft)]
    [InlineData("move this window to the next monitor", SystemCommandKind.WindowMoveNextMonitor)]
    [InlineData("move this window to the next screen", SystemCommandKind.WindowMoveNextMonitor)]
    [InlineData("move this window to the other screen", SystemCommandKind.WindowMoveNextMonitor)]
    [InlineData("move this window to the other monitor", SystemCommandKind.WindowMoveNextMonitor)]
    [InlineData("move this window to the previous monitor", SystemCommandKind.WindowMovePreviousMonitor)]
    [InlineData("move active window to the previous screen", SystemCommandKind.WindowMovePreviousMonitor)]
    public void ActiveWindowPhrases_HaveNoAppTarget(string transcript, SystemCommandKind kind)
    {
        var command = Parse(transcript);
        Assert.Equal(kind, command.Kind);
        Assert.Null(command.AppTarget);
    }

    [Theory]
    [InlineData("move this window to monitor 2", 2)]
    [InlineData("move this window to screen 3", 3)]
    [InlineData("move the window to monitor 1", 1)]
    [InlineData("move this window to monitor number 4", 4)]
    [InlineData("move this window to monitor 99", 99)] // validated at execution (message, no action)
    public void ActiveWindowMoveToMonitor_CarriesOneBasedNumber(string transcript, int monitor)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.WindowMoveMonitor, command.Kind);
        Assert.Equal(monitor, command.Value);
        Assert.Null(command.AppTarget);
    }

    // ----- window management: named app -----

    [Theory]
    [InlineData("maximize Spotify", SystemCommandKind.WindowMaximize, "spotify")]
    [InlineData("maximise Chrome", SystemCommandKind.WindowMaximize, "chrome")]
    [InlineData("full screen Notepad", SystemCommandKind.WindowMaximize, "notepad")]
    [InlineData("restore Spotify", SystemCommandKind.WindowRestore, "spotify")]
    [InlineData("unmaximize Chrome", SystemCommandKind.WindowRestore, "chrome")]
    [InlineData("unminimize Notepad", SystemCommandKind.WindowRestore, "notepad")]
    [InlineData("snap Spotify left", SystemCommandKind.WindowSnapLeft, "spotify")]
    [InlineData("snap Chrome to the right", SystemCommandKind.WindowSnapRight, "chrome")]
    [InlineData("snap Notepad to left", SystemCommandKind.WindowSnapLeft, "notepad")]
    [InlineData("move Spotify to the next monitor", SystemCommandKind.WindowMoveNextMonitor, "spotify")]
    [InlineData("move Chrome to the other screen", SystemCommandKind.WindowMoveNextMonitor, "chrome")]
    [InlineData("move Notepad to the previous monitor", SystemCommandKind.WindowMovePreviousMonitor, "notepad")]
    public void NamedWindowPhrases_CarryTarget(string transcript, SystemCommandKind kind, string target)
    {
        var command = Parse(transcript);
        Assert.Equal(kind, command.Kind);
        Assert.Equal(target, command.AppTarget);
    }

    [Theory]
    [InlineData("move Spotify to monitor 2", 2, "spotify")]
    [InlineData("move Chrome to screen 1", 1, "chrome")]
    public void NamedMoveToMonitor_CarriesTargetAndNumber(string transcript, int monitor, string target)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.WindowMoveMonitor, command.Kind);
        Assert.Equal(monitor, command.Value);
        Assert.Equal(target, command.AppTarget);
    }

    [Theory]
    [InlineData("minimize this window")]
    [InlineData("minimize all windows")]
    [InlineData("minimise everything")]
    [InlineData("minimize Spotify")]
    [InlineData("hide this window")]
    [InlineData("hide Discord")]
    [InlineData("restore all apps")]
    [InlineData("restore all the apps")]
    [InlineData("restore all windows")]
    [InlineData("restore all the windows")]
    [InlineData("restore everything")]
    [InlineData("restore all")]
    [InlineData("show desktop")]
    [InlineData("hide all windows")]
    [InlineData("close Spotify")]
    [InlineData("open Spotify")]
    [InlineData("lock computer")]
    [InlineData("move this window to the moon")]
    public void ExistingBuiltinsAndInvalidWindowPhrases_AreNotIntercepted(string transcript)
    {
        Assert.False(SystemCommandParser.TryParse(transcript, out _), "Should stay with the existing parser: " + transcript);
    }

    // ----- Windows settings pages -----

    [Theory]
    [InlineData("open Windows settings", "windows", "ms-settings:")]
    [InlineData("open Bluetooth settings", "bluetooth", "ms-settings:bluetooth")]
    [InlineData("open Wi-Fi settings", "wifi", "ms-settings:network-wifi")]
    [InlineData("open WiFi settings", "wifi", "ms-settings:network-wifi")]
    [InlineData("open network settings", "wifi", "ms-settings:network-wifi")]
    [InlineData("open display settings", "display", "ms-settings:display")]
    [InlineData("open sound settings", "sound", "ms-settings:sound")]
    [InlineData("open audio settings", "sound", "ms-settings:sound")]
    [InlineData("open Windows Update settings", "windowsupdate", "ms-settings:windowsupdate")]
    [InlineData("open startup apps settings", "startupapps", "ms-settings:startupapps")]
    [InlineData("open notification settings", "notifications", "ms-settings:notifications")]
    [InlineData("open notifications settings", "notifications", "ms-settings:notifications")]
    [InlineData("open power settings", "powersleep", "ms-settings:powersleep")]
    [InlineData("open power and sleep settings", "powersleep", "ms-settings:powersleep")]
    [InlineData("open storage settings", "storagesense", "ms-settings:storagesense")]
    [InlineData("open keyboard settings", "keyboard", "ms-settings:keyboard")]
    [InlineData("open mouse settings", "mousetouchpad", "ms-settings:mousetouchpad")]
    [InlineData("open installed apps", "appsfeatures", "ms-settings:appsfeatures")]
    [InlineData("open apps and features", "appsfeatures", "ms-settings:appsfeatures")]
    [InlineData("open date and time settings", "dateandtime", "ms-settings:dateandtime")]
    [InlineData("open language settings", "regionlanguage", "ms-settings:regionlanguage")]
    [InlineData("open taskbar settings", "taskbar", "ms-settings:taskbar")]
    [InlineData("open privacy settings", "privacy", "ms-settings:privacy")]
    [InlineData("open the display settings", "display", "ms-settings:display")]
    public void SettingsPagePhrases_MapToWhitelistedUris(string transcript, string key, string uri)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.OpenSettingsPage, command.Kind);
        Assert.Equal(key, command.Key);
        Assert.Equal(uri, command.AppTarget);
        Assert.StartsWith("ms-settings:", command.AppTarget);
        Assert.True(SystemCommandLocations.IsKnownSettingsKey(command.Key));
    }

    [Theory]
    [InlineData("open settings")]
    [InlineData("settings")]
    [InlineData("windows settings")]
    [InlineData("open downloads")]
    [InlineData("open file explorer")]
    [InlineData("open task manager")]
    [InlineData("open control panel extra")]
    [InlineData("open haxxor settings")]
    public void ExistingOpenSettingsAndUnrelatedPhrases_AreNotIntercepted(string transcript) =>
        Assert.False(SystemCommandParser.TryParse(transcript, out _));

    // ----- common folders / tools -----

    [Theory]
    [InlineData("open documents", "documents")]
    [InlineData("open pictures", "pictures")]
    [InlineData("open videos", "videos")]
    [InlineData("open movies", "videos")]
    [InlineData("open music", "music")]
    [InlineData("open desktop", "desktop")]
    [InlineData("open home folder", "home")]
    [InlineData("open user folder", "home")]
    [InlineData("open recycle bin", "recyclebin")]
    [InlineData("open the recycle bin", "recyclebin")]
    [InlineData("open control panel", "controlpanel")]
    [InlineData("open device manager", "devicemanager")]
    [InlineData("open services", "services")]
    [InlineData("open disk management", "diskmanagement")]
    [InlineData("open event viewer", "eventviewer")]
    public void CommonFolderAndToolPhrases_MapToFixedKeys(string transcript, string key)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.OpenSystemFolder, command.Kind);
        Assert.Equal(key, command.Key);
        Assert.True(SystemCommandLocations.FolderLabels.ContainsKey(key));
        Assert.False(string.IsNullOrWhiteSpace(SystemCommandLocations.ResolveFolderTarget(key)));
    }

    // ----- recycle bin + hibernate -----

    [Theory]
    [InlineData("empty recycle bin")]
    [InlineData("empty the recycle bin")]
    [InlineData("clear recycle bin")]
    [InlineData("clear the recycle bin")]
    public void EmptyRecycleBinPhrases(string transcript) => Assert.Equal(SystemCommandKind.EmptyRecycleBin, Parse(transcript).Kind);

    [Theory]
    [InlineData("hibernate")]
    [InlineData("hibernate this computer")]
    [InlineData("hibernate the pc")]
    [InlineData("hibernate computer")]
    public void HibernatePhrases(string transcript) => Assert.Equal(SystemCommandKind.Hibernate, Parse(transcript).Kind);

    // ----- read-only system info -----

    [Theory]
    [InlineData("what time is it", "time")]
    [InlineData("what's the time", "time")]
    [InlineData("tell me the time", "time")]
    [InlineData("what's the date", "date")]
    [InlineData("what is today's date", "date")]
    [InlineData("what day is it", "date")]
    [InlineData("how much disk space is left", "disk")]
    [InlineData("how much space is left", "disk")]
    [InlineData("free disk space", "disk")]
    [InlineData("disk space", "disk")]
    [InlineData("how much memory is free", "memory")]
    [InlineData("how much RAM is free", "memory")]
    [InlineData("memory usage", "memory")]
    [InlineData("RAM usage", "memory")]
    [InlineData("what's my IP address", "ip")]
    [InlineData("what is my IP", "ip")]
    [InlineData("my IP address", "ip")]
    [InlineData("how long has my PC been running", "uptime")]
    [InlineData("system uptime", "uptime")]
    [InlineData("uptime", "uptime")]
    [InlineData("battery level", "battery")]
    [InlineData("what's my battery", "battery")]
    [InlineData("how much battery", "battery")]
    [InlineData("system status", "status")]
    [InlineData("computer status", "status")]
    [InlineData("how is my PC doing", "status")]
    public void SystemInfoPhrases_MapToKinds(string transcript, string kind)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.SystemInfo, command.Kind);
        Assert.Equal(kind, command.Key);
    }

    [Theory]
    [InlineData("what's the weather")]
    [InlineData("what is the weather today")]
    [InlineData("what can I say")]
    [InlineData("tell me a joke")]
    [InlineData("how are you")]
    [InlineData("what's the weather tomorrow")]
    // 0.53: "what's on my screen" is now the on-device screen-reading (OCR) command; see ScreenReadParserTests.
    public void UnrelatedQuestions_AreNotSystemInfo(string transcript) =>
        Assert.False(SystemCommandParser.TryParse(transcript, out _));
}
