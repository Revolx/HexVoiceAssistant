using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemHardwareDetailsTests
{
    private const long GiB = 1024L * 1024 * 1024;

    [Theory]
    [InlineData("9-17-2026", 2026, 9, 17)]
    [InlineData("6-17-2026", 2026, 6, 17)]
    [InlineData("09/17/2026", 2026, 9, 17)]
    [InlineData("2026-09-17", 2026, 9, 17)]
    public void ParseDriverDate_ReadsRegistryFormats(string raw, int y, int m, int d)
    {
        var date = SystemHardwareDetails.ParseDriverDate(raw);
        Assert.Equal(new DateTime(y, m, d), date);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a date")]
    public void ParseDriverDate_MissingOrInvalid_IsNull(string? raw)
    {
        Assert.Null(SystemHardwareDetails.ParseDriverDate(raw));
    }

    [Fact]
    public void FormatDriverDate_IsReadableInvariant()
    {
        Assert.Equal("released 17 September 2026", SystemHardwareDetails.FormatDriverDate(new DateTime(2026, 9, 17)));
        Assert.Equal("released 17 June 2026", SystemHardwareDetails.FormatDriverDate(new DateTime(2026, 6, 17)));
        Assert.Equal("release date not reported", SystemHardwareDetails.FormatDriverDate(null));
    }

    [Fact]
    public void FormatGpuDriverRow_ShowsNameProviderVersionAndDate()
    {
        var row = new ResolvedGpuDriver("NVIDIA GeForce RTX 3080 Ti", "32.0.16.1714", "NVIDIA", new DateTime(2026, 9, 17), SystemSpecsLinks.Nvidia);
        Assert.Equal("NVIDIA GeForce RTX 3080 Ti · provider NVIDIA · version 32.0.16.1714 · released 17 September 2026", SystemHardwareDetails.FormatGpuDriverRow(row));
        var sparse = new ResolvedGpuDriver("Some Adapter", "", "", null, null);
        Assert.Equal("Some Adapter · version not reported · release date not reported", SystemHardwareDetails.FormatGpuDriverRow(sparse));
    }

    [Fact]
    public void ResolveGpuDrivers_MatchesRegistryDetailByName_NotJustIndex()
    {
        var gpus = new[]
        {
            new GpuSnapshot("NVIDIA GeForce RTX 3080 Ti", "32.0.16.1714", 12 * GiB),
            new GpuSnapshot("Intel(R) UHD Graphics 750", "32.0.101.7088", 0),
        };
        var details = new[]
        {
            new GpuDriverSnapshot("Intel(R) UHD Graphics 750", "32.0.101.7088", "6-17-2026", new DateTime(2026, 6, 17), "Intel Corporation"),
            new GpuDriverSnapshot("NVIDIA GeForce RTX 3080 Ti", "32.0.16.1714", "9-17-2026", new DateTime(2026, 9, 17), "NVIDIA"),
        };
        var rows = SystemHardwareDetails.ResolveGpuDrivers(gpus, details);
        Assert.Equal(2, rows.Count);
        Assert.Equal("NVIDIA", rows[0].ProviderName);
        Assert.Equal(new DateTime(2026, 9, 17), rows[0].DriverDate);
        Assert.Equal("Intel Corporation", rows[1].ProviderName);
        Assert.Equal(new DateTime(2026, 6, 17), rows[1].DriverDate);
        Assert.Equal("nvidia", rows[0].Vendor?.Key);
        Assert.Equal("intel", rows[1].Vendor?.Key);
    }

    [Fact]
    public void ResolveGpuDrivers_NoRegistryDetail_FallsBackToSnapshotVersion_ProviderFromName()
    {
        var gpus = new[] { new GpuSnapshot("NVIDIA GeForce RTX 3080 Ti", "32.0.16.1714", 12 * GiB) };
        var rows = SystemHardwareDetails.ResolveGpuDrivers(gpus, null);
        var row = Assert.Single(rows);
        Assert.Equal("32.0.16.1714", row.DriverVersion);
        Assert.Equal(string.Empty, row.ProviderName);
        Assert.Null(row.DriverDate);
        Assert.Equal("nvidia", row.Vendor?.Key);
    }

    [Fact]
    public void ResolveGpuDrivers_DetailOnlyAndEmpty()
    {
        var details = new[] { new GpuDriverSnapshot("Intel(R) UHD Graphics 750", "32.0.101.7088", "6-17-2026", new DateTime(2026, 6, 17), "Intel Corporation") };
        var fromDetails = SystemHardwareDetails.ResolveGpuDrivers(null, details);
        Assert.Equal("Intel(R) UHD Graphics 750", Assert.Single(fromDetails).Name);
        Assert.Empty(SystemHardwareDetails.ResolveGpuDrivers(null, null));
        Assert.Empty(SystemHardwareDetails.ResolveGpuDrivers(Array.Empty<GpuSnapshot>(), Array.Empty<GpuDriverSnapshot>()));
    }

    [Fact]
    public void ResolveGpuDrivers_BlankAdapterName_UsesReadableFallback()
    {
        var gpus = new[] { new GpuSnapshot("  ", "1.2.3.4", 0) };
        var row = Assert.Single(SystemHardwareDetails.ResolveGpuDrivers(gpus, null));
        Assert.Equal("Graphics adapter 1", row.Name);
    }

    [Fact]
    public void FormatMicrocode_ShowsHexDecimalAndOptionalStatus()
    {
        Assert.Equal("Not reported", SystemHardwareDetails.FormatMicrocode(null));
        Assert.Equal("0x5E (94) · update status 0x06", SystemHardwareDetails.FormatMicrocode(new CpuMicrocodeSnapshot(0x5E, 0x06)));
        Assert.Equal("0x5E (94)", SystemHardwareDetails.FormatMicrocode(new CpuMicrocodeSnapshot(0x5E, null)));
        Assert.Equal("0x100 (256)", SystemHardwareDetails.FormatMicrocode(new CpuMicrocodeSnapshot(0x100, null)));
    }

    [Theory]
    [InlineData("1.A0 (07/10/2024)", 2024, 7, 10)]
    [InlineData("5.31 (12/9/2025)", 2025, 12, 9)]
    [InlineData("BIOS 2.0 (01/02/2020) extra", 2020, 1, 2)]
    public void ParseBiosReleaseDate_ReadsFormattedBios(string bios, int y, int m, int d)
    {
        Assert.Equal(new DateTime(y, m, d), SystemHardwareDetails.ParseBiosReleaseDate(bios));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1.A0")]
    [InlineData("1.A0 (13/40/2024)")]
    [InlineData("BIOS information unavailable")]
    public void ParseBiosReleaseDate_MissingOrMalformed_IsNull(string? bios)
    {
        Assert.Null(SystemHardwareDetails.ParseBiosReleaseDate(bios));
    }

    [Fact]
    public void BiosAge_UsesWholeYears_TruncatesToAvoidOverstating()
    {
        var released = new DateTime(2024, 7, 10);
        Assert.Equal(2.4, SystemHardwareDetails.BiosAgeYears(released, new DateTime(2026, 12, 21)));
        Assert.Equal(2.4, SystemHardwareDetails.BiosAgeYears(released, new DateTime(2026, 12, 22)));
        Assert.Equal(3.0, SystemHardwareDetails.BiosAgeYears(released, new DateTime(2027, 7, 10)));
        Assert.Equal(0.0, SystemHardwareDetails.BiosAgeYears(released, new DateTime(2020, 1, 1)));
        Assert.Null(SystemHardwareDetails.BiosAgeYears(null, new DateTime(2026, 12, 22)));
    }

    [Fact]
    public void BiosAgeWarning_IsHeuristicMay_ForTwoYearsAndOlder()
    {
        var captured = new DateTime(2026, 12, 22);
        Assert.Equal("BIOS may be out of date (~2.4 years old)", SystemHardwareDetails.BuildBiosAgeNote(new DateTime(2024, 7, 10), captured));
        Assert.True(SystemHardwareDetails.IsBiosProbablyOutOfDate(2.0));
        Assert.True(SystemHardwareDetails.IsBiosProbablyOutOfDate(2.4));
        Assert.False(SystemHardwareDetails.IsBiosProbablyOutOfDate(1.9));
        Assert.False(SystemHardwareDetails.IsBiosProbablyOutOfDate(null));
        var boundary = SystemHardwareDetails.BuildBiosAgeNote(new DateTime(2024, 12, 22), captured);
        Assert.Contains("BIOS may be out of date (~2.0 years old)", boundary);
        var recent = SystemHardwareDetails.BuildBiosAgeNote(new DateTime(2026, 3, 1), captured);
        Assert.Equal("BIOS looks recent (~0.8 years old)", recent);
        Assert.DoesNotContain("may be out of date", recent);
        var unknown = SystemHardwareDetails.BuildBiosAgeNote(null, captured);
        Assert.StartsWith("BIOS release date not reported", unknown);
        Assert.DoesNotContain("may be out of date", unknown);
    }

    [Fact]
    public void FormatBiosAge_HandlesKnownAndUnknown()
    {
        Assert.Equal("~2.4 years old (released 10 July 2024)", SystemHardwareDetails.FormatBiosAge(new DateTime(2024, 7, 10), new DateTime(2026, 12, 22)));
        Assert.Equal("release date not reported", SystemHardwareDetails.FormatBiosAge(null, new DateTime(2026, 12, 22)));
    }

    [Fact]
    public void GpuVendor_DetectsNvidiaAmdIntel_AndNullForUnknown()
    {
        Assert.Equal("nvidia", SystemSpecsLinks.GpuVendorFor("NVIDIA GeForce RTX 3080 Ti")!.Key);
        Assert.Equal("nvidia", SystemSpecsLinks.GpuVendorFor("Some card", "NVIDIA")!.Key);
        Assert.Equal("amd", SystemSpecsLinks.GpuVendorFor("AMD Radeon RX 7900 XTX")!.Key);
        Assert.Equal("amd", SystemSpecsLinks.GpuVendorFor("Advanced Micro Devices, Inc.")!.Key);
        Assert.Equal("intel", SystemSpecsLinks.GpuVendorFor("Intel(R) UHD Graphics 750")!.Key);
        Assert.Null(SystemSpecsLinks.GpuVendorFor("Unknown Graphics Adapter", "Acme"));
        Assert.Equal("NVIDIA driver page", SystemSpecsLinks.GpuDriverPageName(SystemSpecsLinks.Nvidia));
    }

    [Fact]
    public void VendorUrls_AreFixedKnownLinks_ForNvidiaAmdIntel()
    {
        Assert.Equal("https://www.nvidia.com/en-us/geforce/drivers/", SystemSpecsLinks.Nvidia.Url);
        Assert.Equal("https://www.amd.com/en/support", SystemSpecsLinks.Amd.Url);
        Assert.Equal("https://www.intel.com/content/www/us/en/download-center/home.html", SystemSpecsLinks.Intel.Url);
        Assert.Contains("NVIDIA App", SystemSpecsLinks.Nvidia.AppName);
        Assert.Contains("AMD Software", SystemSpecsLinks.Amd.AppName);
        Assert.Contains("Intel Driver", SystemSpecsLinks.Intel.AppName);
    }

    [Fact]
    public void BoardVendor_MapsKnownVendors_ToFixedSupportUrls()
    {
        var msi = SystemSpecsLinks.BoardVendorFor("Micro-Star International Co., Ltd. · MPG Z590 GAMING EDGE WIFI (MS-7D07)");
        Assert.True(msi.IsKnownVendor);
        Assert.Equal("MSI", msi.Name);
        Assert.Equal("https://www.msi.com/support", msi.Url);
        Assert.Equal("MSI support page", SystemSpecsLinks.BoardSupportLinkName(msi));
        Assert.Equal("https://www.asus.com/support/", SystemSpecsLinks.BoardVendorFor("ASUSTeK COMPUTER INC. · ROG STRIX Z790").Url);
        Assert.Equal("https://www.gigabyte.com/Support", SystemSpecsLinks.BoardVendorFor("Gigabyte Technology Co., Ltd. · Z790 AORUS").Url);
        Assert.Equal("https://www.asrock.com/support/index.asp", SystemSpecsLinks.BoardVendorFor("ASRock · B650M").Url);
        Assert.Equal("MSI", SystemSpecsLinks.BoardVendorFor("MSI · PRO Z790-A").Name);
    }

    [Fact]
    public void BoardVendor_UnknownFallsBackToAllowlistedSearch()
    {
        var vendor = SystemSpecsLinks.BoardVendorFor("Acme Boards · X1 Pro");
        Assert.False(vendor.IsKnownVendor);
        Assert.StartsWith(SystemSpecsLinks.SearchPrefix, vendor.Url);
        Assert.Contains("Acme", vendor.Url);
        Assert.Contains("BIOS", vendor.Url);
        Assert.True(SystemSpecsLinks.IsAllowedTarget(vendor.Url));
        Assert.Equal("Search for motherboard support", SystemSpecsLinks.BoardSupportLinkName(vendor));
        var blank = SystemSpecsLinks.BoardVendorFor("");
        Assert.False(blank.IsKnownVendor);
        Assert.StartsWith(SystemSpecsLinks.SearchPrefix, blank.Url);
    }

    [Fact]
    public void BuildBiosSteps_NumberedManualFlow_ExactModelToVendorInstructions()
    {
        var board = "Micro-Star International Co., Ltd. · MPG Z590 GAMING EDGE WIFI (MS-7D07)";
        var vendor = SystemSpecsLinks.BoardVendorFor(board);
        var steps = SystemHardwareDetails.BuildBiosSteps(board, vendor);
        Assert.Equal(5, steps.Count);
        Assert.Equal("1. Confirm your exact motherboard model: " + board + ".", steps[0]);
        Assert.Equal("2. Open the MSI support page: https://www.msi.com/support", steps[1]);
        Assert.Contains("Download the latest BIOS", steps[2]);
        Assert.Contains("AC power", steps[3]);
        Assert.Contains("back up", steps[3]);
        Assert.Contains("vendor's update instructions", steps[4]);
        Assert.Contains("Don't power off", steps[4]);
        for (var i = 0; i < steps.Count; i++) Assert.StartsWith((i + 1) + ". ", steps[i]);
    }

    [Fact]
    public void BuildBiosSteps_NoBoard_IsStillSensible_AndNoteSaysManual()
    {
        var vendor = SystemSpecsLinks.BoardVendorFor("");
        var steps = SystemHardwareDetails.BuildBiosSteps("", vendor);
        Assert.Equal(5, steps.Count);
        Assert.Contains("Confirm your exact motherboard model", steps[0]);
        Assert.DoesNotContain("your exact motherboard model: your exact", steps[0]);
        Assert.Contains("motherboard support page", steps[1]);
        Assert.Contains("cannot", SystemHardwareDetails.BiosManualNote.Replace("can't", "cannot"));
        Assert.Contains("manual", SystemHardwareDetails.BiosManualNote, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("No automatic", SystemHardwareDetails.BiosManualNote);
    }

    [Fact]
    public void BuildBiosStepsText_IncludesAgeStepsAndManualNote()
    {
        var board = "Micro-Star International Co., Ltd. · MPG Z590 GAMING EDGE WIFI (MS-7D07)";
        var text = SystemHardwareDetails.BuildBiosStepsText(board, SystemSpecsLinks.BoardVendorFor(board), new DateTime(2024, 7, 10), new DateTime(2026, 12, 22));
        Assert.Contains("BIOS update steps — " + board, text);
        Assert.Contains("BIOS may be out of date (~2.4 years old)", text);
        Assert.Contains("2. Open the MSI support page: https://www.msi.com/support", text);
        Assert.Contains("5. Follow the vendor's update instructions exactly", text);
        Assert.Contains(SystemHardwareDetails.CurrentBiosManualNote, text);
    }

    [Fact]
    public void Notes_ExplainAutomaticRouteAndMicrocode()
    {
        Assert.Contains("Windows Update is the nearest automatic route", SystemHardwareDetails.DriverUpdateNote);
        Assert.Contains("NVIDIA App", SystemHardwareDetails.DriverUpdateNote);
        Assert.Contains("AMD Software", SystemHardwareDetails.DriverUpdateNote);
        Assert.Contains("Intel Driver", SystemHardwareDetails.DriverUpdateNote);
        Assert.Contains("Windows Update", SystemHardwareDetails.CpuChipsetNote);
        Assert.Contains("microcode", SystemHardwareDetails.CpuChipsetNote);
        Assert.Contains("BIOS", SystemHardwareDetails.CpuChipsetNote);
    }

    [Theory]
    [InlineData("https://www.nvidia.com/en-us/geforce/drivers/")]
    [InlineData("https://www.amd.com/en/support")]
    [InlineData("https://www.intel.com/content/www/us/en/download-center/home.html")]
    [InlineData("https://www.msi.com/support")]
    [InlineData("https://www.asus.com/support/")]
    [InlineData("https://www.bing.com/search?q=acme%20bios")]
    [InlineData("ms-settings:windowsupdate")]
    public void Allowlist_AcceptsOnlyKnownFixedTargets(string target)
    {
        Assert.True(SystemSpecsLinks.IsAllowedTarget(target));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://www.msi.com/support")]
    [InlineData("https://example.com/")]
    [InlineData("https://www.nvidia.com/en-us/geforce/drivers/evil")]
    [InlineData("https://www.bing.com/search?q=")]
    [InlineData("file:///C:/Windows/System32/")]
    [InlineData("ms-settings:other")]
    [InlineData("powershell:calc")]
    public void Allowlist_RejectsEverythingElse(string? target)
    {
        Assert.False(SystemSpecsLinks.IsAllowedTarget(target));
    }

    [Fact]
    public void TryOpen_RejectsDisallowedUrl_WithoutError()
    {
        Assert.False(SystemSpecsLinks.TryOpen("https://example.com/", out var error));
        Assert.Contains("allowlist", error);
    }

    [Fact]
    public void TryOpen_InQuietMode_DryRunsAndNeverLaunches()
    {
        var oldQuiet = Environment.GetEnvironmentVariable("HEXVOICE_E2E_QUIET");
        var oldDry = Environment.GetEnvironmentVariable(SystemSpecsLinks.OpenUrlDryRunEnv);
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_QUIET", "1");
            Environment.SetEnvironmentVariable(SystemSpecsLinks.OpenUrlDryRunEnv, null);
            Assert.True(SystemSpecsLinks.TryOpen("ms-settings:windowsupdate", out var error));
            Assert.Equal(string.Empty, error);
            Assert.True(SystemSpecsLinks.TryOpen("https://www.msi.com/support", out _));
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_QUIET", oldQuiet);
            Environment.SetEnvironmentVariable(SystemSpecsLinks.OpenUrlDryRunEnv, oldDry);
        }
    }
}
