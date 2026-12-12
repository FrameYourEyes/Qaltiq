using System.Globalization;
using System.Numerics;

namespace Qaltiq.Core;

public enum NumericBase { Binary = 2, Octal = 8, Decimal = 10, Hex = 16 }
public enum BitOperation { And, Or, Xor, Nand, Nor, Not, Left, Right }

public static class Programmer
{
    private static BigInteger Mask(int bits) => bits is 8 or 16 or 32 or 64
        ? (BigInteger.One << bits) - 1 : throw new ArgumentOutOfRangeException(nameof(bits));

    public static ulong Parse(string text, NumericBase radix, int bits, bool signed)
    {
        if (!Enum.IsDefined(radix)) throw new ArgumentOutOfRangeException(nameof(radix));
        var input = text.AsSpan().Trim();
        if (input.Length is 0 or > 66) throw new FormatException("syntax");
        var negative = input[0] == '-';
        if (negative || input[0] == '+') input = input[1..];
        if (input.Length == 0 || (negative && (!signed || radix != NumericBase.Decimal)))
            throw new FormatException("syntax");

        var mask = Mask(bits);
        var signedMax = mask >> 1;
        var limit = signed && radix == NumericBase.Decimal ? signedMax + (negative ? 1 : 0) : mask;
        var value = BigInteger.Zero;
        foreach (var character in input)
        {
            var c = char.ToUpperInvariant(character);
            var digit = c is >= '0' and <= '9' ? c - '0' : c is >= 'A' and <= 'F' ? c - 'A' + 10 : -1;
            if (digit < 0 || digit >= (int)radix) throw new FormatException("syntax");
            value = value * (int)radix + digit;
            if (value > limit) throw new OverflowException("range");
        }
        return (ulong)(negative ? -value & mask : value);
    }

    public static string Format(ulong raw, NumericBase radix, int bits, bool signed)
    {
        if (!Enum.IsDefined(radix)) throw new ArgumentOutOfRangeException(nameof(radix));
        var mask = Mask(bits);
        if (raw > mask) throw new OverflowException("range");
        if (radix == NumericBase.Decimal)
            return Signed(raw, mask, signed).ToString(CultureInfo.InvariantCulture);
        const string digits = "0123456789ABCDEF";
        Span<char> buffer = stackalloc char[64];
        var index = buffer.Length;
        var divisor = (ulong)radix;
        do
        {
            buffer[--index] = digits[(int)(raw % divisor)];
            raw /= divisor;
        } while (raw > 0);
        return new string(buffer[index..]);
    }

    public static ulong Apply(BitOperation operation, ulong left, ulong right, int bits, bool signed)
    {
        var mask = Mask(bits);
        if (left > mask || right > mask || ((operation is BitOperation.Left or BitOperation.Right) && right >= (ulong)bits))
            throw new OverflowException("range");
        var x = new BigInteger(left);
        var y = new BigInteger(right);
        var result = operation switch
        {
            BitOperation.And => x & y, BitOperation.Or => x | y, BitOperation.Xor => x ^ y,
            BitOperation.Nand => ~(x & y) & mask, BitOperation.Nor => ~(x | y) & mask, BitOperation.Not => ~x & mask,
            BitOperation.Left => Signed(left, mask, signed) << (int)right,
            BitOperation.Right => Signed(left, mask, signed) >> (int)right,
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        if (operation == BitOperation.Left)
        {
            var maximum = signed ? mask >> 1 : mask;
            var minimum = signed ? -maximum - 1 : BigInteger.Zero;
            if (result > maximum || result < minimum) throw new OverflowException("range");
        }
        return (ulong)(result & mask);
    }

    private static BigInteger Signed(ulong raw, BigInteger mask, bool signed) =>
        signed && raw > mask >> 1 ? raw - mask - 1 : new BigInteger(raw);
}
