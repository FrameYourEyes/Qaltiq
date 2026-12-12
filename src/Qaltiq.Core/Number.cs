using System.Globalization;
using System.Numerics;

namespace Qaltiq.Core;

internal readonly struct Number
{
    private readonly decimal? exact;
    private readonly double approximate;
    private readonly BigInteger? integer;

    public Number(decimal value) => exact = value;
    public Number(BigInteger value) => integer = value;
    public Number(double value)
    {
        if (!double.IsFinite(value))
            throw new ArithmeticException("range");
        approximate = value;
    }

    public double Real => exact is { } d ? (double)d : integer is { } i ? (double)i : approximate;
    public bool IsZero => exact == 0 || integer == BigInteger.Zero || Real == 0;

    public BigInteger? Whole => integer ?? (exact is { } d && d == decimal.Truncate(d) ? new BigInteger(d) : null);

    public static Number Parse(string value)
    {
        const NumberStyles style = NumberStyles.Float;
        var culture = CultureInfo.InvariantCulture;
        // Parse integer literals before decimal to retain all their digits.
        if (BigInteger.TryParse(value, NumberStyles.Integer, culture, out var i))
            return i >= (BigInteger)decimal.MinValue && i <= (BigInteger)decimal.MaxValue
                ? new Number((decimal)i) : new Number(i);
        if (decimal.TryParse(value, style, culture, out var d) && d != 0)
            return new Number(d);
        if (double.TryParse(value, style, culture, out var x))
        {
            if (x != 0) return new Number(x);
            foreach (var character in value)
            {
                if (character is 'e' or 'E') break;
                if (character is >= '1' and <= '9') throw new ArithmeticException("range");
            }
            return new Number(0m);
        }
        throw new ArithmeticException("syntax");
    }

    public string Format(int precision) => exact?.ToString("G29", CultureInfo.InvariantCulture)
        ?? integer?.ToString(CultureInfo.InvariantCulture)
        ?? approximate.ToString($"G{precision}", CultureInfo.InvariantCulture);

    public Number Negate() => exact is { } d ? new Number(-d)
        : integer is { } i ? new Number(-i) : new Number(-approximate);

    public static Number Apply(char op, Number a, Number b)
    {
        if ((op is '/' or 'm') && b.IsZero) throw new ArithmeticException("zero");
        if (a.Whole is { } ai && b.Whole is { } bi)
        {
            switch (op)
            {
                case '+': return Bounded(ai + bi);
                case '-': return Bounded(ai - bi);
                case '*': return Bounded(ai * bi);
                case 'm': return Bounded(ai % bi);
                case '/' when ai % bi == 0: return Bounded(ai / bi);
                case '^' when bi >= 0 && bi <= 1000:
                    if (ai.GetBitLength() * (long)bi > 14000) throw new ArithmeticException("limit");
                    return Bounded(BigInteger.Pow(ai, (int)bi));
            }
        }

        if (a.exact is { } x && b.exact is { } y && op != '^')
        {
            var result = op switch
            {
                '+' => x + y, '-' => x - y, '*' => x * y, '/' => x / y, 'm' => x % y,
                _ => throw new InvalidOperationException()
            };
            if (result != 0 || x == 0 || y == 0 || op is not ('*' or '/')) return new Number(result);
        }

        var left = a.Real;
        var right = b.Real;
        if (op == '^' && a.IsZero && right < 0) throw new ArithmeticException("zero");
        if (op == '^' && left < 0 && right != Math.Truncate(right)) throw new ArithmeticException("domain");
        var approximation = op switch
        {
            '+' => left + right, '-' => left - right, '*' => left * right, '/' => left / right,
            'm' => left % right, '^' => Math.Pow(left, right), _ => throw new InvalidOperationException()
        };
        if (approximation == 0 && !a.IsZero && !b.IsZero && op is '*' or '/' or '^')
            throw new ArithmeticException("range");
        return new Number(approximation);
    }

    public static Number Bounded(BigInteger value)
    {
        if (value.GetBitLength() > 14000) throw new ArithmeticException("limit");
        if (value >= (BigInteger)decimal.MinValue && value <= (BigInteger)decimal.MaxValue)
            return new Number((decimal)value);
        return new Number(value);
    }
}
