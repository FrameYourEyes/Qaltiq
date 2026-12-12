using System.Globalization;
using Qaltiq.Core;

namespace Qaltiq.Core.Tests;

public sealed class CalculatorTests
{
    [Theory]
    [InlineData("2 + 2", "4")]
    [InlineData("0.1 + 0.2", "0.3")]
    [InlineData("0,1 + 0.2", "0.3")]
    [InlineData("2 + 3 × 4", "14")]
    [InlineData("(2 + 3) × 4", "20")]
    [InlineData("2^8", "256")]
    [InlineData("√144", "12")]
    [InlineData("5!", "120")]
    [InlineData("0!", "1")]
    [InlineData("sin(30°)", "0.5")]
    [InlineData("ln(1)", "0")]
    [InlineData("log10(1000)", "3")]
    [InlineData("2^3^2", "512")]
    [InlineData("−2^2", "-4")]
    [InlineData("2^-2", "0.25")]
    [InlineData("8÷4÷2", "1")]
    [InlineData("2(3+4)(2-1)", "14")]
    [InlineData("2sin(30)", "1")]
    [InlineData("200+10%", "220")]
    [InlineData("200−10%", "180")]
    [InlineData("200×10%", "20")]
    [InlineData("200÷10%", "2000")]
    [InlineData("200+10%+10%", "242")]
    [InlineData("10 mod 3", "1")]
    [InlineData("frac(1;4)", "0.25")]
    [InlineData("log(81;3)", "4")]
    [InlineData("root(-27;3)", "-3")]
    [InlineData("npr(5;2)", "20")]
    [InlineData("ncr(5;2)", "10")]
    [InlineData("round(2.5)", "2")]
    [InlineData("floor(-1e-40)", "-1")]
    [InlineData("1.2e3", "1200")]
    [InlineData("123456789012345678901234567890+1", "123456789012345678901234567891")]
    [InlineData("30!", "265252859812191058636308480000000")]
    [InlineData("1²+inv(4)", "1.25")]
    public void Evaluates(string expression, string expected) => Assert.Equal(expected, Calculator.Evaluate(expression).Value);

    [Theory]
    [InlineData("2/0", "zero")]
    [InlineData("sqrt(-1)", "domain")]
    [InlineData("ln(0)", "domain")]
    [InlineData("tan(90)", "domain")]
    [InlineData("atanh(1)", "domain")]
    [InlineData("(-1)!", "domain")]
    [InlineData("ncr(3;4)", "domain")]
    [InlineData("2+(3", "parenthesis")]
    [InlineData("2 +", "syntax")]
    [InlineData("calc.exe", "name")]
    [InlineData("12\0+8", "syntax")]
    [InlineData("log(2)", "arguments")]
    [InlineData("1001!", "limit")]
    [InlineData("1e500", "range")]
    [InlineData("1e-500", "range")]
    [InlineData("1e-300 * 1e-100", "range")]
    public void ReportsFailure(string expression, string expected)
    {
        var result = Calculator.Evaluate(expression);
        Assert.False(result.Success);
        Assert.Equal(expected, result.Error);
    }

    [Fact]
    public void RespectsAnglePrecisionAndCulture()
    {
        Assert.Equal("1", Calculator.Evaluate("sin(pi/2)", new(AngleUnit.Rad)).Value);
        Assert.Equal("1", Calculator.Evaluate("sin(100)", new(AngleUnit.Grad)).Value);
        Assert.Equal("30", Calculator.Evaluate("asin(0.5)").Value);
        Assert.Equal("3.142", Calculator.Evaluate("pi", new(Precision: 4)).Value);
        Assert.Equal("0.5", Calculator.Evaluate("sin(30°)", new(AngleUnit.Rad)).Value);
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Assert.Equal("0.15", Calculator.Evaluate("0,1 + .05").Value);
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    [Fact]
    public void RepeatsTheEvaluatedRootOperand()
    {
        var outcome = Calculator.Evaluate("200 + 10%");
        Assert.Equal("+(20)", outcome.RepeatSuffix);
        Assert.Equal("240", Calculator.Evaluate(outcome.RawValue + outcome.RepeatSuffix).Value);
        Assert.Equal("+(12)", Calculator.Evaluate("2 + 3*4").RepeatSuffix);
    }

    [Fact]
    public void ReproducesSavedRandomDraws()
    {
        const string expression = "rand()+rand()";
        Assert.Equal(Calculator.Evaluate(expression, new(RandomSeed: 42)), Calculator.Evaluate(expression, new(RandomSeed: 42)));
        Assert.NotEqual(Calculator.Evaluate(expression, new(RandomSeed: 2)).Value, Calculator.Evaluate(expression, new(RandomSeed: 5)).Value);
        Assert.InRange(double.Parse(Calculator.Evaluate("rand()", new(RandomSeed: 0)).RawValue!, CultureInfo.InvariantCulture), 0, 1);
    }

    [Fact]
    public void BoundsLengthDepthAndHonorsCancellation()
    {
        Assert.Equal("limit", Calculator.Evaluate(new string('1', 4097)).Error);
        Assert.Equal("limit", Calculator.Evaluate(new string('(', 64) + "0" + new string(')', 64)).Error);
        Assert.Throws<OperationCanceledException>(() => Calculator.Evaluate("1000!", cancellationToken: new(true)));
    }
}
