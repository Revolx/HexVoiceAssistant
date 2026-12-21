using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class CalculatorCommandParserTests
{
    private static CalculatorCommand Parse(string transcript)
    {
        Assert.True(CalculatorCommandParser.TryParse(transcript, out var command), "Expected a calculator command: " + transcript);
        return command!;
    }

    [Theory]
    [InlineData("calculate 12 times 8", "12 * 8")]
    [InlineData("what is 12 times 8", "12 * 8")]
    [InlineData("what's 12 * 8", "12 * 8")]
    [InlineData("whats 12 * 8", "12 * 8")]
    [InlineData("how much is 25 plus 17", "25 + 17")]
    [InlineData("what is 20% of 80", "20% of 80")]
    [InlineData("what is 20 percent of 80", "20 % of 80")]
    [InlineData("what is 20 per cent of 80", "20 % of 80")]
    [InlineData("calculate (12 + 8) * 3", "(12 + 8) * 3")]
    [InlineData("what's 15 divided by 4", "15 / 4")]
    [InlineData("what is 2.5 plus 1.25", "2.5 + 1.25")]
    [InlineData("what is 10 minus 3", "10 - 3")]
    [InlineData("what is 6 x 7", "6 * 7")]
    [InlineData("what's 90 / 3", "90 / 3")]
    [InlineData("what is 12 multiplied by 8", "12 * 8")]
    [InlineData("what is 12 over 4", "12 / 4")]
    [InlineData("what is 12 \u00D7 8", "12 * 8")]
    [InlineData("what is 15 \u00F7 4", "15 / 4")]
    [InlineData("what is 12 times 8?", "12 * 8")]
    [InlineData("what's 12 * 8 please", "12 * 8")]
    [InlineData("hey computer, what is 12 times 8", "12 * 8")]
    [InlineData("can you calculate 2 + 2", "2 + 2")]
    [InlineData("please calculate 2 + 2", "2 + 2")]
    [InlineData("calculate the value of (12+8)*3", "(12+8)*3")]
    [InlineData("what is the value of 2 + 3", "2 + 3")]
    [InlineData("compute 9 - 4", "9 - 4")]
    [InlineData("work out 7 * 6", "7 * 6")]
    [InlineData("12 times 8", "12 * 8")]
    [InlineData("20% of 80", "20% of 80")]
    [InlineData("(12+8)*3", "(12+8)*3")]
    [InlineData("what is 1,000 plus 5", "1000 + 5")]
    [InlineData("what is -5 + 3", "-5 + 3")]
    [InlineData("what is 12+8", "12+8")]
    [InlineData("what is 12 * 8?", "12 * 8")]
    public void MathPhrases_NormalizeToSymbolicExpression(string transcript, string expectedExpression)
    {
        Assert.Equal(expectedExpression, Parse(transcript).Expression);
    }

    [Fact]
    public void ImplicitPrefixes_DoNotAllowBareNumbers()
    {
        Assert.False(Parse("what is 12 times 8").AllowBare);
        Assert.False(Parse("how much is 25 plus 17").AllowBare);
        Assert.False(Parse("12 times 8").AllowBare);
    }

    [Theory]
    [InlineData("calculate 5")]
    [InlineData("calculate -5")]
    [InlineData("calculate the value of 5")]
    [InlineData("compute 3")]
    [InlineData("work out 3")]
    public void ExplicitCalculatorVerb_AllowsBareNumbers(string transcript)
    {
        var command = Parse(transcript);
        Assert.True(command.AllowBare);
    }

    [Theory]
    [InlineData("what is 5")]
    [InlineData("how much is 5")]
    [InlineData("what is -5")]
    [InlineData("what is 20%")]
    [InlineData("5")]
    [InlineData("what is my ip")]
    [InlineData("what is my ip address")]
    [InlineData("what is the date")]
    [InlineData("what's the date")]
    [InlineData("what is today's date")]
    [InlineData("what time is it")]
    [InlineData("what is the time")]
    [InlineData("what is the weather")]
    [InlineData("what is love")]
    [InlineData("what is the value of life")]
    [InlineData("how much disk space is left")]
    [InlineData("how much memory is free")]
    [InlineData("what is the battery level")]
    [InlineData("open calculator")]
    [InlineData("launch calculator")]
    [InlineData("close calculator")]
    [InlineData("open calculator app")]
    [InlineData("calculate")]
    [InlineData("compute")]
    [InlineData("what is")]
    [InlineData("what is 12 apples")]
    [InlineData("google 12 times 8")]
    [InlineData("youtube 2 + 2")]
    [InlineData("stop")]
    [InlineData("")]
    [InlineData(null)]
    public void InfoPhrases_NonMath_AndInvalidStarts_AreNotIntercepted(string? transcript)
    {
        Assert.False(CalculatorCommandParser.TryParse(transcript, out var command));
    }

    [Theory]
    [InlineData("what is 12 +")]
    [InlineData("what is 12 times")]
    [InlineData("what is (12 + 8")]
    [InlineData("what is 12 + + 8")]
    [InlineData("calculate 12 + extra")]
    [InlineData("what is 12 + 8 9")]
    [InlineData("calculate 5 of 8")]
    public void CalculatorIntentWithBadExpression_StillParsesForAClearErrorMessage(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(transcript.Contains("calculate") == true, command.AllowBare);
    }
}
