using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemVoiceInfoParserTests
{
    [Theory]
    [InlineData("what's my GPU?", SystemVoiceInfoKind.Gpu)]
    [InlineData("What's my GPU?", SystemVoiceInfoKind.Gpu)]
    [InlineData("whats my gpu", SystemVoiceInfoKind.Gpu)]
    [InlineData("what is my gpu", SystemVoiceInfoKind.Gpu)]
    [InlineData("what GPU do I have?", SystemVoiceInfoKind.Gpu)]
    [InlineData("What graphics card do I have?", SystemVoiceInfoKind.Gpu)]
    [InlineData("Which graphics card do I have?", SystemVoiceInfoKind.Gpu)]
    [InlineData("what's my graphics card", SystemVoiceInfoKind.Gpu)]
    [InlineData("what graphics card is in my pc", SystemVoiceInfoKind.Gpu)]
    [InlineData("gpu name", SystemVoiceInfoKind.Gpu)]
    [InlineData("which gpu do i have", SystemVoiceInfoKind.Gpu)]
    [InlineData("GPU usage", SystemVoiceInfoKind.GpuUsage)]
    [InlineData("What's my GPU usage?", SystemVoiceInfoKind.GpuUsage)]
    [InlineData("what is my gpu usage", SystemVoiceInfoKind.GpuUsage)]
    [InlineData("How busy is my GPU?", SystemVoiceInfoKind.GpuUsage)]
    [InlineData("how busy is the gpu", SystemVoiceInfoKind.GpuUsage)]
    [InlineData("GPU utilization", SystemVoiceInfoKind.GpuUsage)]
    [InlineData("gpu load", SystemVoiceInfoKind.GpuUsage)]
    [InlineData("How much VRAM is in use?", SystemVoiceInfoKind.Vram)]
    [InlineData("VRAM usage", SystemVoiceInfoKind.Vram)]
    [InlineData("What's my VRAM usage?", SystemVoiceInfoKind.Vram)]
    [InlineData("How much GPU memory is used?", SystemVoiceInfoKind.Vram)]
    [InlineData("how much vram is used", SystemVoiceInfoKind.Vram)]
    [InlineData("gpu memory usage", SystemVoiceInfoKind.Vram)]
    [InlineData("What's using my CPU?", SystemVoiceInfoKind.TopCpu)]
    [InlineData("What is using my CPU?", SystemVoiceInfoKind.TopCpu)]
    [InlineData("Top processes", SystemVoiceInfoKind.TopCpu)]
    [InlineData("What's using the most CPU?", SystemVoiceInfoKind.TopCpu)]
    [InlineData("Which process is using CPU?", SystemVoiceInfoKind.TopCpu)]
    [InlineData("which process is using the most cpu", SystemVoiceInfoKind.TopCpu)]
    [InlineData("top cpu processes", SystemVoiceInfoKind.TopCpu)]
    [InlineData("what's eating my cpu", SystemVoiceInfoKind.TopCpu)]
    [InlineData("What's using my memory?", SystemVoiceInfoKind.TopMemory)]
    [InlineData("What is using my memory?", SystemVoiceInfoKind.TopMemory)]
    [InlineData("What's using my RAM?", SystemVoiceInfoKind.TopMemory)]
    [InlineData("Top memory processes", SystemVoiceInfoKind.TopMemory)]
    [InlineData("what's using the most memory", SystemVoiceInfoKind.TopMemory)]
    [InlineData("which process is using memory", SystemVoiceInfoKind.TopMemory)]
    [InlineData("what is using the most memory", SystemVoiceInfoKind.TopMemory)]
    [InlineData("How many processes are running?", SystemVoiceInfoKind.ProcessCount)]
    [InlineData("Process count", SystemVoiceInfoKind.ProcessCount)]
    [InlineData("How many processes?", SystemVoiceInfoKind.ProcessCount)]
    [InlineData("how many processes are there", SystemVoiceInfoKind.ProcessCount)]
    [InlineData("number of processes", SystemVoiceInfoKind.ProcessCount)]
    [InlineData("List my drives", SystemVoiceInfoKind.Drives)]
    [InlineData("How much space is left on all drives?", SystemVoiceInfoKind.Drives)]
    [InlineData("How much space is left on my drives?", SystemVoiceInfoKind.Drives)]
    [InlineData("How much free space do I have?", SystemVoiceInfoKind.Drives)]
    [InlineData("All drives free space", SystemVoiceInfoKind.Drives)]
    [InlineData("list all drives", SystemVoiceInfoKind.Drives)]
    [InlineData("show my drives", SystemVoiceInfoKind.Drives)]
    [InlineData("How much RAM do I have?", SystemVoiceInfoKind.Ram)]
    [InlineData("How much memory do I have?", SystemVoiceInfoKind.Ram)]
    [InlineData("Total RAM", SystemVoiceInfoKind.Ram)]
    [InlineData("How much RAM is installed?", SystemVoiceInfoKind.Ram)]
    [InlineData("how much memory is installed", SystemVoiceInfoKind.Ram)]
    [InlineData("ram size", SystemVoiceInfoKind.Ram)]
    [InlineData("What's my motherboard?", SystemVoiceInfoKind.Motherboard)]
    [InlineData("What motherboard do I have?", SystemVoiceInfoKind.Motherboard)]
    [InlineData("what is my motherboard", SystemVoiceInfoKind.Motherboard)]
    [InlineData("which motherboard do i have", SystemVoiceInfoKind.Motherboard)]
    [InlineData("motherboard", SystemVoiceInfoKind.Motherboard)]
    public void Aliases_MapToExpectedKind(string transcript, SystemVoiceInfoKind expected)
    {
        Assert.True(SystemVoiceInfoParser.TryParse(transcript, out var kind), "Expected a System voice readout: " + transcript);
        Assert.Equal(expected, kind);
    }

    [Theory]
    [InlineData("hey computer, what's my GPU?")]
    [InlineData("please list my drives")]
    [InlineData("can you what's using my CPU?")]
    public void WakeAndPoliteLeadIns_AreStripped(string transcript)
    {
        Assert.True(SystemVoiceInfoParser.TryParse(transcript, out _));
    }

    [Theory]
    [InlineData("what time is it")]
    [InlineData("what's the time")]
    [InlineData("what's the date")]
    [InlineData("how much disk space is left")]
    [InlineData("how much space is left")]
    [InlineData("free disk space")]
    [InlineData("disk space")]
    [InlineData("how much memory is free")]
    [InlineData("how much ram is free")]
    [InlineData("memory usage")]
    [InlineData("ram usage")]
    [InlineData("what's my ip")]
    [InlineData("system uptime")]
    [InlineData("battery level")]
    [InlineData("system status")]
    [InlineData("what cpu do i have")]
    [InlineData("what's my cpu")]
    [InlineData("cpu usage")]
    [InlineData("what's my cpu usage")]
    [InlineData("how much cpu is being used")]
    [InlineData("what version of windows")]
    [InlineData("what's my computer name")]
    [InlineData("how much disk space is left on d:")]
    [InlineData("d drive free space")]
    public void ExistingSystemInfoPhrases_KeepTheirHandler_AndAreNotMatchedHere(string transcript)
    {
        Assert.True(SystemCommandParser.TryParse(transcript, out var command));
        Assert.Equal(SystemCommandKind.SystemInfo, command!.Kind);
        Assert.False(SystemVoiceInfoParser.TryParse(transcript, out _));
    }

    [Theory]
    [InlineData("what's my brightness")]
    [InlineData("brightness up")]
    [InlineData("what's my screen resolution")]
    public void ExistingBrightnessAndDisplayCommands_KeepTheirHandler_AndAreNotMatchedHere(string transcript)
    {
        Assert.True(SystemCommandParser.TryParse(transcript, out _));
        Assert.False(SystemVoiceInfoParser.TryParse(transcript, out _));
    }

    [Theory]
    [InlineData("set a timer for 5 minutes")]
    [InlineData("timer status")]
    [InlineData("what is 12 times 8")]
    [InlineData("could you google 7zip")]
    [InlineData("youtube lofi beats")]
    [InlineData("open calculator")]
    [InlineData("open task manager")]
    [InlineData("take a screenshot")]
    [InlineData("lock")]
    [InlineData("play music")]
    [InlineData("volume up")]
    [InlineData("what's using my gpu")]
    [InlineData("gpu temperature")]
    [InlineData("list my scripts")]
    [InlineData("how much storage do i have")]
    [InlineData("top")]
    [InlineData("processes")]
    [InlineData("")]
    [InlineData(null)]
    public void OtherCommandsAndNearMisses_AreNotMatched(string? transcript)
    {
        Assert.False(SystemVoiceInfoParser.TryParse(transcript, out _));
    }

    [Theory]
    [InlineData("what's my gpu")]
    [InlineData("gpu usage")]
    [InlineData("how much vram is in use")]
    [InlineData("what's using my cpu")]
    [InlineData("what's using my memory")]
    [InlineData("how many processes are running")]
    [InlineData("list my drives")]
    [InlineData("how much ram do i have")]
    [InlineData("what's my motherboard")]
    public void NewReadouts_AreNotClaimedByTheOlderParsers(string transcript)
    {
        Assert.False(SystemCommandParser.TryParse(transcript, out _));
        Assert.False(TimerCommandParser.TryParse(transcript, out _));
        Assert.False(CalculatorCommandParser.TryParse(transcript, out _));
        Assert.False(WebSearchCommandParser.TryParse(transcript, out _));
        Assert.Equal(VoiceActionKind.Unmatched, VoiceCommandParser.Parse(transcript, TestSupport.Catalog).Kind);
    }
}
