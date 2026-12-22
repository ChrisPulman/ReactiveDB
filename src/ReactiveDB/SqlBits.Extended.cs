// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Full-width integral bit operations.</summary>
internal static partial class SqlBits
{
    /// <summary>Handles mixed-width operations with an extended operand.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="operation">Logical or shift operator.</param>
    /// <returns>The promoted result.</returns>
    /// <exception cref="FormatException">A nonintegral operand was supplied.</exception>
    private static object Extended(object left, object right, string operation)
    {
        if (!SqlBigNumber.IsInteger(left) || !SqlBigNumber.IsInteger(right))
        {
            throw new FormatException("Bit operations require integer values.");
        }

        if (operation is "<<" or ">>")
        {
            return ShiftExtended(left, ShiftCount(right), operation == "<<");
        }

        if (IsUnsigned(left) && IsUnsigned(right))
        {
            var a = UnsignedOperand(left);
            var b = UnsignedOperand(right);
            return operation switch
            {
                "&" => a & b,
                "|" => a | b,
                _ => a ^ b,
            };
        }

        var x = SqlBigNumber.Integer(left);
        var y = SqlBigNumber.Integer(right);
        return SqlBigNumber.Checked(operation switch
        {
            "&" => x & y,
            "|" => x | y,
            _ => x ^ y,
        });

        static bool IsUnsigned(object value) => value is UInt128 or ulong or uint or ushort or byte;

        static UInt128 UnsignedOperand(object value) => value is UInt128 wide ? wide : (UInt128)Integer(value);
    }

    /// <summary>Caps counts outside the range of every supported bit container.</summary>
    /// <param name="value">Integral count.</param>
    /// <returns>A signed count with overflow direction preserved.</returns>
    private static Int128 ShiftCount(object value) => value switch
    {
        UInt128 wide => Int128.CreateSaturating(wide),
        BigInteger integer => Int128.CreateSaturating(integer),
        _ => Integer(value),
    };

    /// <summary>Uses the width of the shifted value independently of the count.</summary>
    /// <param name="value">Integral input.</param>
    /// <param name="count">Signed distance.</param>
    /// <param name="left">Whether to shift left.</param>
    /// <returns>Result in the original carrier.</returns>
    private static object ShiftExtended(object value, Int128 count, bool left)
    {
        if (value is UInt128 wide)
        {
            return ShiftUnsigned(wide, count, left);
        }

        if (value is BigInteger integer)
        {
            return ShiftBig(integer, count, left);
        }

        var width = Width(value);
        var bits = Integer(value);
        if (left)
        {
            return Box(ShiftLeft(bits, count, width), value);
        }

        return Box(count >= 0 && count < Math.Abs(width) ? bits >> (int)count : Int128.Zero, value);
    }

    /// <summary>Checks the unsigned width before narrowing the count.</summary>
    /// <param name="value">Unsigned integer.</param>
    /// <param name="count">Signed distance.</param>
    /// <param name="left">Whether to shift left.</param>
    /// <returns>Shifted value.</returns>
    /// <exception cref="OverflowException">Invalid left shift.</exception>
    private static UInt128 ShiftUnsigned(UInt128 value, Int128 count, bool left)
    {
        const int width = 128;
        if (!left)
        {
            return count >= 0 && count < width ? value >> (int)count : UInt128.Zero;
        }

        if (count < 0 || (value != 0 && (count >= width || value > (UInt128.MaxValue >> (int)count))))
        {
            throw new OverflowException("Left shift exceeds the unsigned result width.");
        }

        return value == 0 ? UInt128.Zero : value << (int)count;
    }

    /// <summary>Bounds allocation before shifting and verifies the exact decimal limit afterward.</summary>
    /// <param name="value">Arbitrary precision input.</param>
    /// <param name="count">Signed distance.</param>
    /// <param name="left">Whether to shift left.</param>
    /// <returns>Shifted integer.</returns>
    /// <exception cref="OverflowException">Invalid left shift.</exception>
    private static BigInteger ShiftBig(BigInteger value, Int128 count, bool left)
    {
        if (!left)
        {
            return count < 0 ? BigInteger.Zero : value >> (int)Int128.Min(count, SqlBigNumber.BoundaryBits);
        }

        if (value.Sign < 0 || count < 0)
        {
            throw new OverflowException("Left shifts require nonnegative values and counts.");
        }

        if (value.IsZero)
        {
            return BigInteger.Zero;
        }

        if (count > SqlBigNumber.BoundaryBits - value.GetBitLength())
        {
            throw new OverflowException("Left shift exceeds the BIGNUM digit limit.");
        }

        return SqlBigNumber.Checked(value << (int)count);
    }
}
