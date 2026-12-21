using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemExtras031ParserTests
{
    private static SystemCommand Parse(string transcript)
    {
        Assert.True(SystemCommandParser.TryParse(transcript, out var command), "Expected a system command: " + transcript);
        return command!;
    }

    // ----- brightness -----

    [Theory]
    [InlineData("brightness up")]
    [InlineData("increase brightness")]
    [InlineData("turn up brightness")]
    [InlineData("turn brightness up")]
    [InlineData("brighter")]
    [InlineData("raise brightness")]
    public void BrightnessUpPhrases(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.BrightnessUp, command.Kind);
        Assert.False(command.AllMonitors);
    }

    [Theory]
    [InlineData("brightness down")]
    [InlineData("decrease brightness")]
    [InlineData("turn down brightness")]
    [InlineData("turn brightness down")]
    [InlineData("dimmer")]
    [InlineData("lower brightness")]
    public void BrightnessDownPhrases(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.BrightnessDown, command.Kind);
        Assert.False(command.AllMonitors);
    }

    [Theory]
    [InlineData("set brightness to 50%", 50)]
    [InlineData("set brightness to 50", 50)]
    [InlineData("brightness 50", 50)]
    [InlineData("brightness to 50 percent", 50)]
    [InlineData("set the brightness to 50%", 50)]
    [InlineData("set brightness to 0", 0)]
    [InlineData("brightness 100", 100)]
    [InlineData("set brightness to 150", 100)] // clamped
    [InlineData("brightness 999", 100)]        // clamped
    public void BrightnessSetPhrases_ParseAndClamp(string transcript, int expected)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.BrightnessSet, command.Kind);
        Assert.Equal(expected, command.Value);
        Assert.False(command.AllMonitors);
    }

    [Theory]
    [InlineData("what's my brightness")]
    [InlineData("what is my brightness")]
    [InlineData("what's the brightness")]
    [InlineData("brightness level")]
    [InlineData("brightness status")]
    [InlineData("how bright is my screen")]
    public void BrightnessStatusPhrases(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.BrightnessStatus, command.Kind);
        Assert.False(command.AllMonitors);
    }

    [Theory]
    [InlineData("brightness up on all monitors", SystemCommandKind.BrightnessUp, 0)]
    [InlineData("turn up brightness on all monitors", SystemCommandKind.BrightnessUp, 0)]
    [InlineData("increase brightness on all monitors", SystemCommandKind.BrightnessUp, 0)]
    [InlineData("brightness down on all monitors", SystemCommandKind.BrightnessDown, 0)]
    [InlineData("turn down brightness on all monitors", SystemCommandKind.BrightnessDown, 0)]
    [InlineData("brightness up on all screens", SystemCommandKind.BrightnessUp, 0)]
    [InlineData("set brightness on all monitors to 50%", SystemCommandKind.BrightnessSet, 50)]
    [InlineData("set all monitors brightness to 50%", SystemCommandKind.BrightnessSet, 50)]
    [InlineData("set brightness to 35% on all monitors", SystemCommandKind.BrightnessSet, 35)]
    [InlineData("brightness 40 on all monitors", SystemCommandKind.BrightnessSet, 40)]
    public void BrightnessAllMonitorsVariants(string transcript, SystemCommandKind kind, int value)
    {
        var command = Parse(transcript);
        Assert.Equal(kind, command.Kind);
        Assert.True(command.AllMonitors);
        if (kind == SystemCommandKind.BrightnessSet) Assert.Equal(value, command.Value);
    }

    [Theory]
    [InlineData("brightness")]
    [InlineData("set brightness")]
    [InlineData("brightness maybe")]
    [InlineData("brightness upp")]
    [InlineData("bright")]
    [InlineData("screen brightness mode")]
    public void UnrelatedBrightnessPhrases_AreNotIntercepted(string transcript) =>
        Assert.False(SystemCommandParser.TryParse(transcript, out _));

    [Theory]
    [InlineData("turn off the screen", SystemCommandKind.ScreenOff)]
    [InlineData("take a screenshot", SystemCommandKind.Screenshot)]
    [InlineData("screenshot in 5 seconds", SystemCommandKind.ScreenshotScheduled)]
    [InlineData("restart computer", SystemCommandKind.Restart)]
    [InlineData("shut down in 30 minutes", SystemCommandKind.ShutdownScheduled)]
    [InlineData("volume up", SystemCommandKind.VolumeUp)]
    [InlineData("center this window", SystemCommandKind.WindowCenter)]
    [InlineData("keep spotify on top", SystemCommandKind.WindowTopmostOn)]
    public void BrightnessDoesNotCollideWithOtherBuiltins(string transcript, SystemCommandKind kind) =>
        Assert.Equal(kind, Parse(transcript).Kind);

    // ----- new settings pages -----

    [Theory]
    [InlineData("open default apps settings", "defaultapps", "ms-settings:defaultapps")]
    [InlineData("open default apps", "defaultapps", "ms-settings:defaultapps")]
    [InlineData("open camera settings", "camera", "ms-settings:camera")]
    [InlineData("open camera", "camera", "ms-settings:camera")]
    [InlineData("open microphone privacy settings", "microphoneprivacy", "ms-settings:privacy-microphone")]
    [InlineData("open microphone settings", "microphoneprivacy", "ms-settings:privacy-microphone")]
    [InlineData("open mic privacy settings", "microphoneprivacy", "ms-settings:privacy-microphone")]
    [InlineData("open location privacy settings", "locationprivacy", "ms-settings:privacy-location")]
    [InlineData("open location settings", "locationprivacy", "ms-settings:privacy-location")]
    [InlineData("open VPN settings", "vpn", "ms-settings:network-vpn")]
    [InlineData("open vpn", "vpn", "ms-settings:network-vpn")]
    [InlineData("open proxy settings", "proxy", "ms-settings:network-proxy")]
    [InlineData("open proxy", "proxy", "ms-settings:network-proxy")]
    [InlineData("open advanced network settings", "advancednetwork", "ms-settings:network-advancedsettings")]
    [InlineData("open network advanced settings", "advancednetwork", "ms-settings:network-advancedsettings")]
    [InlineData("open recovery settings", "recovery", "ms-settings:recovery")]
    [InlineData("open recovery", "recovery", "ms-settings:recovery")]
    [InlineData("open optional features", "optionalfeatures", "ms-settings:optionalfeatures")]
    [InlineData("open optional features settings", "optionalfeatures", "ms-settings:optionalfeatures")]
    [InlineData("open multitasking settings", "multitasking", "ms-settings:multitasking")]
    [InlineData("open multitasking", "multitasking", "ms-settings:multitasking")]
    [InlineData("open clipboard settings", "clipboard", "ms-settings:clipboard")]
    [InlineData("open clipboard", "clipboard", "ms-settings:clipboard")]
    [InlineData("open developer settings", "developers", "ms-settings:developers")]
    [InlineData("open developers settings", "developers", "ms-settings:developers")]
    [InlineData("open developer mode", "developers", "ms-settings:developers")]
    [InlineData("open sign in options", "signinoptions", "ms-settings:signinoptions")]
    [InlineData("open sign-in options", "signinoptions", "ms-settings:signinoptions")]
    [InlineData("open signin options", "signinoptions", "ms-settings:signinoptions")]
    [InlineData("open login options", "signinoptions", "ms-settings:signinoptions")]
    [InlineData("open accessibility settings", "accessibility", "ms-settings:accessibility")]
    [InlineData("open accessibility", "accessibility", "ms-settings:accessibility")]
    [InlineData("open lock screen settings", "lockscreen", "ms-settings:lockscreen")]
    [InlineData("open lock screen", "lockscreen", "ms-settings:lockscreen")]
    [InlineData("open personalization settings", "personalization", "ms-settings:personalization")]
    [InlineData("open personalization", "personalization", "ms-settings:personalization")]
    public void NewSettingsPages_MapToWhitelistedUris(string transcript, string key, string uri)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.OpenSettingsPage, command.Kind);
        Assert.Equal(key, command.Key);
        Assert.Equal(uri, command.AppTarget);
        Assert.True(SystemCommandLocations.IsKnownSettingsKey(key));
        Assert.True(SystemCommandLocations.SettingsLabels.ContainsKey(key));
        Assert.StartsWith("ms-settings:", command.AppTarget);
    }

    [Fact]
    public void EverySettingsKey_HasUriLabelAndAtLeastOnePhrase()
    {
        foreach (var pair in SystemCommandLocations.SettingsUris)
        {
            Assert.True(SystemCommandLocations.SettingsLabels.ContainsKey(pair.Key), "missing label: " + pair.Key);
            Assert.StartsWith("ms-settings:", pair.Value);
            Assert.True(SystemCommandParser.TryParse("open " + SystemCommandLocations.SettingsLabels[pair.Key].ToLowerInvariant().Replace(" settings", " settings").Trim(), out _) ||
                        SystemCommandParser.TryParse("open " + pair.Key, out _), "no phrase for " + pair.Key);
        }
        // Existing settings pages/mappings are unchanged.
        Assert.Equal("ms-settings:bluetooth", SystemCommandLocations.SettingsUri("bluetooth"));
        Assert.Equal("ms-settings:display", SystemCommandLocations.SettingsUri("display"));
        Assert.Equal("ms-settings:privacy", SystemCommandLocations.SettingsUri("privacy"));
        Assert.Equal(SystemCommandKind.OpenSettingsPage, Parse("open Bluetooth settings").Kind);
        Assert.False(SystemCommandParser.TryParse("open settings", out _));
    }

    // ----- new Windows tools -----

    [Theory]
    [InlineData("open Windows Terminal", "terminal", "wt.exe")]
    [InlineData("open terminal", "terminal", "wt.exe")]
    [InlineData("open wt", "terminal", "wt.exe")]
    [InlineData("open PowerShell", "powershell", "powershell.exe")]
    [InlineData("open Command Prompt", "cmd", "cmd.exe")]
    [InlineData("open cmd", "cmd", "cmd.exe")]
    [InlineData("open command prompt", "cmd", "cmd.exe")]
    [InlineData("open Notepad", "notepad", "notepad.exe")]
    [InlineData("open notepad", "notepad", "notepad.exe")]
    [InlineData("open Calculator", "calculator", "calc.exe")]
    [InlineData("open Paint", "paint", "mspaint.exe")]
    [InlineData("open Task Scheduler", "taskscheduler", "taskschd.msc")]
    [InlineData("open Resource Monitor", "resourcemonitor", "resmon.exe")]
    [InlineData("open Computer Management", "computermanagement", "compmgmt.msc")]
    [InlineData("open Performance Monitor", "performancemonitor", "perfmon.exe")]
    [InlineData("open System Information", "systeminformation", "msinfo32.exe")]
    [InlineData("open Disk Cleanup", "diskcleanup", "cleanmgr.exe")]
    public void NewTools_MapToWhitelistedFolderKeysAndTargets(string transcript, string key, string expectedFile)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.OpenSystemFolder, command.Kind);
        Assert.Equal(key, command.Key);
        Assert.Null(command.AppTarget);
        Assert.True(SystemCommandLocations.FolderLabels.ContainsKey(key));
        var target = SystemCommandLocations.ResolveFolderTarget(key);
        Assert.False(string.IsNullOrWhiteSpace(target));
        Assert.EndsWith(expectedFile, target, StringComparison.OrdinalIgnoreCase);
        Assert.True(Path.IsPathFullyQualified(target!) || target == expectedFile);
    }

    [Fact]
    public void EveryTool_HasLabelAndResolvableTarget()
    {
        var toolKeys = new[] { "terminal", "powershell", "cmd", "notepad", "calculator", "paint", "taskscheduler", "resourcemonitor", "computermanagement", "performancemonitor", "systeminformation", "diskcleanup" };
        foreach (var key in toolKeys)
        {
            Assert.True(SystemCommandLocations.FolderLabels.ContainsKey(key), "missing label " + key);
            Assert.False(string.IsNullOrWhiteSpace(SystemCommandLocations.ResolveFolderTarget(key)), "missing target " + key);
        }
        // Existing folders/tools unchanged.
        Assert.Equal(SystemCommandKind.OpenSystemFolder, Parse("open documents").Kind);
        Assert.Equal("documents", Parse("open documents").Key);
        Assert.Equal("devicemanager", Parse("open device manager").Key);
        Assert.False(SystemCommandParser.TryParse("open task manager", out _));
        Assert.False(SystemCommandParser.TryParse("open haxxor", out _));
    }
}
