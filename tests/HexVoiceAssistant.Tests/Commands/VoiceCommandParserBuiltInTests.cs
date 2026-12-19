using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class VoiceCommandParserBuiltInTests
{
    private static VoiceAction Parse(string? transcript) => VoiceCommandParser.Parse(transcript, TestSupport.Catalog);

    private static void AssertKind(VoiceActionKind expected, string? transcript)
    {
        var action = Parse(transcript);
        Assert.Equal(expected, action.Kind);
        Assert.Null(action.App);
    }

    [Fact]
    public void Parse_NullCatalog_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => VoiceCommandParser.Parse("open chrome", null!));
    }

    [Theory]
    [InlineData("show desktop")]
    [InlineData("Show desktop.")]
    [InlineData("go to desktop")]
    [InlineData("display desktop")]
    [InlineData("hide all windows")]
    [InlineData("show me the desktop")]
    [InlineData("Can you show me the desktop please?")]
    [InlineData("Hey Computer, show desktop")]
    public void Parse_ShowDesktop(string transcript) => AssertKind(VoiceActionKind.ShowDesktop, transcript);

    [Theory]
    [InlineData("Minimize all.")]
    [InlineData("minimize all")]
    [InlineData("minimise all the apps")]
    [InlineData("minimize all the apps")]
    [InlineData("minimize all apps")]
    [InlineData("minimize all windows")]
    [InlineData("minimise all the windows")]
    [InlineData("minimize everything")]
    [InlineData("minimise everything")]
    [InlineData("Can you minimize all apps please?")]
    [InlineData("Hey Computer, minimise all the apps.")]
    public void Parse_MinimizeAll(string transcript) => AssertKind(VoiceActionKind.MinimizeAll, transcript);

    [Theory]
    [InlineData("restore all apps")]
    [InlineData("restore all the apps")]
    [InlineData("restore all windows")]
    [InlineData("restore all the windows")]
    [InlineData("undo show desktop")]
    [InlineData("bring all windows back")]
    [InlineData("Can you restore all apps please?")]
    [InlineData("Hey Computer, restore all the apps.")]
    public void Parse_RestoreAll(string transcript) => AssertKind(VoiceActionKind.RestoreAll, transcript);

    [Theory]
    [InlineData("minimise this window")]
    [InlineData("minimize this window")]
    [InlineData("minimize current window")]
    [InlineData("minimise current window")]
    [InlineData("hide this window")]
    [InlineData("hide current window")]
    [InlineData("hide active window")]
    [InlineData("minimize active window")]
    [InlineData("Can you minimize this window please?")]
    [InlineData("Hey Computer, hide active window.")]
    public void Parse_MinimizeActiveWindow(string transcript) => AssertKind(VoiceActionKind.MinimizeActiveWindow, transcript);

    [Theory]
    [InlineData("lock computer")]
    [InlineData("lock my computer")]
    [InlineData("lock pc")]
    [InlineData("lock my pc")]
    [InlineData("lock windows")]
    [InlineData("Can you lock my computer?")]
    [InlineData("Lock my computer please.")]
    [InlineData("Hey Computer, lock PC.")]
    public void Parse_LockComputer(string transcript) => AssertKind(VoiceActionKind.LockComputer, transcript);

    [Theory]
    [InlineData("open downloads")]
    [InlineData("open my downloads")]
    [InlineData("downloads")]
    [InlineData("my downloads")]
    [InlineData("downloads folder")]
    [InlineData("open downloads folder")]
    [InlineData("open my downloads folder")]
    [InlineData("open the downloads folder")]
    [InlineData("my downloads folder")]
    [InlineData("Can you open my downloads folder please?")]
    [InlineData("Hey Computer, open downloads.")]
    public void Parse_OpenDownloads(string transcript) => AssertKind(VoiceActionKind.OpenDownloads, transcript);

    [Theory]
    [InlineData("open file explorer")]
    [InlineData("file explorer")]
    [InlineData("explorer")]
    [InlineData("open explorer")]
    [InlineData("my files")]
    [InlineData("open my files")]
    [InlineData("Can you open File Explorer?")]
    [InlineData("Hey Computer, open explorer.")]
    public void Parse_OpenFileExplorer(string transcript) => AssertKind(VoiceActionKind.OpenFileExplorer, transcript);

    [Theory]
    [InlineData("open task manager")]
    [InlineData("task manager")]
    [InlineData("open taskmanager")]
    [InlineData("taskmanager")]
    [InlineData("Can you open Task Manager?")]
    [InlineData("Hey Computer, open task manager.")]
    public void Parse_OpenTaskManager(string transcript) => AssertKind(VoiceActionKind.OpenTaskManager, transcript);

    [Theory]
    [InlineData("open settings")]
    [InlineData("settings")]
    [InlineData("windows settings")]
    [InlineData("open windows settings")]
    [InlineData("Can you open Settings?")]
    [InlineData("Open settings please.")]
    public void Parse_OpenSettings(string transcript) => AssertKind(VoiceActionKind.OpenSettings, transcript);

    [Theory]
    [InlineData("cancel")]
    [InlineData("Cancel.")]
    [InlineData("never mind")]
    [InlineData("Never mind.")]
    [InlineData("nevermind")]
    [InlineData("stop")]
    [InlineData("Stop!")]
    [InlineData("cancel that")]
    [InlineData("forget it")]
    [InlineData("Can you cancel?")]
    [InlineData("cancel please")]
    [InlineData("Hey Computer, never mind.")]
    public void Parse_Cancel(string transcript) => AssertKind(VoiceActionKind.Cancel, transcript);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    [InlineData("...")]
    [InlineData("  , ; ! ?  ")]
    public void Parse_Empty(string? transcript) => AssertKind(VoiceActionKind.Empty, transcript);

    [Theory]
    [InlineData("open task manager", VoiceActionKind.OpenTaskManager)]
    [InlineData("open taskmanager", VoiceActionKind.OpenTaskManager)]
    [InlineData("open settings", VoiceActionKind.OpenSettings)]
    [InlineData("open windows settings", VoiceActionKind.OpenSettings)]
    [InlineData("open file explorer", VoiceActionKind.OpenFileExplorer)]
    [InlineData("open explorer", VoiceActionKind.OpenFileExplorer)]
    [InlineData("open downloads", VoiceActionKind.OpenDownloads)]
    [InlineData("open my downloads folder", VoiceActionKind.OpenDownloads)]
    [InlineData("Can you open file explorer please?", VoiceActionKind.OpenFileExplorer)]
    [InlineData("Hey Computer, open downloads folder.", VoiceActionKind.OpenDownloads)]
    public void Parse_BuiltInActionsTakePrecedenceOverApplications(string transcript, VoiceActionKind expected)
    {
        var action = Parse(transcript);
        Assert.Equal(expected, action.Kind);
        Assert.Null(action.App);
    }

    [Theory]
    [InlineData("tell me a joke")]
    [InlineData("what time is it")]
    [InlineData("how are you")]
    [InlineData("do something")]
    [InlineData("hello world")]
    [InlineData("open")]
    [InlineData("close")]
    [InlineData("launch")]
    [InlineData("shut down")]
    public void Parse_UnrecognizedUtterance_IsUnmatched(string transcript) => AssertKind(VoiceActionKind.Unmatched, transcript);
}
