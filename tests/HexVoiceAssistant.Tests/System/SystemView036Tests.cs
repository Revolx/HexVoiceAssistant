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
    public void BasicPlan_IsExactlyHeroCpuAndSpecs_AllFullWidth()
    {
        Assert.Equal(new[] { "Live overview", "CPU", "System specs" }, SystemViewLayoutPlan.Basic.Select(c => c.Name).ToArray());
        Assert.All(SystemViewLayoutPlan.Basic, c => { Assert.Equal(12, c.Wide); Assert.Equal(6, c.Medium); });
        // No Memory / Processes / Storage / GPU / Disk / GPU details / Timers / Quick actions in Basic.
        foreach (var advanced in new[] { "Memory", "Processes", "Storage", "GPU", "Disk", "GPU details", "Timers", "Quick actions" })
            Assert.DoesNotContain(advanced, SystemViewLayoutPlan.Basic.Select(c => c.Name));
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
