using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class CalculatorServiceTests
{
    private static CalculatorResult Evaluate(string transcript)
    {
        Assert.True(CalculatorCommandParser.TryParse(transcript, out var command), "Expected a calculator command: " + transcript);
        return CalculatorService.Evaluate(command!);
    }

    private static CalculatorResult EvaluateExpression(string expression, bool allowBare = true)
        => CalculatorService.Evaluate(new CalculatorCommand(expression, allowBare));

    [Theory]
    [InlineData("what is 12 times 8", "12 × 8 = 96.")]
    [InlineData("what's 12 * 8", "12 × 8 = 96.")]
    [InlineData("what is 12 × 8", "12 × 8 = 96.")]
    [InlineData("how much is 25 plus 17", "25 + 17 = 42.")]
    [InlineData("what is 20% of 80", "20% of 80 = 16.")]
    [InlineData("what is 20 percent of 80", "20% of 80 = 16.")]
    [InlineData("what is 10 + 20% of 80", "10 + 20% of 80 = 26.")]
    [InlineData("what is 50% of 80 + 5", "50% of 80 + 5 = 45.")]
    [InlineData("what is 20% of (80 + 20)", "20% of (80 + 20) = 20.")]
    [InlineData("what is (20 + 30)% of 80", "(20 + 30)% of 80 = 40.")]
    [InlineData("what is 20% of 80%", "20% of 80% = 0.16.")]
    [InlineData("what is 12.5% of 80", "12.5% of 80 = 10.")]
    [InlineData("calculate (12 + 8) * 3", "(12 + 8) × 3 = 60.")]
    [InlineData("calculate (12+8)*3", "(12 + 8) × 3 = 60.")]
    [InlineData("what's 15 divided by 4", "15 ÷ 4 = 3.75.")]
    [InlineData("what is 2.5 plus 1.25", "2.5 + 1.25 = 3.75.")]
    [InlineData("what is 10 minus 3", "10 - 3 = 7.")]
    [InlineData("what is 6 x 7", "6 × 7 = 42.")]
    [InlineData("what's 90 / 3", "90 ÷ 3 = 30.")]
    [InlineData("what is 2 + 3 * 4", "2 + 3 × 4 = 14.")]
    [InlineData("what is (2 + 3) * 4", "(2 + 3) × 4 = 20.")]
    [InlineData("what is 2 * (3 + 4)", "2 × (3 + 4) = 14.")]
    [InlineData("what is 12 + 8 * 3", "12 + 8 × 3 = 36.")]
    [InlineData("what is 8 / 4 / 2", "8 ÷ 4 ÷ 2 = 1.")]
    [InlineData("what is 8 / (4 / 2)", "8 ÷ (4 ÷ 2) = 4.")]
    [InlineData("what is 10 - 4 - 2", "10 - 4 - 2 = 4.")]
    [InlineData("what is 10 - (4 - 2)", "10 - (4 - 2) = 8.")]
    [InlineData("what is -5 + 3", "-5 + 3 = -2.")]
    [InlineData("what is 10 - 15", "10 - 15 = -5.")]
    [InlineData("what is 2 * -3", "2 × -3 = -6.")]
    [InlineData("what is -(2 + 3)", "-(2 + 3) = -5.")]
    [InlineData("what is 12 multiplied by 8", "12 × 8 = 96.")]
    [InlineData("what is 12 over 4", "12 ÷ 4 = 3.")]
    [InlineData("what is 1,000 plus 5", "1000 + 5 = 1005.")]
    [InlineData("what is 1 / 8", "1 ÷ 8 = 0.125.")]
    [InlineData("what is 1 / 3", "1 ÷ 3 = 0.3333.")]
    [InlineData("what is 2 / 3", "2 ÷ 3 = 0.6667.")]
    [InlineData("what is 1 / 7", "1 ÷ 7 = 0.1429.")]
    [InlineData("what is 100 / 3", "100 ÷ 3 = 33.3333.")]
    [InlineData("what is 10 / 4", "10 ÷ 4 = 2.5.")]
    [InlineData("what is 0.1 + 0.2", "0.1 + 0.2 = 0.3.")]
    [InlineData("what is 1.5 * 2", "1.5 × 2 = 3.")]
    [InlineData("what is 12-8", "12 - 8 = 4.")]
    [InlineData("what is 2 + + 3", "2 + 3 = 5.")]
    [InlineData("what is 2 + -3", "2 + -3 = -1.")]
    [InlineData("what is ((2 + 3)) * 4", "(2 + 3) × 4 = 20.")]
    [InlineData("what is 0 * 5", "0 × 5 = 0.")]
    [InlineData("what is 5 - 5", "5 - 5 = 0.")]
    public void ArithmeticPhrases_EvaluateWithExpectedWording(string transcript, string expected)
    {
        var result = Evaluate(transcript);
        Assert.True(result.Success);
        Assert.Equal(expected, result.Message);
    }

    [Theory]
    [InlineData("calculate 5", "5.")]
    [InlineData("calculate -5", "-5.")]
    [InlineData("calculate the value of 5", "5.")]
    [InlineData("calculate 20%", "20% = 0.2.")]
    [InlineData("calculate 1.2500", "1.25.")]
    public void ExplicitCalculatorVerb_BareOrPercentOnly_IsAllowed(string transcript, string expected)
    {
        var result = Evaluate(transcript);
        Assert.True(result.Success);
        Assert.Equal(expected, result.Message);
    }

    [Theory]
    [InlineData("what is 10 / 0")]
    [InlineData("what is 0 / 0")]
    [InlineData("what is 10 / (2 - 2)")]
    [InlineData("what is 1 / 0 + 5")]
    [InlineData("what is 5 / (1 - 1) * 2")]
    [InlineData("calculate 1 / (3 - 3)")]
    public void DivisionByZero_AnswersWithClearMessage(string transcript)
    {
        var result = Evaluate(transcript);
        Assert.False(result.Success);
        Assert.Equal("I can't divide by zero.", result.Message);
    }

    [Theory]
    [InlineData("what is 12 +")]
    [InlineData("what is 12 times")]
    [InlineData("what is (12 + 8")]
    [InlineData("what is 12 + 8)")]
    [InlineData("what is 12 + * 8")]
    [InlineData("what is 12 + 8 9")]
    [InlineData("what is 2 + 3 extra")]
    [InlineData("what is 5 of 8")]
    [InlineData("calculate 12 + extra")]
    [InlineData("what is () + 1")]
    [InlineData("what is 1..2 + 3")]
    [InlineData("what is 2(3 + 4)")]
    [InlineData("what is 79228162514264337593543950335 + 1")]
    [InlineData("what is 999999999999999999999999999999 * 2")]
    public void InvalidExpressionsAndOverflow_AnswerWithGenericMessage(string transcript)
    {
        var result = Evaluate(transcript);
        Assert.False(result.Success);
        Assert.Equal("I couldn't work out that calculation.", result.Message);
    }

    [Fact]
    public void DeeplyNestedParentheses_AreRejected()
    {
        var deep = "what is " + new string('(', 30) + "1 + 2" + new string(')', 30);
        Assert.True(CalculatorCommandParser.TryParse(deep, out var command));
        var result = CalculatorService.Evaluate(command!);
        Assert.False(result.Success);
        Assert.Equal("I couldn't work out that calculation.", result.Message);
    }

    [Fact]
    public void ModeratelyNestedParentheses_AreAccepted()
    {
        var nested = "what is " + new string('(', 20) + "1 + 2" + new string(')', 20);
        var result = Evaluate(nested);
        Assert.True(result.Success);
        Assert.EndsWith(" = 3.", result.Message);
    }

    [Fact]
    public void ExpressionsLongerThan80Characters_AreRejected()
    {
        var expression = string.Concat(System.Linq.Enumerable.Repeat("1 + ", 21)) + "1";
        Assert.True(expression.Length > CalculatorCommandParser.MaxExpressionLength);
        var result = EvaluateExpression(expression);
        Assert.False(result.Success);
        Assert.Equal("I couldn't work out that calculation.", result.Message);
    }

    [Fact]
    public void ExpressionAtTheLengthLimit_IsAccepted()
    {
        var expression = string.Concat(System.Linq.Enumerable.Repeat("1 + ", 19)) + "1";
        Assert.True(expression.Length <= CalculatorCommandParser.MaxExpressionLength);
        var result = EvaluateExpression(expression);
        Assert.True(result.Success);
        Assert.Equal("20.", result.Message.Substring(result.Message.Length - 3));
    }

    [Theory]
    [InlineData(96, "96")]
    [InlineData(16, "16")]
    [InlineData(3.75, "3.75")]
    [InlineData(-3.75, "-3.75")]
    [InlineData(0, "0")]
    [InlineData(1.2000, "1.2")]
    [InlineData(0.333333, "0.3333")]
    [InlineData(0.666666, "0.6667")]
    [InlineData(0.00004, "0")]
    [InlineData(-0.00001, "0")]
    public void FormatNumber_IsInvariantTrimmedAndUpToFourPlaces(decimal value, string expected)
    {
        Assert.Equal(expected, CalculatorService.FormatNumber(value));
    }

    [Fact]
    public void NullCommand_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => CalculatorService.Evaluate(null!));
    }
}
