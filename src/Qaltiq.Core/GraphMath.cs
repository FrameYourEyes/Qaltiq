using System.Globalization;

namespace Qaltiq.Core;

public readonly record struct PlotPoint(double X, double Y);
public sealed record PlotSeries(string Expression, IReadOnlyList<PlotPoint?> Points);
public sealed record PlotSolution(double X, double Y, int First, int? Second);

public static class GraphMath
{
    public static double At(string expression, double x)
    {
        var result = Calculator.Evaluate(expression, new(AngleUnit.Rad, 17), variable: x);
        return double.TryParse(result.RawValue, CultureInfo.InvariantCulture, out var y) && double.IsFinite(y) ? y : double.NaN;
    }

    public static PlotSeries Sample(string expression, double left, double right, double visibleHeight, int samples = 320,
        CancellationToken cancellationToken = default)
    {
        Check(left, right, samples);
        if (!double.IsFinite(visibleHeight) || visibleHeight <= 0) throw new ArgumentOutOfRangeException(nameof(visibleHeight));
        var points = new List<PlotPoint?>(samples + 1);
        PlotPoint? previous = null;
        for (var index = 0; index <= samples; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var x = left + (right - left) * index / samples;
            var y = At(expression, x);
            if (!double.IsFinite(y)) { points.Add(null); previous = null; continue; }

            if (previous is { } p && Math.Abs(p.Y - y) > visibleHeight * .45)
            {
                var midpoint = At(expression, p.X + (x - p.X) / 2);
                var linear = p.Y / 2 + y / 2;
                if (!double.IsFinite(midpoint) || Math.Abs(midpoint - linear) > visibleHeight * .16) points.Add(null);
            }
            previous = new PlotPoint(x, y);
            points.Add(previous);
        }
        return new(expression, points);
    }

    public static IReadOnlyList<PlotSolution> Find(IReadOnlyList<string> expressions, double left, double right,
        int samples = 240, CancellationToken cancellationToken = default)
    {
        Check(left, right, samples);
        if (expressions.Count > 6) throw new ArgumentOutOfRangeException(nameof(expressions));
        var solutions = new List<PlotSolution>();
        var interval = (right - left) / samples;
        for (var first = 0; first < expressions.Count; first++)
        {
            for (var second = -1; second < first; second++)
            {
                double Value(double x) => At(expressions[first], x) - (second < 0 ? 0 : At(expressions[second], x));
                double? last = null;
                var before = Value(left);
                for (var i = 1; i <= samples; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var a = left + (i - 1) * interval;
                    var b = left + i * interval;
                    var after = Value(b);
                    if (double.IsFinite(before) && double.IsFinite(after))
                    {
                        double? root = before == 0 && after != 0 ? a : before != 0 && after == 0 ? b : null;
                        if (before != 0 && after != 0 && Math.Sign(before) != Math.Sign(after))
                            root = Bisect(Value, a, b, before);
                        if (root is { } x && (last is null || Math.Abs(x - last.Value) > interval * 1e-4))
                        {
                            var y = At(expressions[first], x);
                            if (double.IsFinite(y))
                            {
                                solutions.Add(new(x, y, first, second < 0 ? null : second));
                                last = x;
                            }
                        }
                    }
                    before = after;
                }
            }
        }
        return solutions.OrderBy(p => p.X).ToArray();
    }

    private static double? Bisect(Func<double, double> f, double a, double b, double fa)
    {
        for (var i = 0; i < 45; i++)
        {
            var middle = a + (b - a) / 2;
            var value = f(middle);
            if (!double.IsFinite(value)) return null;
            if (Math.Abs(value) <= 1e-9) return middle;
            if (Math.Sign(value) == Math.Sign(fa)) a = middle;
            else b = middle;
        }
        var x = a + (b - a) / 2;
        return Math.Abs(f(x)) <= 1e-7 ? x : null;
    }

    private static void Check(double left, double right, int samples)
    {
        if (!double.IsFinite(left) || !double.IsFinite(right) || !double.IsFinite(right - left) || left >= right
            || samples is < 2 or > 4096) throw new ArgumentOutOfRangeException(nameof(samples));
    }
}
