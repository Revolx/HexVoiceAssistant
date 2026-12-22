using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>0.36: CPU card hardware header, the Basic-only 3-card plan and the essentials hint.</summary>
public class SystemView036Tests
{
    [Fact]
    public void CpuHardwareLine_IsConciseModelCoresLogicalAndBaseClock()
    {
        var line = SystemMetrics.FormatCpuHardwareLine("11th Gen Intel(R) Core(TM) i7-11700K @ 3.60GHz", 8, 16, 3600);
        Assert.Equal("11th Gen Intel Core i7-11700K · 8 cores · 16 logical processors · 3.60 GHz base", line);
        Assert.DoesNotContain("@", line);
        Assert.DoesNotContain("(R)", line);
        Assert.DoesNotContain("(TM)", line);
    }

    [Fact]
    public void CpuHardwareLine_OmitsUnknownParts_AndFallsBack()
    {
        Assert.Equal("8 cores · 16 logical processors · 3.60 GHz base", SystemMetrics.FormatCpuHardwareLine(null, 8, 16, 3600));
        Assert.Equal("CPU details unavailable", SystemMetrics.FormatCpuHardwareLine(null, 0, 0, 0));
        Assert.Equal("1 core", SystemMetrics.FormatCpuHardwareLine("", 1, 0, 0));
        Assert.Equal("1 logical processor", SystemMetrics.FormatCpuHardwareLine("", 0, 1, 0));
        Assert.Equal("11th Gen Intel Core i7-11700K", SystemMetrics.FormatCpuHardwareLine("11th Gen Intel(R) Core(TM) i7-11700K @ 3.60GHz", 0, 0, 0));
    }

    [Fact]
    public void BasicPlan_IsExactlyHeroAndCpu_AllFullWidth_NoSpecsCard()
    {
        // 0.37: Basic is two cards only; View system specs moved into the Basic hint row (not a specs card).
        Assert.Equal(new[] { "Live overview", "CPU" }, SystemViewLayoutPlan.Basic.Select(c => c.Name).ToArray());
        Assert.Equal(2, SystemViewLayoutPlan.Basic.Length);
        Assert.All(SystemViewLayoutPlan.Basic, c => { Assert.Equal(12, c.Wide); Assert.Equal(6, c.Medium); });
        // No Memory / Processes / Storage / GPU / Disk / GPU details / Timers / Quick actions / System specs in Basic.
        foreach (var advanced in new[] { "Memory", "Processes", "Storage", "GPU", "Disk", "GPU details", "Timers", "Quick actions", "System specs" })
            Assert.DoesNotContain(advanced, SystemViewLayoutPlan.Basic.Select(c => c.Name));
    }

    [Fact]
    public void CpuSpeedGhz_MultipliesBaseClockByPerformancePercent()
    {
        // PDH % Processor Performance 125.8% of 3.60 GHz = 4.53 GHz (the value Task Manager's Speed shows).
        Assert.Equal(4.53, SystemMetrics.CpuSpeedGhz(125.8, 3600)!.Value, 2);
        Assert.Equal(3.60, SystemMetrics.CpuSpeedGhz(100.0, 3600)!.Value, 2);
        Assert.Equal(0.5, SystemMetrics.CpuSpeedGhz(10.0, 3600)!.Value, 2);   // clamped low
        Assert.Equal(8.0, SystemMetrics.CpuSpeedGhz(400.0, 3600)!.Value, 2); // clamped high
    }

    [Fact]
    public void CpuSpeedGhz_IsNullWhenUnknownOrInvalid()
    {
        Assert.Null(SystemMetrics.CpuSpeedGhz(null, 3600));
        Assert.Null(SystemMetrics.CpuSpeedGhz(double.NaN, 3600));
        Assert.Null(SystemMetrics.CpuSpeedGhz(double.PositiveInfinity, 3600));
        Assert.Null(SystemMetrics.CpuSpeedGhz(120.0, 0));
        Assert.Null(SystemMetrics.CpuSpeedGhz(120.0, -1));
    }

    [Fact]
    public void CpuHardwareLine_AppendsApproximateCurrentSpeed_OnlyWhenKnown()
    {
        var withSpeed = SystemMetrics.FormatCpuHardwareLine("11th Gen Intel(R) Core(TM) i7-11700K @ 3.60GHz", 8, 16, 3600, 4.53);
        Assert.Equal("11th Gen Intel Core i7-11700K · 8 cores · 16 logical processors · 3.60 GHz base · ~4.53 GHz now", withSpeed);
        Assert.Contains("~", withSpeed);
        Assert.Contains("now", withSpeed);
        // Unknown speed: base only, no "now".
        var noSpeed = SystemMetrics.FormatCpuHardwareLine("11th Gen Intel(R) Core(TM) i7-11700K @ 3.60GHz", 8, 16, 3600, null);
        Assert.EndsWith("3.60 GHz base", noSpeed);
        Assert.DoesNotContain("GHz now", noSpeed);
        Assert.DoesNotContain("now", noSpeed);
    }

    [Fact]
    public void DetailedPlan_KeepsEveryCard_AndContainsTheBasicOnes()
    {
        var names = SystemViewLayoutPlan.Detailed.Select(c => c.Name).ToArray();
        Assert.Equal(11, names.Length);
        foreach (var expected in new[] { "Live overview", "CPU", "Memory", "GPU", "Disk", "Processes", "Storage", "GPU details", "Timers", "Quick actions", "System specs" })
            Assert.Contains(expected, names);
        foreach (var basic in SystemViewLayoutPlan.Basic) Assert.Contains(basic.Name, names);
        Assert.Equal(12, SystemViewLayoutPlan.Detailed.First(c => c.Name == "Live overview").Wide);
        Assert.Equal(12, SystemViewLayoutPlan.Detailed.First(c => c.Name == "CPU").Wide);
        Assert.Equal(4, SystemViewLayoutPlan.Detailed.First(c => c.Name == "Memory").Wide);
        Assert.Equal(8, SystemViewLayoutPlan.Detailed.First(c => c.Name == "Processes").Wide);
    }

    [Fact]
    public void BasicHint_ExplainsWhatBasicShows_AndPointsToDetailed()
    {
        Assert.StartsWith("Basic view — the essentials at a glance.", SystemViewLayoutPlan.BasicHint);
        Assert.Contains("Switch to Detailed", SystemViewLayoutPlan.BasicHint);
        foreach (var word in new[] { "per-core CPU", "processes", "storage", "GPU & disk", "timers", "quick actions" })
            Assert.Contains(word, SystemViewLayoutPlan.BasicHint);
    }
}
