using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class CommandLineOptionsTests
{
    private static CommandLineOptions ParseCommandLine(string commandLine) =>
        CommandLineOptions.Parse(commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    [Fact]
    public void Parse_NoArguments_ReturnsNormalDefaults()
    {
        var options = CommandLineOptions.Parse(Array.Empty<string>());
        Assert.Equal(AppMode.Normal, options.Mode);
        Assert.False(options.StartMinimized);
        Assert.Equal(0, options.ParentPid);
        Assert.False(options.RemoveData);
        Assert.False(options.NoLaunch);
    }

    [Fact]
    public void Parse_Portable_SetsPortableMode()
    {
        var options = CommandLineOptions.Parse(new[] { "--portable" });
        Assert.Equal(AppMode.Portable, options.Mode);
        Assert.False(options.StartMinimized);
        Assert.Equal(0, options.ParentPid);
        Assert.False(options.RemoveData);
        Assert.False(options.NoLaunch);
    }

    [Fact]
    public void Parse_Minimized_SetsStartMinimized()
    {
        var options = CommandLineOptions.Parse(new[] { "--minimized" });
        Assert.Equal(AppMode.Normal, options.Mode);
        Assert.True(options.StartMinimized);
        Assert.Equal(0, options.ParentPid);
    }

    [Fact]
    public void Parse_PortableAndMinimized_CombinesFlags()
    {
        var options = CommandLineOptions.Parse(new[] { "--portable", "--minimized" });
        Assert.Equal(AppMode.Portable, options.Mode);
        Assert.True(options.StartMinimized);
    }

    [Fact]
    public void Parse_ApplyUpdateWithParentPid()
    {
        var options = CommandLineOptions.Parse(new[] { "--apply-update", "--parent-pid", "1234" });
        Assert.Equal(AppMode.ApplyUpdate, options.Mode);
        Assert.Equal(1234, options.ParentPid);
        Assert.False(options.NoLaunch);
        Assert.False(options.RemoveData);
        Assert.False(options.StartMinimized);
    }

    [Fact]
    public void Parse_ApplyUpdate_NoLaunch()
    {
        var options = CommandLineOptions.Parse(new[] { "--apply-update", "--parent-pid", "4321", "--no-launch" });
        Assert.Equal(AppMode.ApplyUpdate, options.Mode);
        Assert.Equal(4321, options.ParentPid);
        Assert.True(options.NoLaunch);
        Assert.False(options.RemoveData);
    }

    [Fact]
    public void Parse_UninstallWorker_WithRemoveDataAndNoLaunch()
    {
        var options = CommandLineOptions.Parse(new[] { "--uninstall-worker", "--remove-data", "--no-launch", "--parent-pid", "777" });
        Assert.Equal(AppMode.UninstallWorker, options.Mode);
        Assert.True(options.RemoveData);
        Assert.True(options.NoLaunch);
        Assert.Equal(777, options.ParentPid);
        Assert.False(options.StartMinimized);
    }

    [Fact]
    public void Parse_UninstallWorker_WithoutRemoveData_LeavesDefaults()
    {
        var options = CommandLineOptions.Parse(new[] { "--uninstall-worker", "--parent-pid", "99" });
        Assert.Equal(AppMode.UninstallWorker, options.Mode);
        Assert.False(options.RemoveData);
        Assert.False(options.NoLaunch);
        Assert.Equal(99, options.ParentPid);
    }

    [Fact]
    public void Parse_InstallDir_IsCapturedForUpdateAndUninstallHelpers()
    {
        var apply = CommandLineOptions.Parse(new[] { "--apply-update", "--parent-pid", "123", "--install-dir", @"D:\Apps\HexVoiceAssistant" });
        Assert.Equal(AppMode.ApplyUpdate, apply.Mode);
        Assert.Equal(@"D:\Apps\HexVoiceAssistant", apply.InstallDirectory);

        var worker = CommandLineOptions.Parse(new[] { "--uninstall-worker", "--parent-pid", "456", "--install-dir", @"D:\Apps\HexVoiceAssistant", "--remove-data" });
        Assert.Equal(AppMode.UninstallWorker, worker.Mode);
        Assert.Equal(@"D:\Apps\HexVoiceAssistant", worker.InstallDirectory);
        Assert.True(worker.RemoveData);

        var missing = CommandLineOptions.Parse(new[] { "--uninstall-worker", "--parent-pid", "1", "--install-dir" });
        Assert.Null(missing.InstallDirectory);
        var flagNext = CommandLineOptions.Parse(new[] { "--uninstall", "--install-dir", "--minimized" });
        Assert.Null(flagNext.InstallDirectory);
        Assert.True(flagNext.StartMinimized);
    }

    [Fact]
    public void Parse_Uninstall_IsInteractiveUninstallMode()
    {
        var options = CommandLineOptions.Parse(new[] { "--uninstall" });
        Assert.Equal(AppMode.Uninstall, options.Mode);
        Assert.False(options.RemoveData);
        Assert.False(options.NoLaunch);
        Assert.Equal(0, options.ParentPid);
        Assert.False(options.StartMinimized);
    }

    [Fact]
    public void Parse_ParentPidBeforeMode_IsOrderIndependent()
    {
        var options = CommandLineOptions.Parse(new[] { "--parent-pid", "2468", "--apply-update" });
        Assert.Equal(AppMode.ApplyUpdate, options.Mode);
        Assert.Equal(2468, options.ParentPid);
    }

    [Theory]
    [InlineData("--parent-pid abc")]
    [InlineData("--parent-pid 12x")]
    [InlineData("--parent-pid")]
    [InlineData("--apply-update --parent-pid not-a-number")]
    public void Parse_InvalidOrMissingParentPid_LeavesParentPidZero(string commandLine)
    {
        var options = ParseCommandLine(commandLine);
        Assert.Equal(0, options.ParentPid);
    }

    [Fact]
    public void Parse_InvalidParentPidValue_DoesNotSwallowFollowingFlag()
    {
        var options = CommandLineOptions.Parse(new[] { "--parent-pid", "--minimized" });
        Assert.Equal(0, options.ParentPid);
        Assert.True(options.StartMinimized);
    }

    [Theory]
    [InlineData("--portable --apply-update", "ApplyUpdate")]
    [InlineData("--apply-update --portable", "ApplyUpdate")]
    [InlineData("--portable --uninstall-worker", "UninstallWorker")]
    [InlineData("--uninstall-worker --portable", "UninstallWorker")]
    [InlineData("--apply-update --uninstall-worker", "UninstallWorker")]
    [InlineData("--uninstall-worker --apply-update", "ApplyUpdate")]
    [InlineData("--portable --uninstall", "Uninstall")]
    [InlineData("--uninstall --portable", "Uninstall")]
    [InlineData("--uninstall --uninstall-worker", "UninstallWorker")]
    [InlineData("--uninstall --apply-update", "ApplyUpdate")]
    public void Parse_SpecialModesWinOverPortable(string commandLine, string expectedMode)
    {
        var options = ParseCommandLine(commandLine);
        Assert.Equal(expectedMode, options.Mode.ToString());
    }

    [Fact]
    public void Parse_UnknownArguments_AreIgnored()
    {
        var options = CommandLineOptions.Parse(new[] { "--unknown", "value", "--minimized", "--portable" });
        Assert.Equal(AppMode.Portable, options.Mode);
        Assert.True(options.StartMinimized);
        Assert.Equal(0, options.ParentPid);
        Assert.False(options.RemoveData);
        Assert.False(options.NoLaunch);
    }

    [Fact]
    public void NormalizeForStoreMode_Unpackaged_LeavesEveryModeUnchanged()
    {
        foreach (var args in new[]
        {
            Array.Empty<string>(),
            new[] { "--portable" },
            new[] { "--apply-update", "--parent-pid", "123" },
            new[] { "--uninstall" },
            new[] { "--uninstall-worker", "--parent-pid", "55", "--remove-data" },
        })
        {
            var parsed = CommandLineOptions.Parse(args);
            var normalized = parsed.NormalizeForStoreMode(packaged: false);
            Assert.Equal(parsed.Mode, normalized.Mode);
            Assert.Equal(parsed.StartMinimized, normalized.StartMinimized);
            Assert.Equal(parsed.ParentPid, normalized.ParentPid);
            Assert.Equal(parsed.RemoveData, normalized.RemoveData);
            Assert.Equal(parsed.NoLaunch, normalized.NoLaunch);
            Assert.Equal(parsed.InstallDirectory, normalized.InstallDirectory);
        }
    }

    [Fact]
    public void NormalizeForStoreMode_Packaged_PortableBecomesNormalAndKeepsOtherFlags()
    {
        var parsed = CommandLineOptions.Parse(new[] { "--portable", "--minimized" });
        var normalized = parsed.NormalizeForStoreMode(packaged: true);
        Assert.Equal(AppMode.Normal, normalized.Mode);
        Assert.True(normalized.StartMinimized);
    }

    [Theory]
    [InlineData("--apply-update --parent-pid 1234", "ApplyUpdate")]
    [InlineData("--uninstall", "Uninstall")]
    [InlineData("--uninstall-worker --parent-pid 77 --remove-data", "UninstallWorker")]
    [InlineData("--portable --uninstall", "Uninstall")]
    public void NormalizeForStoreMode_Packaged_UpdateAndUninstallCommandsAreIgnored(string commandLine, string originalMode)
    {
        var parsed = ParseCommandLine(commandLine);
        Assert.Equal(originalMode, parsed.Mode.ToString());
        var normalized = parsed.NormalizeForStoreMode(packaged: true);
        Assert.Equal(AppMode.StoreNoOp, normalized.Mode);
    }

    [Fact]
    public void NormalizeForStoreMode_Packaged_NormalLaunchStaysNormal()
    {
        var parsed = CommandLineOptions.Parse(new[] { "--minimized" });
        var normalized = parsed.NormalizeForStoreMode(packaged: true);
        Assert.Equal(AppMode.Normal, normalized.Mode);
        Assert.True(normalized.StartMinimized);
    }
}
