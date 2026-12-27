using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.43 Pro-gated built-in voice features. The full SystemCommandKind table pins exactly which kinds are gated,
/// which feature label each uses, and that every other built-in stays free. The end-to-end block (one upsell, no
/// dialog, no side effect, PRO_GATE log; Pro executes) is driven by tests/ui/harnesses/pro_gates_run.ps1.
/// </summary>
public class ProFeaturePolicyTests
{
    private const string Shot = "screenshots by voice";
    private const string Window = "window control by voice";
    private const string Brightness = "brightness control by voice";
    private const string Ocr = "screen reading (OCR)";

    /// <summary>Every declared SystemCommandKind, with its expected Pro label (null = stays free).</summary>
    public static IEnumerable<object?[]> AllKinds() => new (SystemCommandKind Kind, string? Label)[]
    {
        // Free: media, volume/mute, power, lock-adjacent OS actions, apps/folders/settings, readouts and timers.
        (SystemCommandKind.MediaPlayPause, null),
        (SystemCommandKind.MediaNext, null),
        (SystemCommandKind.MediaPrevious, null),
        (SystemCommandKind.MediaStop, null),
        (SystemCommandKind.MediaApp, null),
        (SystemCommandKind.VolumeUp, null),
        (SystemCommandKind.VolumeDown, null),
        (SystemCommandKind.Mute, null),
        (SystemCommandKind.Unmute, null),
        (SystemCommandKind.SetVolume, null),
        (SystemCommandKind.VolumeStatus, null),
        (SystemCommandKind.Sleep, null),
        (SystemCommandKind.SignOut, null),
        (SystemCommandKind.Restart, null),
        (SystemCommandKind.Shutdown, null),
        (SystemCommandKind.CancelShutdown, null),
        (SystemCommandKind.OpenSettingsPage, null),
        (SystemCommandKind.OpenSystemFolder, null),
        (SystemCommandKind.EmptyRecycleBin, null),
        (SystemCommandKind.Hibernate, null),
        (SystemCommandKind.SystemInfo, null),
        (SystemCommandKind.ScreenOff, null),
        (SystemCommandKind.ShutdownScheduled, null),
        (SystemCommandKind.RestartScheduled, null),
        // 0.50: Keep Awake ("Caffeine") voice commands stay free (not a Pro voice feature).
        (SystemCommandKind.KeepAwakeOn, null),
        (SystemCommandKind.KeepAwakeOff, null),
        (SystemCommandKind.KeepAwakeStatus, null),
        // 0.53: Wi-Fi / Bluetooth radio toggles + status, audio output status/list/switch, and per-app volume & mute
        // over Core Audio sessions stay free too (not Pro voice features).
        (SystemCommandKind.WifiOn, null),
        (SystemCommandKind.WifiOff, null),
        (SystemCommandKind.WifiStatus, null),
        (SystemCommandKind.BluetoothOn, null),
        (SystemCommandKind.BluetoothOff, null),
        (SystemCommandKind.BluetoothStatus, null),
        (SystemCommandKind.AudioOutputStatus, null),
        (SystemCommandKind.AudioOutputList, null),
        (SystemCommandKind.AudioOutputSwitch, null),
        (SystemCommandKind.AppVolumeUp, null),
        (SystemCommandKind.AppVolumeDown, null),
        (SystemCommandKind.AppMute, null),
        (SystemCommandKind.AppUnmute, null),
        (SystemCommandKind.AppSetVolume, null),
        (SystemCommandKind.AppVolumeStatus, null),        // Pro: screenshots by voice (6 kinds).
        (SystemCommandKind.Screenshot, Shot),
        (SystemCommandKind.ScreenshotScheduled, Shot),
        (SystemCommandKind.ScreenshotCancel, Shot),
        (SystemCommandKind.ScreenshotAllMonitors, Shot),
        (SystemCommandKind.ScreenshotClipboard, Shot),
        (SystemCommandKind.ScreenshotShareX, Shot),
        // Pro: window control by voice (10 kinds).
        (SystemCommandKind.WindowMaximize, Window),
        (SystemCommandKind.WindowRestore, Window),
        (SystemCommandKind.WindowSnapLeft, Window),
        (SystemCommandKind.WindowSnapRight, Window),
        (SystemCommandKind.WindowMoveNextMonitor, Window),
        (SystemCommandKind.WindowMovePreviousMonitor, Window),
        (SystemCommandKind.WindowMoveMonitor, Window),
        (SystemCommandKind.WindowCenter, Window),
        (SystemCommandKind.WindowTopmostOn, Window),
        (SystemCommandKind.WindowTopmostOff, Window),
        // Pro: brightness control by voice (4 kinds).
        (SystemCommandKind.BrightnessUp, Brightness),
        (SystemCommandKind.BrightnessDown, Brightness),
        (SystemCommandKind.BrightnessSet, Brightness),
        (SystemCommandKind.BrightnessStatus, Brightness),
        // Pro: screen reading (OCR) by voice (2 kinds).
        (SystemCommandKind.ScreenRead, Ocr),
        (SystemCommandKind.ScreenReadCopy, Ocr),
    }.Select(row => new object?[] { row.Kind, row.Label });

    [Theory]
    [MemberData(nameof(AllKinds))]
    public void EverySystemCommandKind_IsGatedExactlyWhenItIsAProVoiceFeature(SystemCommandKind kind, string? expectedLabel)
    {
        var gated = ProFeaturePolicy.TryGetProOnlyFeature(kind, out var label);
        Assert.Equal(expectedLabel is not null, gated);
        Assert.Equal(gated, ProFeaturePolicy.IsProOnly(kind));
        if (expectedLabel is not null) Assert.Equal(expectedLabel, label);
        else Assert.Equal(string.Empty, label);
    }

    [Fact]
    public void Table_CoversEveryDeclaredKindExactlyOnce_AndGatedSetIsSixScreenshotsTenWindowsFourBrightnessAndTwoScreenReads()
    {
        var declared = Enum.GetValues<SystemCommandKind>();
        var rows = AllKinds().Select(row => (SystemCommandKind)row[0]!).ToList();
        Assert.Equal(declared.Length, rows.Count);
        Assert.Equal(rows.Count, rows.Distinct().Count());
        Assert.Equal(declared.OrderBy(k => k).ToArray(), rows.OrderBy(k => k).ToArray());
        Assert.Equal(22, rows.Count(ProFeaturePolicy.IsProOnly));
        Assert.Equal(6, rows.Count(k => ProFeaturePolicy.TryGetProOnlyFeature(k, out var l) && l == Shot));
        Assert.Equal(10, rows.Count(k => ProFeaturePolicy.TryGetProOnlyFeature(k, out var l) && l == Window));
        Assert.Equal(4, rows.Count(k => ProFeaturePolicy.TryGetProOnlyFeature(k, out var l) && l == Brightness));
        Assert.Equal(2, rows.Count(k => ProFeaturePolicy.TryGetProOnlyFeature(k, out var l) && l == Ocr));
    }

    [Fact]
    public void FreeCoreCommands_AreNeverGated_MediaVolumePowerLockAppsReadoutsTimersCalculatorWeb()
    {
        // Explicit spot-check of the features users must keep on Free (the table above covers every kind).
        var mustStayFree = new[]
        {
            SystemCommandKind.MediaPlayPause, SystemCommandKind.MediaNext, SystemCommandKind.MediaPrevious,
            SystemCommandKind.MediaStop, SystemCommandKind.VolumeUp, SystemCommandKind.VolumeDown,
            SystemCommandKind.Mute, SystemCommandKind.Unmute, SystemCommandKind.SetVolume, SystemCommandKind.VolumeStatus,
            SystemCommandKind.Sleep, SystemCommandKind.SignOut, SystemCommandKind.Restart, SystemCommandKind.Shutdown,
            SystemCommandKind.CancelShutdown, SystemCommandKind.Hibernate, SystemCommandKind.ShutdownScheduled,
            SystemCommandKind.RestartScheduled, SystemCommandKind.ScreenOff, SystemCommandKind.EmptyRecycleBin,
            SystemCommandKind.SystemInfo, SystemCommandKind.OpenSettingsPage, SystemCommandKind.OpenSystemFolder,
            SystemCommandKind.KeepAwakeOn, SystemCommandKind.KeepAwakeOff, SystemCommandKind.KeepAwakeStatus,
            SystemCommandKind.WifiOn, SystemCommandKind.WifiOff, SystemCommandKind.WifiStatus,
            SystemCommandKind.BluetoothOn, SystemCommandKind.BluetoothOff, SystemCommandKind.BluetoothStatus,
            SystemCommandKind.AudioOutputStatus, SystemCommandKind.AudioOutputList, SystemCommandKind.AudioOutputSwitch,
            SystemCommandKind.AppVolumeUp, SystemCommandKind.AppVolumeDown, SystemCommandKind.AppMute,
            SystemCommandKind.AppUnmute, SystemCommandKind.AppSetVolume, SystemCommandKind.AppVolumeStatus,        };
        foreach (var kind in mustStayFree)
        {
            Assert.False(ProFeaturePolicy.TryGetProOnlyFeature(kind, out var label), kind.ToString());
            Assert.False(ProFeaturePolicy.IsProOnly(kind), kind.ToString());
            Assert.Equal(string.Empty, label);
        }
    }

    [Fact]
    public void FeatureLabels_AreTheExactPlainLanguageStrings()
    {
        Assert.Equal("screenshots by voice", ProFeaturePolicy.ScreenshotsFeatureLabel);
        Assert.Equal("window control by voice", ProFeaturePolicy.WindowControlFeatureLabel);
        Assert.Equal("brightness control by voice", ProFeaturePolicy.BrightnessFeatureLabel);
        Assert.Equal("app actions", ProFeaturePolicy.SmartActionsFeatureLabel);
        Assert.Equal("screen reading (OCR)", ProFeaturePolicy.ScreenReadFeatureLabel);
    }

    [Theory]
    [InlineData("screenshots by voice", "That's a Pro feature: screenshots by voice. Unlock Pro on the Pro page, or redeem a Pro code there.")]
    [InlineData("window control by voice", "That's a Pro feature: window control by voice. Unlock Pro on the Pro page, or redeem a Pro code there.")]
    [InlineData("brightness control by voice", "That's a Pro feature: brightness control by voice. Unlock Pro on the Pro page, or redeem a Pro code there.")]
    [InlineData("app actions", "That's a Pro feature: app actions. Unlock Pro on the Pro page, or redeem a Pro code there.")]
    [InlineData("screen reading (OCR)", "That's a Pro feature: screen reading (OCR). Unlock Pro on the Pro page, or redeem a Pro code there.")]
    public void GateMessage_IsOneClearProUpsell_WithTheRedeemHint(string label, string expected)
    {
        var message = ProFeaturePolicy.GateMessage(label);
        Assert.Equal(expected, message);
        Assert.Contains("Pro feature", message);
        Assert.Contains("redeem a Pro code", message);
        Assert.Equal("Unlock Pro on the Pro page, or redeem a Pro code there.", ProFeaturePolicy.ProPageHint);
    }

    [Fact]
    public void GateResult_IsShortHistoryWording_AndCarriesTheFeature()
    {
        Assert.Equal("Pro feature: screenshots by voice", ProFeaturePolicy.GateResult(ProFeaturePolicy.ScreenshotsFeatureLabel));
        Assert.Equal("Pro feature: window control by voice", ProFeaturePolicy.GateResult(ProFeaturePolicy.WindowControlFeatureLabel));
        Assert.Equal("Pro feature: brightness control by voice", ProFeaturePolicy.GateResult(ProFeaturePolicy.BrightnessFeatureLabel));
        Assert.Equal("Pro feature: app actions", ProFeaturePolicy.GateResult(ProFeaturePolicy.SmartActionsFeatureLabel));
        Assert.Equal("Pro feature: screen reading (OCR)", ProFeaturePolicy.GateResult(ProFeaturePolicy.ScreenReadFeatureLabel));
    }

    [Fact]
    public void SmartActionsUpsell_AndSettingsCardNote_AreExact_AndPointAtTheProPage()
    {
        Assert.Equal("That's a Pro feature: app actions. Unlock Pro on the Pro page, or redeem a Pro code there.", ProFeaturePolicy.SmartActionsGateMessage);
        Assert.Equal("App actions is a Pro feature. Unlock Pro or redeem a Pro code on the Pro page.", ProFeaturePolicy.SmartActionsCardNote);
        Assert.Contains("Pro feature", ProFeaturePolicy.SmartActionsCardNote);
        Assert.DoesNotContain("free", ProFeaturePolicy.SmartActionsCardNote, StringComparison.OrdinalIgnoreCase);
    }
}
