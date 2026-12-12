using System.Globalization;
using System.Numerics;

namespace Qaltiq.Core;

public enum AngleUnit { Deg, Rad, Grad }

public sealed record CalculationSettings(AngleUnit Angle = AngleUnit.Deg, int Precision = 15, uint? RandomSeed = null);
public sealed record Calculation(string? Value, string? Error, int ErrorPosition, string? RepeatSuffix, string? RawValue = null)
{
    public bool Success => Value is not null;
}

public static class Calculator
{
    public const int MaxExpressionLength = 4096;

    public static Calculation Evaluate(string expression, CalculationSettings? settings = null,
        CancellationToken cancellationToken = default, double? variable = null)
    {
        settings ??= new();
        if (expression.Length > MaxExpressionLength) return new(null, "limit", MaxExpressionLength, null);
        if (!Enum.IsDefined(settings.Angle) || settings.Precision is < 1 or > 17)
            return new(null, "settings", 0, null);

        var parser = new Parser(expression, settings, cancellationToken, variable);
        try
        {
            var result = parser.Read();
            return new(result.Value.Format(settings.Precision), null, 0, result.Repeat, result.Value.Format(17));
        }
        catch (ArithmeticException ex)
        {
            return new(null, ex is OverflowException ? "range" : ex.Message, parser.Position, null);
        }
    }

    private readonly record struct Term(Number Value, bool Percent = false, string? Repeat = null, bool Angle = false);

    private sealed class Parser(string source, CalculationSettings settings, CancellationToken cancellationToken, double? variable)
    {
        private int index;
        private uint random = settings.RandomSeed ?? unchecked((uint)Random.Shared.NextInt64(1, 1L << 32));
        public int Position => index;

        public Term Read()
        {
            var term = Expression(0, 0);
            if (Current != '\0') throw new ArithmeticException("syntax");
            return term;
        }

        private char Current
        {
            get
            {
                while (index < source.Length && char.IsWhiteSpace(source[index])) index++;
                return index == source.Length ? '\0' : source[index] == '\0' ? '\uFFFD' : source[index];
            }
        }

        private bool Take(char token)
        {
            if (Current != token) return false;
            index++;
            return true;
        }

        private Term Expression(int minimum, int depth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (depth >= 64) throw new ArithmeticException("limit");
            var left = Primary(depth);
            while (true)
            {
                var current = Current;
                if (current is '%' or '!' or '°' or '²')
                {
                    if (40 < minimum) break;
                    index++;
                    left = current switch
                    {
                        '%' => new(Number.Apply('/', left.Value, new Number(100m)), Percent: true),
                        '!' => new(Factor(left.Value, null, false)),
                        '°' => new(left.Value, Angle: true),
                        _ => new(Number.Apply('^', left.Value, new Number(2m)))
                    };
                    continue;
                }

                var mod = StartsWord("mod");
                var op = mod ? 'm' : current switch { '×' => '*', '÷' => '/', '−' => '-', _ => current };
                var implicitProduct = !mod && (current is '(' or 'π' or '√' || char.IsAsciiLetter(current));
                if (implicitProduct) op = '*';
                var precedence = op switch { '+' or '-' => 10, '*' or '/' or 'm' => 20, '^' => 30, _ => -1 };
                if (precedence < minimum) break;
                if (!implicitProduct) index += mod ? 3 : 1;

                var right = Expression(precedence + (op == '^' ? 0 : 1), depth + 1);
                var operand = right.Percent && op is '+' or '-'
                    ? Number.Apply('*', left.Value, right.Value) : right.Value;
                var symbol = op == 'm' ? " mod " : op.ToString();
                left = new(Number.Apply(op, left.Value, operand), Repeat: symbol + "(" + operand.Format(17) + ")");
            }
            return left;
        }

        private bool StartsWord(string word) =>
            source.AsSpan(index).StartsWith(word, StringComparison.OrdinalIgnoreCase)
            && (index + word.Length == source.Length || !char.IsAsciiLetter(source[index + word.Length]));

        private Term Primary(int depth)
        {
            if (Take('+')) return Expression(25, depth + 1);
            if (Take('-') || Take('−'))
            {
                var term = Expression(25, depth + 1);
                return term with { Value = term.Value.Negate(), Repeat = null };
            }
            if (Take('√')) return new(Domain(Math.Sqrt(Expression(35, depth + 1).Value.Real)));
            if (Take('('))
            {
                var term = Expression(0, depth + 1);
                if (!Take(')')) throw new ArithmeticException("parenthesis");
                return term;
            }
            if (Take('π')) return new(new Number(Math.PI));
            var current = Current;
            if (char.IsAsciiDigit(current) || current is '.' or ',')
            {
                var start = index;
                while (index < source.Length && char.IsAsciiDigit(source[index])) index++;
                if (index < source.Length && source[index] is '.' or ',')
                {
                    index++;
                    while (index < source.Length && char.IsAsciiDigit(source[index])) index++;
                }
                if (index < source.Length && source[index] is 'e' or 'E')
                {
                    var exponent = index + 1;
                    if (exponent < source.Length && source[exponent] is '+' or '-') exponent++;
                    if (exponent < source.Length && char.IsAsciiDigit(source[exponent]))
                    {
                        index = exponent + 1;
                        while (index < source.Length && char.IsAsciiDigit(source[index])) index++;
                    }
                }
                return new(Number.Parse(source[start..index].Replace(',', '.')));
            }
            if (!char.IsAsciiLetter(current)) throw new ArithmeticException("syntax");
            var nameStart = index++;
            while (index < source.Length && char.IsAsciiLetterOrDigit(source[index])) index++;
            var name = source[nameStart..index].ToLowerInvariant();
            if (name == "x" && variable is { } x) return new(new Number(x));
            if (name is "e" or "pi" or "c0" or "g0")
                return new(name switch
                {
                    "e" => new Number(Math.E), "pi" => new Number(Math.PI), "c0" => new Number(299792458m),
                    _ => new Number(9.80665m)
                });
            if (!Take('(')) throw new ArithmeticException("name");
            if (name == "rand")
            {
                if (variable is not null) throw new ArithmeticException("domain");
                if (!Take(')')) throw new ArithmeticException("arguments");
                // Stable xorshift32 sequence so saved seeds remain reproducible across runtime versions.
                if (random == 0) random = 0x9E3779B9u;
                random ^= random << 13;
                random ^= random >> 17;
                random ^= random << 5;
                return new(new Number(random / 4294967296.0));
            }

            var a = Expression(0, depth + 1);
            Term? b = Take(';') ? Expression(0, depth + 1) : null;
            if (!Take(')')) throw new ArithmeticException("parenthesis");
            return new(Function(name, a, b));
        }

        private Number Function(string name, Term a, Term? b)
        {
            var x = a.Value.Real;
            if (b is { } second)
            {
                var y = second.Value.Real;
                return name switch
                {
                    "pow" => Number.Apply('^', a.Value, second.Value),
                    "log" when x > 0 && y > 0 && y != 1 => Domain(Math.Log(x, y)),
                    "log" => throw new ArithmeticException("domain"),
                    "root" => Root(x, y),
                    "mod" => Number.Apply('m', a.Value, second.Value),
                    "frac" => Number.Apply('/', a.Value, second.Value),
                    "npr" => Factor(a.Value, second.Value, false),
                    "ncr" => Factor(a.Value, second.Value, true),
                    _ => throw new ArithmeticException("arguments")
                };
            }

            var angle = a.Angle ? AngleUnit.Deg : settings.Angle;
            var radians = x * AngleFactor(angle);
            return name switch
            {
                "sin" => Domain(Math.Sin(radians)), "cos" => Domain(Math.Cos(radians)),
                "tan" when Math.Abs(Math.Cos(radians)) > 1e-15 => Domain(Math.Tan(radians)),
                "tan" => throw new ArithmeticException("domain"),
                "asin" => Domain(Math.Asin(x) / AngleFactor(settings.Angle)),
                "acos" => Domain(Math.Acos(x) / AngleFactor(settings.Angle)),
                "atan" => Domain(Math.Atan(x) / AngleFactor(settings.Angle)),
                "sinh" => Domain(Math.Sinh(x)), "cosh" => Domain(Math.Cosh(x)), "tanh" => Domain(Math.Tanh(x)),
                "asinh" => Domain(Math.Asinh(x)), "acosh" => Domain(Math.Acosh(x)), "atanh" when Math.Abs(x) < 1 => Domain(Math.Atanh(x)),
                "sqrt" => Domain(Math.Sqrt(x)), "cbrt" => Domain(Math.Cbrt(x)),
                "ln" when x > 0 => Domain(Math.Log(x)), "log10" when x > 0 => Domain(Math.Log10(x)),
                "exp" => Domain(Math.Exp(x)), "abs" => x < 0 ? a.Value.Negate() : a.Value,
                "round" or "floor" or "ceil" or "trunc" => Round(name, a.Value),
                "inv" => Number.Apply('/', new Number(1m), a.Value),
                "atanh" or "ln" or "log10" => throw new ArithmeticException("domain"),
                "log" or "root" or "mod" or "pow" or "frac" or "npr" or "ncr" => throw new ArithmeticException("arguments"),
                _ => throw new ArithmeticException("name")
            };
        }

        private static Number Round(string name, Number value)
        {
            if (value.Whole is not null) return value;
            if (decimal.TryParse(value.Format(17), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d != 0)
                return new Number(name switch
                {
                    "round" => decimal.Round(d), "floor" => decimal.Floor(d),
                    "ceil" => decimal.Ceiling(d), _ => decimal.Truncate(d)
                });
            return new Number(name switch
            {
                "round" => Math.Round(value.Real), "floor" => Math.Floor(value.Real),
                "ceil" => Math.Ceiling(value.Real), _ => Math.Truncate(value.Real)
            });
        }

        private static Number Root(double x, double n)
        {
            if (n == 0 || (x < 0 && Math.Abs(n % 2) != 1)) throw new ArithmeticException("domain");
            if (x == 0 && n < 0) throw new ArithmeticException("zero");
            return Domain(x < 0 ? -Math.Pow(-x, 1 / n) : Math.Pow(x, 1 / n));
        }

        private Number Factor(Number a, Number? b, bool combinations)
        {
            if (a.Whole is not { } n || n < 0 || (b is { } value && (value.Whole is not { } count || count < 0 || count > n)))
                throw new ArithmeticException("domain");
            if (n > 1000) throw new ArithmeticException("limit");
            var k = (int)(b?.Whole ?? n);
            if (combinations) k = Math.Min(k, (int)n - k);
            var result = BigInteger.One;
            for (var i = 1; i <= k; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                result *= n - i + 1;
                if (combinations) result /= i;
            }
            return Number.Bounded(result);
        }

        private static Number Domain(double value) => double.IsNaN(value)
            ? throw new ArithmeticException("domain") : new Number(value);

        private static double AngleFactor(AngleUnit angle) => angle switch
        {
            AngleUnit.Deg => Math.PI / 180, AngleUnit.Grad => Math.PI / 200, _ => 1
        };
    }
}
