using System.Net;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.55: clickable Live overview tiles + private IPv4/IPv6 preview. Covers the pure jump/address helpers, tile
/// activation paths (mouse click message, BM_CLICK, Enter/Space), CardPanel highlight state, snapshot compatibility
/// and the read-only Network addresses dialog contents/copy/empty states on an STA thread.
/// </summary>
public class SystemOverview055Tests
{
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private static readonly DateTimeOffset At = new(2026, 12, 27, 13, 45, 20, TimeSpan.FromHours(13));

    private static SystemPageSnapshot Snapshot(IReadOnlyList<string>? ipv6 = null, IReadOnlyList<string>? ipv4 = null) =>
        new(
            CapturedAtLocal: At,
            Uptime: TimeSpan.FromHours(5) + TimeSpan.FromMinutes(12),
            MemoryUsedBytes: 14L * 1024 * 1024 * 1024,
            MemoryTotalBytes: 32L * 1024 * 1024 * 1024,
            DriveName: "C:",
            DriveReady: true,
            DriveFreeBytes: 100L * 1024 * 1024 * 1024,
            DriveTotalBytes: 500L * 1024 * 1024 * 1024,
            IPv4Addresses: ipv4 ?? new[] { "192.168.0.37" },
            BatteryPresent: false,
            BatteryPercent: null,
            BatteryOnAc: true,
            ComputerName: "STUDIO-PC",
            OperatingSystem: "Microsoft Windows 10.0.26100",
            Architecture: "X64",
            RuntimeVersion: ".NET 8.0.21",
            AppVersion: "0.55.0",
            MonitorCount: 1,
            PrimaryDisplay: "1920 × 1080",
            IPv6Addresses: ipv6);

    private static IEnumerable<Control> AllControls(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var nested in AllControls(child)) yield return nested;
        }
    }

    /// <summary>Raises the real Click handler chain on an off-screen (never shown) button without a message loop.</summary>
    private static void RaiseClick(Control control)
    {
        var method = typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(method);
        method!.Invoke(control, new object[] { EventArgs.Empty });
    }

    private static ThemePalette Palette => ThemeCatalog.Resolve("Dark", systemPrefersDark: true);

    // ------------------------------------------------------------------ target selection / jump planning

    [Theory]
    [InlineData("CPU", "cpu", "CPU")]
    [InlineData("Memory", "memory", "Memory")]
    [InlineData("GPU", "gpu", "GPU")]
    [InlineData("Disk activity", "disk", "Disk")]
    [InlineData("Disk", "disk", "Disk")]
    [InlineData("  Memory  ", "memory", "Memory")]
    public void OverviewNav_MapsEveryTileCaptionToItsJumpSourceAndTarget(string caption, string source, string target)
    {
        Assert.Equal(source, SystemOverviewNav.SourceForCaption(caption));
        Assert.Equal(target, SystemOverviewNav.TargetForCaption(caption));
        Assert.Equal(target, SystemOverviewNav.TargetForSource(source));
        Assert.Equal(" Opens the " + target + " section.", SystemOverviewNav.DescribeAction(caption));
    }

    [Fact]
    public void OverviewNav_BrightnessTargetsQuickControls_AndUnknownCaptionsHaveNoTarget()
    {
        Assert.Equal("", SystemOverviewNav.SourceForCaption(""));
        Assert.Equal("", SystemOverviewNav.SourceForCaption(null));
        Assert.Equal("", SystemOverviewNav.SourceForCaption("Something else"));
        Assert.Equal("", SystemOverviewNav.TargetForCaption("Something else"));
        Assert.Equal("", SystemOverviewNav.DescribeAction("Something else"));
        Assert.Equal("Quick controls", SystemOverviewNav.TargetForSource("brightness"));
        Assert.Equal("", SystemOverviewNav.DescribeAction("brightness")); // only tile captions get the description suffix
    }

    [Fact]
    public void OverviewNav_JumpScrollTargetPutsTheCardNearTheTop_AndClampsToTheScrollableRange()
    {
        // Always bring the section near the top (10 px inset), even when it is already partly or fully visible.
        Assert.Equal(290, SystemOverviewNav.JumpScrollTarget(300, 5000, 700));
        Assert.Equal(0, SystemOverviewNav.JumpScrollTarget(5, 5000, 700));
        Assert.Equal(0, SystemOverviewNav.JumpScrollTarget(300, 500, 700)); // page shorter than the viewport
        Assert.Equal(4300, SystemOverviewNav.JumpScrollTarget(4800, 5000, 700)); // clamps at maxScroll
        Assert.Equal(10, SystemOverviewNav.SectionTopPadding);
    }

    [Fact]
    public void OverviewNav_JumpLogMatchesTheRequiredMetadataFormat()
    {
        Assert.Equal("SYSTEM_JUMP: source=cpu; target=CPU; from=0; to=540; page=System", SystemOverviewNav.BuildJumpLog("cpu", 0, 540));
        Assert.Equal("SYSTEM_JUMP: source=memory; target=Memory; from=120; to=980; page=System", SystemOverviewNav.BuildJumpLog("memory", 120, 980));
        Assert.Equal("SYSTEM_JUMP: source=gpu; target=GPU; from=980; to=980; page=System", SystemOverviewNav.BuildJumpLog("gpu", 980, 980));
        Assert.Equal("SYSTEM_JUMP: source=disk; target=Disk; from=980; to=1320; page=System", SystemOverviewNav.BuildJumpLog("disk", 980, 1320));
        Assert.Equal("SYSTEM_JUMP: source=brightness; target=Quick controls; from=1320; to=0; page=System", SystemOverviewNav.BuildJumpLog("brightness", 1320, 0));
        Assert.Equal("SYSTEM_JUMP_HIGHLIGHT: target=CPU; durationMs=1050", SystemOverviewNav.BuildHighlightLog("CPU", CardPanel.AccentHighlightDurationMs));
        Assert.DoesNotContain("192.168", SystemOverviewNav.BuildJumpLog("cpu", 0, 10));
    }

    // ------------------------------------------------------------------ clickable SystemKpiTile

    [Fact]
    public void KpiTile_IsAKeyboardReachablePushButton_WithTheOldNameAndANewSectionActionDescription()
    {
        StaThreadRunner.Run(() =>
        {
            using var tile = new SystemKpiTile();
            tile.SetData("CPU", "16%", "8 logical processors", null, KpiTone.Normal);
            Assert.True(tile.TabStop);
            Assert.Equal(Cursors.Hand, tile.Cursor);
            Assert.Equal(AccessibleRole.PushButton, tile.AccessibleRole);
            Assert.Equal("CPU 16%, Normal, 8 logical processors", tile.AccessibleName);
            Assert.Equal("CPU: 16%, 8 logical processors (Normal). Opens the CPU section.", tile.AccessibleDescription);
            Assert.Equal("cpu", tile.JumpSource);
            // The accessibility object exposes the same name/role/default action to assistive technology.
            Assert.Equal("CPU 16%, Normal, 8 logical processors", tile.AccessibilityObject.Name);
            Assert.Equal(AccessibleRole.PushButton, tile.AccessibilityObject.Role);
        });
    }

    [Theory]
    [InlineData("CPU", "CPU", "cpu")]
    [InlineData("Memory", "Memory", "memory")]
    [InlineData("GPU", "GPU", "gpu")]
    [InlineData("Disk activity", "Disk", "disk")]
    public void KpiTile_EveryCaptionAnnouncesTheSectionItOpens(string caption, string target, string source)
    {
        StaThreadRunner.Run(() =>
        {
            using var tile = new SystemKpiTile();
            tile.SetData(caption, "7%", "detail", null, KpiTone.Normal);
            Assert.Contains("Opens the " + target + " section.", tile.AccessibleDescription);
            Assert.Equal(source, tile.JumpSource);
        });
    }

    [Fact]
    public void KpiTile_MouseClickPath_AndBmClick_AndActivateForTest_RaiseActivated()
    {
        StaThreadRunner.Run(() =>
        {
            using var tile = new SystemKpiTile();
            tile.SetData("Memory", "67%", "21.4 GB used of 32 GB", null, KpiTone.Warning);
            var count = 0;
            tile.Activated += (_, _) => count++;
            // The mouse click path ends in OnClick (ClickForTest drives exactly that; the real off-screen window
            // mouse click is exercised end-to-end by tests/ui/harnesses/system_overview_055_run.ps1).
            tile.ClickForTest();
            Assert.Equal(1, count);
            // BM_CLICK (0x00F5) is what assistive-tech / harness Button-role invokes arrive as.
            _ = tile.Handle; // real window handle, no window shown
            SendMessage(tile.Handle, 0x00F5, IntPtr.Zero, IntPtr.Zero);
            Assert.Equal(2, count);
            tile.ActivateForTest();
            Assert.Equal(3, count);
            // A disabled tile never fires.
            tile.Enabled = false;
            tile.ActivateForTest();
            SendMessage(tile.Handle, 0x00F5, IntPtr.Zero, IntPtr.Zero);
            Assert.Equal(3, count);
        });
    }

    [Fact]
    public void KpiTile_KeyboardEnterAndSpace_RaiseActivated_AndAreInputKeys()
    {
        StaThreadRunner.Run(() =>
        {
            using var tile = new SystemKpiTile();
            tile.SetData("GPU", "12%", "GPU utilization", null, KpiTone.Normal);
            var count = 0;
            tile.Activated += (_, _) => count++;
            Assert.True(tile.IsInputKeyForTest(Keys.Enter));
            Assert.True(tile.IsInputKeyForTest(Keys.Space));
            Assert.False(tile.IsInputKeyForTest(Keys.A));
            Assert.False(tile.HandleKeyForTest(Keys.A));
            Assert.Equal(0, count);
            Assert.True(tile.HandleKeyForTest(Keys.Enter));
            Assert.Equal(1, count);
            Assert.True(tile.HandleKeyForTest(Keys.Space));
            Assert.Equal(2, count);
            // Real WM_KEYDOWN Enter on the control's window also reaches OnKeyDown and activates.
            _ = tile.Handle;
            SendMessage(tile.Handle, 0x0100, (IntPtr)0x0D, IntPtr.Zero);
            Assert.Equal(3, count);
            SendMessage(tile.Handle, 0x0100, (IntPtr)0x20, IntPtr.Zero);
            Assert.Equal(4, count);
        });
    }

    // ------------------------------------------------------------------ CardPanel accent highlight

    [Fact]
    public void CardPanel_HighlightIsShort_SharedAndResetsThePreviousCard()
    {
        StaThreadRunner.Run(() =>
        {
            Assert.InRange(CardPanel.AccentHighlightDurationMs, 900, 1200);
            using var first = new CardPanel();
            using var second = new CardPanel();
            Assert.False(first.IsAccentHighlightActive);
            first.HighlightAccent();
            Assert.True(first.IsAccentHighlightActive);
            Assert.False(second.IsAccentHighlightActive);
            // Only one card is highlighted at a time: highlighting the next target clears the previous one.
            second.HighlightAccent();
            Assert.False(first.IsAccentHighlightActive);
            Assert.True(second.IsAccentHighlightActive);
            second.ClearAccentHighlight();
            Assert.False(second.IsAccentHighlightActive);
            Assert.False(first.IsAccentHighlightActive);
            second.ClearAccentHighlight(); // idempotent
            Assert.False(second.IsAccentHighlightActive);
        });
    }

    [Fact]
    public void CardPanel_HighlightOpacityHoldsThenSmoothlyFadesToZero()
    {
        const double duration = 1050;
        Assert.Equal(1, CardPanel.AccentHighlightOpacity(0, duration), 6);
        Assert.Equal(1, CardPanel.AccentHighlightOpacity(200, duration), 6);
        Assert.Equal(1, CardPanel.AccentHighlightOpacity(duration * 0.35, duration), 6);
        Assert.Equal(0.5, CardPanel.AccentHighlightOpacity(duration * 0.675, duration), 6);
        Assert.Equal(0, CardPanel.AccentHighlightOpacity(duration, duration), 6);
        Assert.Equal(0, CardPanel.AccentHighlightOpacity(duration + 50, duration), 6);
        Assert.Equal(0, CardPanel.AccentHighlightOpacity(10, 0), 6);
        // Monotonically non-increasing across the fade.
        var last = 1.0;
        for (var ms = 0.0; ms <= duration; ms += 37.5)
        {
            var value = CardPanel.AccentHighlightOpacity(ms, duration);
            Assert.InRange(value, 0, 1);
            Assert.True(value <= last + 1e-9, "opacity rose at " + ms);
            last = value;
        }
    }

    // ------------------------------------------------------------------ snapshot compatibility / IPv6 collection helpers

    [Fact]
    public void Snapshot_IPv6AddressesIsATrailingOptionalDefaultingToNull()
    {
        var oldStyle = Snapshot();
        Assert.Null(oldStyle.IPv6Addresses);
        Assert.Equal(new[] { "192.168.0.37" }, oldStyle.IPv4Addresses);
        var withV6 = Snapshot(ipv6: new[] { "fe80::1%6", "2001:db8::9" });
        Assert.Equal(new[] { "fe80::1%6", "2001:db8::9" }, withV6.IPv6Addresses!);
        Assert.Equal(new[] { "192.168.0.37" }, withV6.IPv4Addresses);
    }

    [Theory]
    [InlineData("2001:4860:4860::8888", true)] // global unicast
    [InlineData("2606:4700:4700::1111", true)] // global unicast
    [InlineData("fd12:3456:789a::1", true)] // unique local (fc00::/7)
    [InlineData("fc00::1", true)]
    [InlineData("fe80::1", true)] // link-local
    [InlineData("fe80::1234:5678:9abc:def0%12", true)] // link-local with scope suffix
    [InlineData("::1", false)] // loopback
    [InlineData("::", false)] // unspecified
    [InlineData("ff02::1", false)] // multicast
    [InlineData("fec0::1", false)] // deprecated site-local is not global/ULA/link-local
    [InlineData("192.168.0.37", false)] // IPv4 is not an IPv6 candidate
    public void NetworkAddresses_IsUsableIPv6IncludesGlobalUlaAndLinkLocalOnly(string text, bool expected)
    {
        Assert.Equal(expected, NetworkAddresses.IsUsableIPv6(IPAddress.Parse(text)));
    }

    [Fact]
    public void NetworkAddresses_IsUsableIPv6RejectsNull() => Assert.False(NetworkAddresses.IsUsableIPv6(null));

    [Fact]
    public void NetworkAddresses_SelectIPv6_FiltersDedupesAndOrdinallySorts()
    {
        var raw = new[]
        {
            IPAddress.Parse("fe80::2"),
            IPAddress.Parse("fd00::2"),
            IPAddress.Parse("2001:db8::1"),
            IPAddress.Parse("fe80::2"), // duplicate
            IPAddress.Parse("::1"),
            IPAddress.Parse("ff02::1"),
            IPAddress.Parse("::"),
            IPAddress.Parse("192.168.0.37"),
            IPAddress.Parse("2001:db8::1"), // duplicate
        };
        var result = NetworkAddresses.SelectIPv6(raw);
        Assert.Equal(new[] { "2001:db8::1", "fd00::2", "fe80::2" }, result);
        Assert.Empty(NetworkAddresses.SelectIPv6(null));
        Assert.Empty(NetworkAddresses.SelectIPv6(Array.Empty<IPAddress>()));
    }

    [Theory]
    [InlineData("fe80::1", true)]
    [InlineData("FE80::1", true)]
    [InlineData("fe80::1234:5678:9abc:def0%12", true)]
    [InlineData("fd00::1", false)]
    [InlineData("2001:db8::1", false)]
    [InlineData("192.168.0.37", false)]
    [InlineData("", false)]
    [InlineData("not-an-address", false)]
    [InlineData(null, false)]
    public void NetworkAddresses_IsLinkLocalRecognisesFe80WithOrWithoutScope(string? address, bool expected)
    {
        Assert.Equal(expected, NetworkAddresses.IsLinkLocal(address));
    }

    [Fact]
    public void NetworkAddresses_CleanTrimsDropsBlankDedupesAndSorts()
    {
        Assert.Empty(NetworkAddresses.Clean(null));
        Assert.Empty(NetworkAddresses.Clean(new[] { "", "   " }));
        Assert.Equal(new[] { "10.0.0.5", "192.168.0.37" }, NetworkAddresses.Clean(new[] { " 192.168.0.37 ", "10.0.0.5", "192.168.0.37", "" }));
    }

    [Fact]
    public void NetworkAddresses_DisplayLineMarksOnlyLinkLocalRows()
    {
        Assert.Equal("fe80::1234%6 (link-local)", NetworkAddresses.DisplayLine("fe80::1234%6"));
        Assert.Equal("2001:db8::1", NetworkAddresses.DisplayLine("2001:db8::1"));
        Assert.Equal("192.168.0.37", NetworkAddresses.DisplayLine("192.168.0.37"));
        Assert.Equal("", NetworkAddresses.DisplayLine("  "));
    }

    [Fact]
    public void NetworkAddresses_BuildCopyAllTextListsBothFamiliesAndEmptyStates()
    {
        var text = NetworkAddresses.BuildCopyAllText(new[] { "192.168.0.37", "10.0.0.5" }, new[] { "fe80::1%6", "2001:db8::9" });
        var lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        Assert.Equal(
            new[] { "IPv4 addresses", "10.0.0.5", "192.168.0.37", "", "IPv6 addresses", "2001:db8::9", "fe80::1%6 (link-local)" },
            lines);
        var empty = NetworkAddresses.BuildCopyAllText(null, Array.Empty<string>());
        Assert.Contains("IPv4 addresses", empty);
        Assert.Contains("No active IPv4 address", empty);
        Assert.Contains("IPv6 addresses", empty);
        Assert.Contains("No active IPv6 address", empty);
    }

    [Fact]
    public void NetworkAddresses_PreviewLogsCarryCountsOnly()
    {
        Assert.Equal("IP_PREVIEW_OPENED: ipv4=2; ipv6=3", NetworkAddresses.BuildOpenedLog(2, 3));
        Assert.Equal("IP_PREVIEW_OPENED: ipv4=0; ipv6=0", NetworkAddresses.BuildOpenedLog(0, 0));
        Assert.Matches("^IP_PREVIEW_OPENED: ipv4=\\d+; ipv6=\\d+$", NetworkAddresses.BuildOpenedLog(1, 1));
        var log = NetworkAddresses.BuildOpenedLog(2, 3);
        Assert.DoesNotContain("192.168", log);
        Assert.DoesNotContain("fe80", log);
    }

    // ------------------------------------------------------------------ read-only Network addresses dialog

    [Fact]
    public void NetworkAddressesDialog_ShowsBothFamilies_MarksLinkLocal_AndCopyAllCopiesBothSections()
    {
        StaThreadRunner.Run(() =>
        {
            var copied = new List<string>();
            using var dialog = new NetworkAddressesDialog(
                Palette,
                new[] { "192.168.0.37", "10.0.0.5" },
                new[] { "2001:db8::9", "fe80::1%6" },
                text => { copied.Add(text); return true; });

            Assert.Equal(NetworkAddresses.WindowTitle, dialog.Text);
            Assert.Equal(NetworkAddresses.Heading, dialog.AccessibleName);
            Assert.Equal(NetworkAddresses.Subtitle, dialog.AccessibleDescription);
            Assert.Equal(FormBorderStyle.FixedDialog, dialog.FormBorderStyle);
            Assert.NotNull(dialog.CancelButton);
            Assert.NotNull(dialog.AcceptButton);

            var labels = AllControls(dialog).OfType<Label>().Select(l => l.Text).ToList();
            Assert.Contains("Network addresses", labels);
            Assert.Contains(NetworkAddresses.Subtitle, labels);
            Assert.Contains("Local addresses only — never logged or uploaded; nothing is sent.", labels);
            Assert.Contains("IPv4 addresses", labels);
            Assert.Contains("IPv6 addresses", labels);
            Assert.Contains("192.168.0.37", labels);
            Assert.Contains("10.0.0.5", labels);
            Assert.Contains("2001:db8::9", labels);
            Assert.Contains("fe80::1%6 (link-local)", labels);
            Assert.DoesNotContain("2001:db8::9 (link-local)", labels);
            Assert.DoesNotContain("No active IPv4 address", labels);
            Assert.DoesNotContain("No active IPv6 address", labels);
            Assert.Contains(NetworkAddresses.ReadyStatus, labels);

            var buttons = AllControls(dialog).OfType<ModernButton>().ToList();
            var copyAll = buttons.Single(b => b.Name == "NetworkAddressesCopyAll");
            var close = buttons.Single(b => b.Name == "NetworkAddressesClose");
            Assert.Equal("Copy all", copyAll.Text);
            Assert.Equal("Copy all", copyAll.AccessibleName);
            Assert.Equal("Close", close.Text);
            Assert.Equal("Close", close.AccessibleName);
            Assert.Same(copyAll, dialog.AcceptButton);
            Assert.Same(close, dialog.CancelButton);
            var rowCopies = buttons.Where(b => b.Name == "NetworkAddressCopyRow").ToList();
            Assert.Equal(4, rowCopies.Count);
            Assert.Contains(rowCopies, b => b.AccessibleName == "Copy IPv4 address 192.168.0.37");
            Assert.Contains(rowCopies, b => b.AccessibleName == "Copy IPv6 address fe80::1%6");

            RaiseClick(copyAll);
            Assert.True(dialog.CopiedAll);
            Assert.Single(copied);
            Assert.Equal(dialog.CopyAllText, copied[0]);
            Assert.Equal(NetworkAddresses.CopyAllStatus, dialog.StatusText);
            Assert.Contains("IPv4 addresses", copied[0]);
            Assert.Contains("IPv6 addresses", copied[0]);
            Assert.Contains("fe80::1%6 (link-local)", copied[0]);

            // Per-address Copy copies the bare address only (no link-local suffix) and reports which family it was.
            RaiseClick(rowCopies.Single(b => b.AccessibleName == "Copy IPv6 address fe80::1%6"));
            Assert.Equal(2, copied.Count);
            Assert.Equal("fe80::1%6", copied[1]);
            Assert.Equal("Copied IPv6 address.", dialog.StatusText);

            RaiseClick(close);
            Assert.True(dialog.IsDisposed || dialog.DialogResult == DialogResult.Cancel || !dialog.Visible);
        });
    }

    [Fact]
    public void NetworkAddressesDialog_EmptyStateShowsBothFamilyMessages_AndCopyAllStillWorks()
    {
        StaThreadRunner.Run(() =>
        {
            string? copiedText = null;
            using var dialog = new NetworkAddressesDialog(Palette, Array.Empty<string>(), null, text => { copiedText = text; return true; });
            var labels = AllControls(dialog).OfType<Label>().Select(l => l.Text).ToList();
            Assert.Contains("No active IPv4 address", labels);
            Assert.Contains("No active IPv6 address", labels);
            Assert.DoesNotContain("IPv4 address unavailable", labels);
            var copyAll = AllControls(dialog).OfType<ModernButton>().Single(b => b.Name == "NetworkAddressesCopyAll");
            RaiseClick(copyAll);
            Assert.NotNull(copiedText);
            Assert.Contains("No active IPv4 address", copiedText);
            Assert.Contains("No active IPv6 address", copiedText);
            Assert.Equal(NetworkAddresses.CopyAllStatus, dialog.StatusText);
        });
    }

    [Fact]
    public void NetworkAddressesDialog_FailedCopyShowsTheErrorStatus_AndDoesNotClaimCopied()
    {
        StaThreadRunner.Run(() =>
        {
            using var dialog = new NetworkAddressesDialog(Palette, new[] { "192.168.0.37" }, null, _ => false);
            dialog.CopyAll();
            Assert.False(dialog.CopiedAll);
            Assert.Equal(NetworkAddresses.CopyFailedStatus, dialog.StatusText);
            dialog.CopyOne("192.168.0.37", "IPv4");
            Assert.Equal(NetworkAddresses.CopyFailedStatus, dialog.StatusText);
        });
    }

    [Fact]
    public void NetworkAddressesDialog_CleansDuplicatesAndSortsTheDisplayedLists()
    {
        StaThreadRunner.Run(() =>
        {
            using var dialog = new NetworkAddressesDialog(Palette, new[] { "192.168.0.37", "10.0.0.5", "192.168.0.37", " " }, new[] { "fe80::2", "2001:db8::1", "fe80::2" });
            Assert.Equal(new[] { "10.0.0.5", "192.168.0.37" }, dialog.IPv4Addresses);
            Assert.Equal(new[] { "2001:db8::1", "fe80::2" }, dialog.IPv6Addresses);
        });
    }
}
