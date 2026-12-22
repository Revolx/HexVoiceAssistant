using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class DriverUpdateServiceTests
{
    [Theory]
    [InlineData("NVIDIA - Display - 32.0.16.2000", "32.0.16.2000")]
    [InlineData("Intel Corporation - Display - 32.0.101.7600", "32.0.101.7600")]
    [InlineData("Realtek Semiconductor Corp. - Extension - 1.0.2.3", "1.0.2.3")]
    [InlineData("Update for Windows 10 (KB123456)", "")]
    [InlineData("Driver 1.2 only", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void ExtractVersion_UsesLastDottedVersionFromTitle(string? title, string expected)
    {
        Assert.Equal(expected, DriverUpdateService.ExtractVersion(title));
    }

    [Fact]
    public void FormatResultText_NullIsNotChecked_EmptyIsClear()
    {
        Assert.Equal("Not checked yet.", DriverUpdateService.FormatResultText(null));
        Assert.Equal("No driver updates offered by Windows Update.", DriverUpdateService.FormatResultText(DriverUpdateService.Empty()));
        Assert.True(DriverUpdateService.Empty().Success);
        Assert.Empty(DriverUpdateService.Empty().Items);
    }

    [Fact]
    public void Available_FormatsCountAndEveryItemLine()
    {
        var result = DriverUpdateService.Available(DriverUpdateService.SampleFakeItems);
        Assert.True(result.Success);
        Assert.Equal("Windows Update offers 2 driver updates.", result.StatusText);
        var text = DriverUpdateService.FormatResultText(result);
        Assert.Equal(string.Join("\n", new[]
        {
            "Windows Update offers 2 driver updates.",
            "• NVIDIA - Display - 32.0.16.2000 — version 32.0.16.2000 · 12 November 2026 · Display · NVIDIA",
            "• Intel Corporation - Display - 32.0.101.7600 — version 32.0.101.7600 · 3 December 2026 · Display · Intel Corporation",
        }), text);
    }

    [Fact]
    public void Available_SingularWording()
    {
        var one = DriverUpdateService.Available(new[] { DriverUpdateService.SampleFakeItems[0] });
        Assert.Equal("Windows Update offers 1 driver update.", one.StatusText);
        Assert.Empty(DriverUpdateService.Available(Array.Empty<DriverUpdateItem>()).Items);
    }

    [Fact]
    public void FormatItemLine_ToleratesMissingFields()
    {
        Assert.Equal("• Driver update", DriverUpdateService.FormatItemLine(new DriverUpdateItem("", "", "", "", "")));
        Assert.Equal("• Some driver — version 1.2.3.4 · Display · Contoso", DriverUpdateService.FormatItemLine(new DriverUpdateItem("Some driver", "1.2.3.4", "", "Display", "Contoso")));
    }

    [Fact]
    public void Failed_IsHonestAndPointsAtManualWindowsUpdate()
    {
        var result = DriverUpdateService.Failed("the Windows Update service is unavailable");
        Assert.False(result.Success);
        Assert.Empty(result.Items);
        Assert.Equal("Couldn't check Windows Update: the Windows Update service is unavailable. Open Windows Update to check manually.", DriverUpdateService.FormatResultText(result));
        var blank = DriverUpdateService.Failed("   ");
        Assert.Contains("Windows Update returned an error", blank.StatusText);
        Assert.EndsWith("Open Windows Update to check manually.", blank.StatusText);
        var longDetail = DriverUpdateService.Failed(new string('x', 400));
        Assert.True(longDetail.StatusText.Length < 260);
        Assert.Contains("…", longDetail.StatusText);
    }

    [Fact]
    public async Task Fake_Sample_ReturnsTwoItemsImmediately()
    {
        var checker = DriverUpdateService.CreateFake("sample");
        var result = await checker.CheckAsync();
        Assert.True(result.Success);
        Assert.Equal(2, result.Items.Count);
        Assert.Equal("Windows Update offers 2 driver updates.", result.StatusText);
        Assert.Equal("NVIDIA - Display - 32.0.16.2000", result.Items[0].Title);
        Assert.Equal("32.0.16.2000", result.Items[0].Version);
        Assert.Equal("12 November 2026", result.Items[0].DateText);
        Assert.Equal("Display", result.Items[0].ClassName);
        Assert.Equal("NVIDIA", result.Items[0].Provider);
    }

    [Fact]
    public async Task Fake_EmptyAndError_MapToFriendlyResults()
    {
        var empty = await DriverUpdateService.CreateFake("empty").CheckAsync();
        Assert.True(empty.Success);
        Assert.Equal("No driver updates offered by Windows Update.", DriverUpdateService.FormatResultText(empty));
        var error = await DriverUpdateService.CreateFake("error").CheckAsync();
        Assert.False(error.Success);
        Assert.Equal("Couldn't check Windows Update: the Windows Update service is unavailable. Open Windows Update to check manually.", DriverUpdateService.FormatResultText(error));
    }

    [Fact]
    public async Task Fake_SlowVariants_WaitThenReturnTheirBody()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var slow = await DriverUpdateService.CreateFake("slow", 40).CheckAsync();
        sw.Stop();
        Assert.True(sw.ElapsedMilliseconds >= 25, "slow fake should delay");
        Assert.True(slow.Success);
        Assert.Equal(2, slow.Items.Count);
        var slowEmpty = await DriverUpdateService.CreateFake("slowempty", 5).CheckAsync();
        Assert.True(slowEmpty.Success);
        Assert.Empty(slowEmpty.Items);
        var slowError = await DriverUpdateService.CreateFake("slowerror", 5).CheckAsync();
        Assert.False(slowError.Success);
    }

    [Fact]
    public async Task Fake_RespectsCancellation()
    {
        using var cts = new CancellationTokenSource();
        var task = DriverUpdateService.CreateFake("slow", 5000).CheckAsync(cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }

    [Fact]
    public void CreateFromEnvironment_UsesFakeOnlyWhenEnvSet()
    {
        var old = Environment.GetEnvironmentVariable(DriverUpdateService.FakeEnvVar);
        try
        {
            Environment.SetEnvironmentVariable(DriverUpdateService.FakeEnvVar, null);
            Assert.IsType<WindowsUpdateDriverChecker>(DriverUpdateService.CreateFromEnvironment());
            Environment.SetEnvironmentVariable(DriverUpdateService.FakeEnvVar, "sample");
            Assert.IsType<FakeDriverUpdateChecker>(DriverUpdateService.CreateFromEnvironment());
        }
        finally
        {
            Environment.SetEnvironmentVariable(DriverUpdateService.FakeEnvVar, old);
        }
    }

    [Fact]
    public void SearchQuery_IsDriverOnlyAndNotInstalled()
    {
        Assert.Equal("IsInstalled=0 and Type='Driver'", DriverUpdateService.SearchQuery);
        Assert.Contains("IsInstalled=0", DriverUpdateService.SearchQuery);
        Assert.Contains("Type='Driver'", DriverUpdateService.SearchQuery);
    }
}
