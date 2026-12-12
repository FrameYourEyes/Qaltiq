using Qaltiq.Core;

namespace Qaltiq.Core.Tests;

public sealed class ToolsTests
{
    [Theory]
    [InlineData(NumericBase.Hex, "FF")]
    [InlineData(NumericBase.Binary, "11111111")]
    [InlineData(NumericBase.Octal, "377")]
    public void ConvertsBases(NumericBase numericBase, string expected)
    {
        var raw = Programmer.Parse("255", NumericBase.Decimal, 8, false);
        Assert.Equal(expected, Programmer.Format(raw, numericBase, 8, false));
        Assert.Equal(raw, Programmer.Parse(expected, numericBase, 8, false));
    }

    [Fact]
    public void RespectsWordSizeAndSignedShifts()
    {
        Assert.Throws<OverflowException>(() => Programmer.Parse("256", NumericBase.Decimal, 8, false));
        Assert.Throws<OverflowException>(() => Programmer.Parse("128", NumericBase.Decimal, 8, true));
        Assert.Throws<OverflowException>(() => Programmer.Apply(BitOperation.Left, 128, 1, 8, false));
        Assert.Throws<OverflowException>(() => Programmer.Apply(BitOperation.Left, 64, 1, 8, true));
        Assert.Throws<OverflowException>(() => Programmer.Apply(BitOperation.Right, 1, 64, 64, false));
        Assert.Equal(ulong.MaxValue, Programmer.Parse("FFFFFFFFFFFFFFFF", NumericBase.Hex, 64, true));
        Assert.Equal("-1", Programmer.Format(ulong.MaxValue, NumericBase.Decimal, 64, true));
        Assert.Equal(192UL, Programmer.Apply(BitOperation.Right, 128, 1, 8, true));
        Assert.Equal(64UL, Programmer.Apply(BitOperation.Right, 128, 1, 8, false));
        Assert.Equal(254UL, Programmer.Apply(BitOperation.Nand, 3, 5, 8, false));
        Assert.Equal(248UL, Programmer.Apply(BitOperation.Nor, 3, 5, 8, false));
        Assert.Equal(0UL, Programmer.Apply(BitOperation.Not, 255, 0, 8, false));
    }

    [Theory]
    [InlineData("length", "km", "m", 1, 1000)]
    [InlineData("temperature", "°C", "°F", 0, 32)]
    [InlineData("temperature", "°F", "°C", 32, 0)]
    [InlineData("temperature", "°F", "°C", -40, -40)]
    [InlineData("data", "MiB", "B", 1, 1048576)]
    [InlineData("fuel", "L/100 km", "km/L", 5, 20)]
    public void ConvertsUnits(string category, string from, string to, int value, int expected)
    {
        var units = Conversions.Categories.Single(c => c.Id == category);
        Assert.Equal(expected, Conversions.Convert(value, units, units.Units.Single(u => u.Symbol == from), units.Units.Single(u => u.Symbol == to)));
    }

    [Fact]
    public void ChecksConversionDomains()
    {
        var temperature = Conversions.Categories.Single(c => c.Id == "temperature");
        Assert.Throws<ArithmeticException>(() => Conversions.Convert(-300, temperature, temperature.Units[0], temperature.Units[1]));
        var fuel = Conversions.Categories.Single(c => c.Id == "fuel");
        Assert.Throws<ArithmeticException>(() => Conversions.Convert(0, fuel, fuel.Units[0], fuel.Units[1]));
    }

    [Fact]
    public void HandlesLeapDaysEndOfMonthAndSignedDifference()
    {
        Assert.Equal(new DateOnly(2024, 2, 29), DateMath.Shift(new(2024, 1, 31), 1, CalendarUnit.Months));
        Assert.Equal(new DateOnly(2025, 2, 28), DateMath.Shift(new(2024, 2, 29), 1, CalendarUnit.Years));
        Assert.Equal(new DateDifference(365, 1, 0, 0), DateMath.Between(new(2024, 2, 29), new(2025, 2, 28)));
        Assert.Equal(new DateDifference(-2, 0, 0, -2), DateMath.Between(new(2024, 3, 1), new(2024, 2, 28)));
        Assert.Throws<ArgumentOutOfRangeException>(() => DateMath.Shift(DateOnly.MaxValue, 1, CalendarUnit.Days));
    }

    [Fact]
    public void SamplesCurvesAndRejectsAnAsymptoteAsARoot()
    {
        var plot = GraphMath.Sample("1/x", -2, 2, 4, 63);
        Assert.Contains(plot.Points, point => point is null);
        Assert.True(double.IsNaN(GraphMath.At("sqrt(x)", -1)));
        Assert.Empty(GraphMath.Find(["1/(x-.025)"], -1, 1, 61));
        Assert.Contains(GraphMath.Find(["x^2-2", "x"], -2, 3),
            point => point.Second is null && Math.Abs(point.X - Math.Sqrt(2)) < 1e-6);
        Assert.Contains(GraphMath.Find(["x^2-2", "x"], -2, 3),
            point => point.Second.HasValue && Math.Abs(point.X - 2) < 1e-6 && Math.Abs(point.Y - 2) < 1e-6);
    }

    [Fact]
    public void NormalizesShortcutsAndRejectsConflicts()
    {
        var keys = new Shortcuts().Values();
        keys[0] = " ctrl+shift+f5 ";
        Assert.True(Shortcuts.TryCreate(keys, out var validated));
        Assert.Equal("Ctrl+Shift+F5", validated!.History);
        keys[1] = "CTRL+SHIFT+f5";
        Assert.False(Shortcuts.TryCreate(keys, out _));
        keys[1] = "Ctrl+C";
        Assert.False(Shortcuts.TryCreate(keys, out _));
    }
}
