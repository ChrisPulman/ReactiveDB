// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Shared integer conversions, promotion and fixed-width scalar bit operations.</summary>
internal static partial class SqlBits
{
    /// <summary>Short integer width.</summary>
    private const int ShortBits = 16;

    /// <summary>Standard integer width.</summary>
    private const int IntBits = 32;

    /// <summary>Long integer width.</summary>
    private const int LongBits = 64;

    /// <summary>Factor needed to widen equal signed and unsigned widths.</summary>
    private const int WidenFactor = 2;

    /// <summary>Complements an integer or bit string within its original width.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Inverted bits or null.</returns>
    internal static object? Complement(object? value) => value switch
    {
        null => null,
        BitString bits => bits.Invert(),
        UInt128 wide => ~wide,
        BigInteger integer => SqlBigNumber.Checked(~integer),
        _ => Box(~Integer(value), value),
    };

    /// <summary>Applies a bit operator to integers or bit strings.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="operation">Bound operator.</param>
    /// <returns>Promoted integer or bit string result, or null for missing inputs.</returns>
    /// <exception cref="FormatException">Operands have incompatible types or lengths, or a shift count is invalid.</exception>
    internal static object? Binary(object? left, object? right, string operation)
    {
        if (left is null || right is null)
        {
            return null;
        }

        if (left is BitString bits)
        {
            if (operation is "<<" or ">>")
            {
                return bits.Shift(ShiftCount(right), operation == "<<");
            }

            return right is BitString other
                ? BitString.Combine(bits, other, operation)
                : throw new FormatException("Bit string operations require matching bit string operands.");
        }

        if (right is BitString)
        {
            throw new FormatException("Bit string operations require matching bit string operands.");
        }

        return SqlBigNumber.IsExtended(left) || SqlBigNumber.IsExtended(right)
            ? Extended(left, right, operation)
            : BinaryInteger(left, right, operation);
    }

    /// <summary>Reads supported signed and unsigned integral values.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Wide integer value.</returns>
    /// <exception cref="FormatException">Unsupported input type.</exception>
    internal static Int128 Integer(object value) => value switch
    {
        int number => number,
        long number => number,
        sbyte number => number,
        byte number => number,
        short number => number,
        ushort number => number,
        uint number => number,
        ulong number => number,
        Int128 number => number,
        _ => throw new FormatException("Bit operations require integer values."),
    };

    /// <summary>Preserves a homogeneous input width.</summary>
    /// <param name="value">Computed bits.</param>
    /// <param name="sample">Original numeric type.</param>
    /// <returns>Boxed numeric result.</returns>
    internal static object Box(Int128 value, object sample) => sample switch
    {
        int => (object)(int)value,
        long => (object)(long)value,
        sbyte => (object)(sbyte)value,
        byte => (object)(byte)value,
        short => (object)(short)value,
        ushort => (object)(ushort)value,
        uint => (object)(uint)value,
        ulong => (object)(ulong)value,
        _ => value,
    };

    /// <summary>Widens heterogeneous integer values to a common representable type.</summary>
    /// <param name="value">Reduced bits.</param>
    /// <param name="first">First operand.</param>
    /// <param name="second">Second operand.</param>
    /// <returns>Promoted result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static object Promote(Int128 value, object first, object second) => Promoted(value, CommonWidth(first, second));

    /// <summary>Shifts without masking the count or discarding significant bits.</summary>
    /// <param name="value">Integer to shift.</param>
    /// <param name="count">Bit count.</param>
    /// <param name="width">Signed width marker.</param>
    /// <returns>Shifted integer.</returns>
    /// <exception cref="OverflowException">Invalid shift or unrepresentable result.</exception>
    private static Int128 ShiftLeft(Int128 value, Int128 count, int width)
    {
        if (value < 0 || count < 0)
        {
            throw new OverflowException("Left shifts require nonnegative values and counts.");
        }

        if (value == 0)
        {
            return 0;
        }

        var digits = width > 0 ? width - 1 : -width;
        if (count >= digits || (value >> (digits - (int)count)) != 0)
        {
            throw new OverflowException("Left shift exceeds the result width.");
        }

        return value << (int)count;
    }

    /// <summary>Boxes a result with the selected sign and width.</summary>
    /// <param name="value">Result bits.</param>
    /// <param name="width">Signed width marker.</param>
    /// <returns>Common integer type.</returns>
    private static object Promoted(Int128 value, int width) => width < 0 ? Unsigned(value, -width) : Signed(value, width);

    /// <summary>Chooses the width required to hold both operands.</summary>
    /// <param name="first">First operand.</param>
    /// <param name="second">Second operand.</param>
    /// <returns>Common width with negative markers for unsigned results.</returns>
    private static int CommonWidth(object first, object second)
    {
        var a = Width(first);
        var b = Width(second);
        if (a < 0 && b < 0)
        {
            return Math.Min(a, b);
        }

        var signed = Math.Max(a, b);
        var unsigned = Math.Max(-a, -b);
        return signed > unsigned ? signed : unsigned * WidenFactor;
    }

    /// <summary>Returns signed widths as positive values and unsigned widths as negative values.</summary>
    /// <param name="value">Integral operand.</param>
    /// <returns>Signed width marker.</returns>
    private static int Width(object value)
    {
        const int byteBits = 8;
        const int wideBits = 128;
        return value switch
        {
            int => IntBits,
            long => LongBits,
            sbyte => byteBits,
            byte => -byteBits,
            short => ShortBits,
            ushort => -ShortBits,
            uint => -IntBits,
            ulong => -LongBits,
            _ => wideBits,
        };
    }

    /// <summary>Boxes a signed result using the common width.</summary>
    /// <param name="value">Reduced value.</param>
    /// <param name="width">Required bits.</param>
    /// <returns>Signed value.</returns>
    private static object Signed(Int128 value, int width) => width switch
    {
        <= ShortBits => (object)(short)value,
        <= IntBits => (object)(int)value,
        <= LongBits => (object)(long)value,
        _ => value,
    };

    /// <summary>Boxes an unsigned result using the common width.</summary>
    /// <param name="value">Reduced value.</param>
    /// <param name="width">Required bits.</param>
    /// <returns>Unsigned value.</returns>
    private static object Unsigned(Int128 value, int width) => width switch
    {
        <= ShortBits => (object)(ushort)value,
        <= IntBits => (object)(uint)value,
        _ => (ulong)value,
    };

    /// <summary>Evaluates a bitwise operation on two non-null integral inputs.</summary>
    /// <param name="left">Left input.</param>
    /// <param name="right">Right input.</param>
    /// <param name="operation">Bound operation.</param>
    /// <returns>Result in the common integer width.</returns>
    private static object BinaryInteger(object left, object right, string operation)
    {
        var a = Integer(left);
        var b = Integer(right);
        var width = CommonWidth(left, right);
        var result = operation switch
        {
            "&" => a & b,
            "|" => a | b,
            "<<" => ShiftLeft(a, b, width),
            ">>" => b >= 0 && b < Math.Abs(width) ? a >> (int)b : Int128.Zero,
            _ => a ^ b,
        };

        return left.GetType() == right.GetType() ? Box(result, left) : Promoted(result, width);
    }
}
