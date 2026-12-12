namespace Qaltiq.Core;

public sealed record Unit(string Symbol, decimal Scale, decimal Offset = 0, bool Reciprocal = false)
{
    public override string ToString() => Symbol;
}
public sealed record UnitCategory(string Id, IReadOnlyList<Unit> Units);

public static class Conversions
{
    public static IReadOnlyList<UnitCategory> Categories { get; } =
    [
        new("length", [new("mm", .001m), new("cm", .01m), new("m", 1m), new("km", 1000m), new("in", .0254m),
            new("ft", .3048m), new("yd", .9144m), new("mi", 1609.344m), new("nmi", 1852m)]),
        new("mass", [new("mg", .000001m), new("g", .001m), new("kg", 1m), new("t", 1000m), new("lb", .45359237m), new("oz", .028349523125m)]),
        new("temperature", [new("°C", 1m, 273.15m), new("°F", 5m / 9m, 459.67m), new("K", 1m)]),
        new("area", [new("cm²", .0001m), new("m²", 1m), new("km²", 1000000m), new("ha", 10000m), new("ft²", .09290304m)]),
        new("volume", [new("mL", .001m), new("L", 1m), new("m³", 1000m), new("fl oz US", .0295735295625m), new("gal US", 3.785411784m)]),
        new("speed", [new("m/s", 1m), new("km/h", 1m / 3.6m), new("mph", .44704m), new("kn", 1852m / 3600m)]),
        new("time", [new("ms", .001m), new("s", 1m), new("min", 60m), new("h", 3600m), new("d", 86400m), new("wk", 604800m)]),
        new("energy", [new("J", 1m), new("kJ", 1000m), new("kWh", 3600000m), new("kcal", 4184m)]),
        new("power", [new("W", 1m), new("kW", 1000m), new("MW", 1000000m), new("hp", 745.69987158227022m)]),
        new("pressure", [new("Pa", 1m), new("hPa", 100m), new("bar", 100000m), new("atm", 101325m), new("psi", 6894.757293168m)]),
        new("frequency", [new("Hz", 1m), new("kHz", 1000m), new("MHz", 1000000m), new("GHz", 1000000000m), new("rpm", 1m / 60m)]),
        new("angle", [new("°", 1m), new("rad", 180m / 3.1415926535897932384626433833m), new("grad", .9m), new("turn", 360m)]),
        new("data", [new("bit", .125m), new("B", 1m), new("kB", 1000m), new("MB", 1000000m), new("GB", 1000000000m),
            new("TB", 1000000000000m), new("KiB", 1024m), new("MiB", 1048576m), new("GiB", 1073741824m), new("TiB", 1099511627776m)]),
        new("fuel", [new("L/100 km", 1m), new("km/L", 100m, Reciprocal: true),
            new("mpg US", 235.21458333333333333333333333m, Reciprocal: true),
            new("mpg UK", 282.480936331822m, Reciprocal: true)])
    ];

    public static decimal Convert(decimal value, UnitCategory category, Unit from, Unit to)
    {
        if (!category.Units.Contains(from) || !category.Units.Contains(to)) throw new ArgumentException("unit");
        if (category.Id == "fuel" && value <= 0) throw new ArithmeticException("domain");
        var normalized = category.Id == "temperature" && from.Symbol == "°F"
            ? (value - 32m) * 5m / 9m + 273.15m
            : from.Reciprocal ? from.Scale / value : (value + from.Offset) * from.Scale;
        if (category.Id == "temperature" && normalized < 0) throw new ArithmeticException("domain");
        if (from == to) return value;
        if (category.Id == "temperature")
        {
            // Fixed-point rational form avoids tiny division residue at exact reference temperatures.
            if (to.Symbol == "°F") return (normalized - 273.15m) * 9m / 5m + 32m;
        }
        return to.Reciprocal ? to.Scale / normalized : normalized / to.Scale - to.Offset;
    }
}
