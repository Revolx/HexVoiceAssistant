using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemSpecsDriversTests
{
    private const long GiB = 1024L * 1024 * 1024;
    private const long TiB = 1024L * GiB;

    private static SystemPageSnapshot Snapshot(
        bool withDetails = true,
        bool withGpus = true,
        string motherboard = "Micro-Star International Co., Ltd. · MPG Z590 GAMING EDGE WIFI (MS-7D07)",
        string bios = "1.A0 (07/10/2024)",
        DateTimeOffset? captured = null,
        string windowsEdition = "Windows 11 Pro 24H2 · build 26100.2314")
    {
        var gpus = withGpus
            ? new[] { new GpuSnapshot("NVIDIA GeForce RTX 3080 Ti", "32.0.16.1714", 12 * GiB), new GpuSnapshot("Intel(R) UHD Graphics 750", "32.0.101.7088", 0) }
            : null;
        var drivers = withDetails && withGpus
            ? new[]
            {
                new GpuDriverSnapshot("NVIDIA GeForce RTX 3080 Ti", "32.0.16.1714", "9-17-2026", new DateTime(2026, 9, 17), "NVIDIA"),
                new GpuDriverSnapshot("Intel(R) UHD Graphics 750", "32.0.101.7088", "6-17-2026", new DateTime(2026, 6, 17), "Intel Corporation"),
            }
            : null;
        return new SystemPageSnapshot(
            CapturedAtLocal: captured ?? new DateTimeOffset(2026, 12, 22, 15, 30, 10, TimeSpan.FromHours(13)),
            Uptime: TimeSpan.FromHours(5) + TimeSpan.FromMinutes(12),
            MemoryUsedBytes: (long)(13.5 * GiB), MemoryTotalBytes: (long)(31.8 * GiB),
            DriveName: "C:", DriveReady: true, DriveFreeBytes: 42 * GiB, DriveTotalBytes: 500 * GiB,
            IPv4Addresses: Array.Empty<string>(), BatteryPresent: false, BatteryPercent: null, BatteryOnAc: true,
            ComputerName: "STUDIO-PC", OperatingSystem: "Microsoft Windows 10.0.26100", Architecture: "X64",
            RuntimeVersion: ".NET 8.0.21", AppVersion: "0.35.0", MonitorCount: 2, PrimaryDisplay: "2560 × 1440",
            CpuUsagePercent: 4, CpuName: "11th Gen Intel(R) Core(TM) i7-11700K @ 3.60GHz", CpuAvailable: true,
            Drives: new[]
            {
                new DriveSnapshot("C:", "Windows", "SSD", true, true, 42 * GiB, 500 * GiB),
                new DriveSnapshot("D:", "Data", "HDD", false, true, 2 * TiB, 4 * TiB),
            },
            Gpus: gpus,
            GpuDrivers: drivers,
            CpuMicrocode: withDetails ? new CpuMicrocodeSnapshot(0x5E, 0x06) : null,
            Motherboard: motherboard, Bios: bios, WindowsEdition: windowsEdition,
            CpuCores: 8, CpuThreads: 16, CpuBaseMhz: 3600);
    }

    [Fact]
    public void PlainText_IncludesDriversAndBiosSection_WithAllValues()
    {
        var text = SystemSpecsDialog.BuildPlainText(Snapshot());
        foreach (var expected in new[]
        {
            "Drivers & BIOS",
            "GPU driver 1: NVIDIA GeForce RTX 3080 Ti · provider NVIDIA · version 32.0.16.1714 · released 17 September 2026",
            "GPU driver 2: Intel(R) UHD Graphics 750 · provider Intel Corporation · version 32.0.101.7088 · released 17 June 2026",
            "CPU microcode: 0x5E (94) · update status 0x06",
            "CPU / chipset drivers: CPU and chipset drivers come via Windows Update or your motherboard vendor; microcode updates arrive through BIOS or Windows updates.",
            "BIOS age: ~2.4 years old (released 10 July 2024)",
            "BIOS may be out of date (~2.4 years old)",
            "BIOS updates are manual and vendor-specific; Hex can't flash a BIOS or install drivers for you. No automatic BIOS update is attempted.",
            "1. Confirm your exact motherboard model: Micro-Star International Co., Ltd. · MPG Z590 GAMING EDGE WIFI (MS-7D07).",
            "2. Open the MSI support page: https://www.msi.com/support",
            "3. Download the latest BIOS for this model and read its release notes.",
            "4. Connect AC power (or use a UPS) and back up important files before updating.",
            "5. Follow the vendor's update instructions exactly (USB flash, BIOS menu or vendor tool). Don't power off during the update.",
            "NVIDIA driver page: https://www.nvidia.com/en-us/geforce/drivers/",
            "Intel driver page: https://www.intel.com/content/www/us/en/download-center/home.html",
            "MSI support page: https://www.msi.com/support",
            "Windows Update driver check",
            "Not checked yet.",
            "Windows Update is the nearest automatic route for driver updates.",
        })
        {
            Assert.Contains(expected, text);
        }
        Assert.DoesNotContain("unavailable", text);
        Assert.True(text.IndexOf("Drivers & BIOS", StringComparison.Ordinal) > text.IndexOf("Software & display", StringComparison.Ordinal));
    }

    [Fact]
    public void PlainText_AppendsDriverCheckResultWhenSupplied()
    {
        var updates = DriverUpdateService.Available(DriverUpdateService.SampleFakeItems);
        var text = SystemSpecsDialog.BuildPlainText(Snapshot(), updates);
        Assert.Contains("Windows Update offers 2 driver updates.", text);
        Assert.Contains("• NVIDIA - Display - 32.0.16.2000 — version 32.0.16.2000 · 12 November 2026 · Display · NVIDIA", text);
        Assert.Contains("• Intel Corporation - Display - 32.0.101.7600 — version 32.0.101.7600 · 3 December 2026 · Display · Intel Corporation", text);
        Assert.DoesNotContain("Not checked yet.", text);
        var empty = SystemSpecsDialog.BuildPlainText(Snapshot(), DriverUpdateService.Empty());
        Assert.Contains("No driver updates offered by Windows Update.", empty);
        var failed = SystemSpecsDialog.BuildPlainText(Snapshot(), DriverUpdateService.Failed("the Windows Update service is unavailable"));
        Assert.Contains("Couldn't check Windows Update: the Windows Update service is unavailable. Open Windows Update to check manually.", failed);
    }

    [Fact]
    public void PlainText_MissingHardwareDetails_UsesReadableFallbacks()
    {
        var text = SystemSpecsDialog.BuildPlainText(Snapshot(withDetails: false, withGpus: false, motherboard: "", bios: ""));
        Assert.Contains("GPU drivers: GPU driver information unavailable", text);
        Assert.Contains("CPU microcode: Not reported", text);
        Assert.Contains("BIOS age: release date not reported", text);
        Assert.Contains("BIOS release date not reported — check your motherboard vendor's support page for the latest BIOS.", text);
        Assert.DoesNotContain("BIOS may be out of date", text);
        Assert.Contains("1. Confirm your exact motherboard model (check the System page, the box or the manual).", text);
        Assert.Contains("2. Open the motherboard support page: " + SystemSpecsLinks.SearchPrefix, text);
        Assert.Contains("Search for motherboard support: " + SystemSpecsLinks.SearchPrefix, text);
        Assert.DoesNotContain("GPU driver 1", text);
        Assert.DoesNotContain("CPU microcode: 0x", text);
    }

    [Fact]
    public void PlainText_RecentBios_IsNotFlagged()
    {
        var text = SystemSpecsDialog.BuildPlainText(Snapshot(bios: "2.10 (03/01/2026)"));
        Assert.Contains("BIOS looks recent (~0.8 years old)", text);
        Assert.DoesNotContain("BIOS may be out of date", text);
    }

    [Fact]
    public void PlainText_BiosDateFormatFromSnapshot_HandlesUSOrder()
    {
        var text = SystemSpecsDialog.BuildPlainText(Snapshot(bios: "1.A0 (07/10/2024)"));
        Assert.Contains("BIOS age: ~2.4 years old (released 10 July 2024)", text);
        Assert.DoesNotContain("October", text);
    }

    [Fact]
    public void PlainText_RegistryDetailMissingButSnapshotGpuVersionPresent_StillShowsVersion()
    {
        var text = SystemSpecsDialog.BuildPlainText(Snapshot(withDetails: false));
        Assert.Contains("GPU driver 1: NVIDIA GeForce RTX 3080 Ti · version 32.0.16.1714 · release date not reported", text);
        Assert.Contains("GPU driver 2: Intel(R) UHD Graphics 750 · version 32.0.101.7088 · release date not reported", text);
        Assert.Contains("CPU microcode: Not reported", text);
        Assert.Contains("NVIDIA driver page: https://www.nvidia.com/en-us/geforce/drivers/", text);
    }

    [Fact]
    public void FormatRowCopyText_UsesLabelColonValue_AndDriveColon()
    {
        Assert.Equal("Computer name: STUDIO-PC", SystemSpecsDialog.FormatRowCopyText("Computer name", "STUDIO-PC"));
        Assert.Equal("GPU driver 1: NVIDIA GeForce RTX 3080 Ti · provider NVIDIA · version 32.0.16.1714 · released 17 September 2026", SystemSpecsDialog.FormatRowCopyText("GPU driver 1", "NVIDIA GeForce RTX 3080 Ti · provider NVIDIA · version 32.0.16.1714 · released 17 September 2026"));
        Assert.Equal("C: system · Windows · SSD · 42 GB free of 500 GB (92% used)", SystemSpecsDialog.FormatRowCopyText("C:", "system · Windows · SSD · 42 GB free of 500 GB (92% used)"));
        Assert.Equal("BIOS: 1.A0 (07/10/2024)", SystemSpecsDialog.FormatRowCopyText("BIOS", "1.A0 (07/10/2024)"));
        Assert.Equal("Windows Update: No driver updates offered by Windows Update.", SystemSpecsDialog.FormatRowCopyText("Windows Update", "No driver updates offered by Windows Update."));
        Assert.Equal("Trimmed label: value", SystemSpecsDialog.FormatRowCopyText("  Trimmed label ", " value "));
        Assert.Equal("value", SystemSpecsDialog.FormatRowCopyText("", "value"));
    }

    [Fact]
    public void CopiedStatusFor_TrimsDriveColon()
    {
        Assert.Equal("Copied: Computer name", SystemSpecsDialog.CopiedStatusFor("Computer name"));
        Assert.Equal("Copied: C", SystemSpecsDialog.CopiedStatusFor("C:"));
        Assert.Equal("Copied: Windows Update", SystemSpecsDialog.CopiedStatusFor("Windows Update"));
    }

    [Fact]
    public void NewAccessibleNamesAndHint_AreStableForHarnesses()
    {
        Assert.Equal("Copy BIOS steps", SystemSpecsDialog.CopyBiosStepsAccessibleName);
        Assert.Equal("Check for driver updates", SystemSpecsDialog.CheckDriversAccessibleName);
        Assert.Equal("Open Windows Update", SystemSpecsDialog.OpenWindowsUpdateAccessibleName);
        Assert.Equal("Specs scroll", SystemSpecsDialog.ScrollAccessibleName);
        Assert.Equal("Windows Update", SystemSpecsDialog.DriverUpdateRowLabel);
        Assert.Equal("Not checked yet.", SystemSpecsDialog.DriverNotCheckedText);
        Assert.Equal("Checking Windows Update…", SystemSpecsDialog.DriverCheckingText);
        Assert.Equal("Click to copy", SystemSpecsDialog.CopyHint);
    }

    [Fact]
    public void BiosWarning_AppearsForOlderBios_AndNotForRecentAtSnapshotDates()
    {
        var oldText = SystemSpecsDialog.BuildPlainText(Snapshot(captured: new DateTimeOffset(2026, 12, 21, 19, 45, 20, TimeSpan.FromHours(13))));
        Assert.Contains("BIOS may be out of date (~2.4 years old)", oldText);
        var recentText = SystemSpecsDialog.BuildPlainText(Snapshot(bios: "2.10 (01/15/2026)", captured: new DateTimeOffset(2026, 12, 21, 19, 45, 20, TimeSpan.FromHours(13))));
        Assert.DoesNotContain("BIOS may be out of date", recentText);
        Assert.Contains("BIOS looks recent", recentText);
    }
}
