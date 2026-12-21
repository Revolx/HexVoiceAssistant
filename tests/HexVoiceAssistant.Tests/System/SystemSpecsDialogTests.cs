using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemSpecsDialogTests
{
    private const long MiB = 1024L * 1024L;
    private const long GiB = 1024L * MiB;
    private const long TiB = 1024L * GiB;

    private static SystemPageSnapshot Snap(
        IReadOnlyList<GpuSnapshot>? gpus = null,
        IReadOnlyList<DriveSnapshot>? drives = null,
        long memoryUsed = 0,
        long memoryTotal = 0,
        string motherboard = "",
        string bios = "",
        string cpuName = "",
        int cpuCores = 0,
        int cpuThreads = 0,
        int cpuBaseMhz = 0,
        int? cpuUsage = null,
        bool cpuAvailable = true,
        long driveTotal = 0,
        long driveFree = 0,
        bool driveReady = true,
        int monitorCount = 1,
        string primaryDisplay = "",
        DateTimeOffset? captured = null,
        string windowsEdition = "",
        string appVersion = "0.34.0")
    {
        return new SystemPageSnapshot(
            CapturedAtLocal: captured ?? new DateTimeOffset(2026, 12, 21, 19, 45, 20, TimeSpan.FromHours(13)),
            Uptime: TimeSpan.FromHours(5) + TimeSpan.FromMinutes(12),
            MemoryUsedBytes: memoryUsed,
            MemoryTotalBytes: memoryTotal,
            DriveName: "C:",
            DriveReady: driveReady,
            DriveFreeBytes: driveFree,
            DriveTotalBytes: driveTotal,
            IPv4Addresses: Array.Empty<string>(),
            BatteryPresent: false,
            BatteryPercent: null,
            BatteryOnAc: true,
            ComputerName: "STUDIO-PC",
            OperatingSystem: "Microsoft Windows 10.0.26100",
            Architecture: "X64",
            RuntimeVersion: ".NET 8.0.21",
            AppVersion: appVersion,
            MonitorCount: monitorCount,
            PrimaryDisplay: primaryDisplay,
            CpuUsagePercent: cpuUsage,
            CpuName: cpuName,
            CpuAvailable: cpuAvailable,
            Drives: drives,
            Gpus: gpus,
            Motherboard: motherboard,
            Bios: bios,
            WindowsEdition: windowsEdition,
            CpuCores: cpuCores,
            CpuThreads: cpuThreads,
            CpuBaseMhz: cpuBaseMhz);
    }

    private static SystemPageSnapshot Full() => Snap(
        gpus: new[]
        {
            new GpuSnapshot("NVIDIA GeForce RTX 3080 Ti", "32.0.16.1714", 12 * GiB),
            new GpuSnapshot("Intel(R) UHD Graphics 750", "32.0.101.7088", 0),
        },
        drives: new[]
        {
            new DriveSnapshot("C:", "Windows", "SSD", true, true, 42 * GiB, 500 * GiB),
            new DriveSnapshot("D:", "Data", "HDD", false, true, 2 * TiB, 4 * TiB),
            new DriveSnapshot("E:", "Backup", "USB", false, false, 10 * GiB, 20 * GiB),
        },
        memoryUsed: (long)(13.5 * GiB), memoryTotal: (long)(31.8 * GiB),
        motherboard: "Micro-Star International Co., Ltd. · MPG Z590 GAMING EDGE WIFI (MS-7D07)",
        bios: "1.A0 (07/10/2024)",
        cpuName: "AMD Ryzen 9 5900X 12-Core Processor", cpuCores: 12, cpuThreads: 24, cpuBaseMhz: 3700, cpuUsage: 4,
        monitorCount: 2, primaryDisplay: "2560 × 1440", windowsEdition: "Windows 11 Pro 24H2 · build 26100.2314");

    [Fact]
    public void FullSnapshot_IncludesEverySectionAndValue()
    {
        var text = SystemSpecsDialog.BuildPlainText(Full());
        foreach (var expected in new[]
        {
            "System specs", "This PC", "Processor", "Memory", "Graphics", "Storage", "Motherboard & BIOS", "Software & display",
            "Computer name: STUDIO-PC",
            "Windows: Windows 11 Pro 24H2 · build 26100.2314",
            "Operating system: Microsoft Windows 10.0.26100",
            "Architecture: X64",
            "Uptime: 5 hours, 12 minutes",
            "Processor: AMD Ryzen 9 5900X 12-Core Processor",
            "Cores & threads: 12 cores, 24 threads, 3.70 GHz base",
            "Current usage: 4%",
            "Installed: 31.8 GB",
            "In use: 13.5 GB (42%)",
            "GPU 1: NVIDIA GeForce RTX 3080 Ti",
            "GPU 1 driver: 32.0.16.1714",
            "GPU 1 VRAM: 12 GB",
            "GPU 2: Intel(R) UHD Graphics 750",
            "GPU 2 driver: 32.0.101.7088",
            "GPU 2 VRAM: Not reported",
            "Total VRAM: 12 GB",
            "Summary: 2 drives · 2 TB free of 4.5 TB total",
            "C: system · Windows · SSD · 42 GB free of 500 GB (92% used)",
            "D: Data · HDD · 2 TB free of 4 TB (50% used)",
            "E: Backup · USB · not ready",
            "Motherboard: Micro-Star International Co., Ltd. · MPG Z590 GAMING EDGE WIFI (MS-7D07)",
            "BIOS: 1.A0 (07/10/2024)",
            ".NET runtime: .NET 8.0.21",
            "App version: 0.34.0",
            "Display: 2560 × 1440 · 2 monitors",
            "Captured: Monday, 21 December 2026 at 7:45:20 PM",
            "Read-only snapshot; values are shown here only and are never written to the activity log.",
        })
        {
            Assert.Contains(expected, text);
        }
        Assert.DoesNotContain("unavailable", text);
    }

    [Fact]
    public void FullSnapshot_SectionOrder_IsStable()
    {
        var text = SystemSpecsDialog.BuildPlainText(Full());
        var titles = new[] { "This PC", "Processor", "Memory", "Graphics", "Storage", "Motherboard & BIOS", "Software & display" };
        var last = -1;
        foreach (var title in titles)
        {
            var at = text.IndexOf("\n" + title + "\n", StringComparison.Ordinal);
            Assert.True(at > last, title + " should appear after the previous section");
            last = at;
        }
        Assert.Equal(7, titles.Length);
    }

    [Fact]
    public void MinimalSnapshot_UsesReadableFallbacks_WithoutThrowing()
    {
        var minimal = Snap(monitorCount: 0, primaryDisplay: "", captured: new DateTimeOffset(1, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var text = SystemSpecsDialog.BuildPlainText(minimal);
        foreach (var expected in new[]
        {
            "System specs",
            "Computer name: STUDIO-PC",
            "Windows: Microsoft Windows 10.0.26100",
            "Operating system: Microsoft Windows 10.0.26100",
            "Architecture: X64",
            "Processor: CPU information unavailable",
            "Cores & threads: CPU details unavailable",
            "Installed: Memory information unavailable",
            "In use: Unavailable",
            "Adapter: GPU information unavailable",
            "Drives: No drives captured",
            "Motherboard: Motherboard information unavailable",
            "BIOS: BIOS information unavailable",
            ".NET runtime: .NET 8.0.21",
            "Display: Display information unavailable",
            "Captured: Unknown",
            "Read-only snapshot",
        })
        {
            Assert.Contains(expected, text);
        }
        Assert.DoesNotContain("GPU 1", text);
        Assert.DoesNotContain("Total VRAM", text);
        Assert.DoesNotContain("Unhandled", text);
    }

    [Fact]
    public void ZeroRam_IsUnavailableNotZeroBytes()
    {
        var text = SystemSpecsDialog.BuildPlainText(Snap(memoryUsed: 0, memoryTotal: 0));
        Assert.Contains("Installed: Memory information unavailable", text);
        Assert.Contains("In use: Unavailable", text);
        Assert.DoesNotContain("0 B", text);
    }

    [Fact]
    public void SingleGpuWithoutDedicatedMemory_OmitsTotalVram()
    {
        var text = SystemSpecsDialog.BuildPlainText(Snap(gpus: new[] { new GpuSnapshot("Intel(R) UHD Graphics 750", "32.0.101.7088", 0) }));
        Assert.Contains("GPU 1: Intel(R) UHD Graphics 750", text);
        Assert.Contains("GPU 1 driver: 32.0.101.7088", text);
        Assert.Contains("GPU 1 VRAM: Not reported", text);
        Assert.DoesNotContain("GPU 2", text);
        Assert.DoesNotContain("Total VRAM", text);
    }

    [Fact]
    public void MultipleGpusWithMissingDriverAndBlankName_AreStillReadable()
    {
        var text = SystemSpecsDialog.BuildPlainText(Snap(gpus: new[]
        {
            new GpuSnapshot("NVIDIA GeForce RTX 4080", "", 16 * GiB),
            new GpuSnapshot("  ", "", 0),
        }));
        Assert.Contains("GPU 1: NVIDIA GeForce RTX 4080", text);
        Assert.Contains("GPU 1 driver: Not reported", text);
        Assert.Contains("GPU 1 VRAM: 16 GB", text);
        Assert.Contains("GPU 2: Graphics adapter 2", text);
        Assert.Contains("GPU 2 driver: Not reported", text);
        Assert.Contains("GPU 2 VRAM: Not reported", text);
        Assert.Contains("Total VRAM: 16 GB", text);
    }

    [Fact]
    public void Drives_LegacySingleDriveFallback_WhenListMissing()
    {
        var text = SystemSpecsDialog.BuildPlainText(Snap(drives: null, driveTotal: 500 * GiB, driveFree: 42 * GiB));
        Assert.Contains("Summary: 1 drive · 42 GB free of 500 GB total", text);
        Assert.Contains("C: system · 42 GB free of 500 GB (92% used)", text);
    }

    [Fact]
    public void Drives_LegacySingleDriveNotReady_IsNotReportedAsReady()
    {
        var text = SystemSpecsDialog.BuildPlainText(Snap(drives: null, driveTotal: 500 * GiB, driveFree: 42 * GiB, driveReady: false));
        Assert.Contains("Summary: No ready drives captured", text);
        Assert.Contains("not ready", text);
    }

    [Fact]
    public void Drives_AllDrivesListed_EvenWhenMany()
    {
        var drives = Enumerable.Range(0, 12).Select(i => new DriveSnapshot(((char)('C' + i)) + ":", "Vol" + i, i % 2 == 0 ? "SSD" : "HDD", i == 0, true, (i + 1) * 10 * GiB, 100 * GiB)).ToList();
        var text = SystemSpecsDialog.BuildPlainText(Snap(drives: drives));
        Assert.Contains("Summary: 12 drives · 750 GB free of 1.2 TB total", text);
        foreach (var drive in drives)
        {
            Assert.Contains(drive.Name + "", text);
        }
        Assert.Equal(12, text.Split('\n').Count(line => line.Contains(" GB free of 100 GB")));
    }

    [Fact]
    public void LongValues_ArePreservedWithoutTruncation()
    {
        var longCpu = new string('X', 180) + " Processor";
        var longBoard = "Long Manufacturer Name · " + new string('B', 190);
        var text = SystemSpecsDialog.BuildPlainText(Snap(cpuName: longCpu, motherboard: longBoard, bios: "Very long BIOS " + new string('V', 120)));
        Assert.Contains("Processor: " + longCpu, text);
        Assert.Contains("Motherboard: " + longBoard, text);
        Assert.Contains("BIOS: Very long BIOS " + new string('V', 120), text);
    }

    [Fact]
    public void CurrentUsage_IsOmittedWhenCpuUsageUnknownAndClampedWhenPresent()
    {
        Assert.DoesNotContain("Current usage", SystemSpecsDialog.BuildPlainText(Snap(cpuUsage: null, cpuAvailable: true)));
        Assert.DoesNotContain("Current usage", SystemSpecsDialog.BuildPlainText(Snap(cpuUsage: 55, cpuAvailable: false)));
        Assert.Contains("Current usage: 100%", SystemSpecsDialog.BuildPlainText(Snap(cpuUsage: 170, cpuAvailable: true)));
    }

    [Fact]
    public void Captured_UsesInvariantDateAndTime()
    {
        var captured = new DateTimeOffset(2026, 1, 2, 0, 5, 9, TimeSpan.Zero);
        var text = SystemSpecsDialog.BuildPlainText(Snap(captured: captured));
        Assert.Contains("Captured: Friday, 2 January 2026 at 12:05:09 AM", text);
    }

    [Fact]
    public void WindowTitleAndAccessibleNames_AreStableForHarnesses()
    {
        Assert.Equal("System specs - Hex Voice Assistant", SystemSpecsDialog.WindowTitle);
        Assert.Equal("System specs", SystemSpecsDialog.TitleText);
        Assert.Equal("Close", SystemSpecsDialog.CloseAccessibleName);
        Assert.Equal("Copy details", SystemSpecsDialog.CopyAccessibleName);
        Assert.StartsWith("System specs - ", SystemSpecsDialog.WindowTitle);
    }

    [Fact]
    public void NullSnapshot_IsHandledGracefully()
    {
        var text = SystemSpecsDialog.BuildPlainText(null!);
        Assert.Contains("System specs", text);
        Assert.Contains("System information unavailable.", text);
    }
}
