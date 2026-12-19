using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class HexIndicatorGuardTests
{
    [Theory]
    [InlineData("top")]
    [InlineData("bottom")]
    [InlineData("hidden")]
    public void ParseIndicatorPosition_ReadsTheDocumentedChoices(string value)
    {
        var json = "{\"version\":6,\"status\":\"settings\",\"settings\":[{\"key\":\"indicator_position\",\"value\":\"" + value + "\",\"kind\":\"choice\",\"choices\":[\"top\",\"bottom\",\"hidden\"],\"writable\":true}]}";
        Assert.Equal(value, HexIndicatorGuard.ParseIndicatorPosition(json));
    }

    [Fact]
    public void ParseIndicatorPosition_RejectsInvalidOrForeignDocuments()
    {
        Assert.Null(HexIndicatorGuard.ParseIndicatorPosition(""));
        Assert.Null(HexIndicatorGuard.ParseIndicatorPosition("not json"));
        Assert.Null(HexIndicatorGuard.ParseIndicatorPosition("{\"settings\":[]}"));
        Assert.Null(HexIndicatorGuard.ParseIndicatorPosition("{\"settings\":[{\"key\":\"indicator_position\",\"value\":\"left\"}]}"));
        Assert.Null(HexIndicatorGuard.ParseIndicatorPosition("{\"settings\":[{\"key\":\"microphone\",\"value\":\"top\"}]}"));
    }
}
