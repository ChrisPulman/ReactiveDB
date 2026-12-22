// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Exact integer conversion and arithmetic beyond the signed 128-bit range.</summary>
internal static class SqlBigNumber
{
    /// <summary>Maximum decimal digits in a literal or result.</summary>
    internal const int MaximumDigits = 100_000;

    /// <summary>Bit length of ten raised to the maximum digit count.</summary>
    internal const int BoundaryBits = 332_193;

    /// <summary>Recognizes operands that require extended integral arithmetic.</summary>
    /// <param name="value">SQL value.</param>
    /// <returns>Whether the operand is an extended integer.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsExtended(object value) => value is BigInteger or UInt128;

    /// <summary>Recognizes integral numeric carriers without converting them.</summary>
    /// <param name="value">SQL operand.</param>
    /// <returns>Whether the value has an integer representation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsInteger(object value) => value is sbyte or byte or short or ushort or int or uint or long or ulong or Int128 || IsExtended(value);

    /// <summary>Converts a scalar without formatting numeric inputs as strings.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Exact integer or null on failure.</returns>
    internal static object? Cast(object value) => value switch
    {
        BigInteger integer => Fits(integer) ? value : null,
        string text => Parse(text.AsSpan().Trim()),
        ExactDecimal exact => CheckedCast(SqlExactDecimal.Rescale(exact.Coefficient, exact.Scale, 0)),
        float or double => CheckedCast(Round(Convert.ToDouble(value, CultureInfo.InvariantCulture))),
        decimal number => CheckedCast(new BigInteger(decimal.Round(number, MidpointRounding.AwayFromZero))),
        _ => SqlComparison.IsNumber(value) || value is bool ? CheckedCast(Integer(value)) : null,
    };

    /// <summary>Converts an integral scalar without narrowing.</summary>
    /// <param name="value">Integral value.</param>
    /// <returns>Unscaled number.</returns>
    internal static BigInteger Integer(object value) => value switch
    {
        BigInteger integer => integer,
        UInt128 wide => wide,
        Int128 signed => signed,
        _ => new BigInteger(Convert.ToDecimal(value, CultureInfo.InvariantCulture)),
    };

    /// <summary>Validates mixed integer function operands without rounding fractional values.</summary>
    /// <param name="value">Non-null SQL operand.</param>
    /// <returns>Exact integer value.</returns>
    /// <exception cref="FormatException">The operand is not a finite integer.</exception>
    internal static BigInteger RequireInteger(object value) => value switch
    {
        ExactDecimal exact => RequireIntegralDecimal(exact),
        decimal number when decimal.IsInteger(number) => new BigInteger(number),
        double number when double.IsInteger(number) => new BigInteger(number),
        float number when float.IsInteger(number) => new BigInteger(number),
        _ when SqlComparison.IsNumber(value) && value is not (decimal or double or float) => Integer(value),
        _ => throw new FormatException("Expected an integer."),
    };

    /// <summary>Evaluates full-width arithmetic with a bounded result.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="operation">Numeric operator.</param>
    /// <returns>Exact result, or null for a zero integer divisor.</returns>
    /// <exception cref="OverflowException">Result exceeds the supported size.</exception>
    internal static object? Binary(object left, object right, string operation)
    {
        if (operation == "/")
        {
            return Ratio(left, right);
        }

        if (Real(left) || Real(right))
        {
            return SqlMath.Binary(SqlWideMath.ToDouble(left), SqlWideMath.ToDouble(right), operation);
        }

        if (Fixed(left) || Fixed(right))
        {
            return operation == "//" ? SqlWideMath.ToDouble(left) / SqlWideMath.ToDouble(right) : SqlDecimalMath.Binary(left, right, operation);
        }

        return left is UInt128 first && right is UInt128 second
            ? Unsigned(first, second, operation)
            : Calculate(Integer(left), Integer(right), operation);

        static double Ratio(object dividend, object divisor) =>
            IsInteger(dividend) && IsInteger(divisor)
                ? SqlIntegerRatio.Divide(Integer(dividend), Integer(divisor))
                : SqlWideMath.ToDouble(dividend) / SqlWideMath.ToDouble(divisor);

        static bool Real(object value) => value is float or double;

        static bool Fixed(object value) => value is decimal or ExactDecimal;
    }

    /// <summary>Checks the digit budget of a computed integer.</summary>
    /// <param name="value">Computed value.</param>
    /// <returns>Checked integer.</returns>
    /// <exception cref="OverflowException">Result exceeds the supported size.</exception>
    internal static BigInteger Checked(BigInteger value) =>
        Fits(value) ? value : throw new OverflowException("BIGNUM result exceeds the decimal digit limit.");

    /// <summary>Checks a converted numeric value while preserving conversion failure.</summary>
    /// <param name="value">Converted value.</param>
    /// <returns>The value when within the digit budget; otherwise null.</returns>
    private static BigInteger? CheckedCast(BigInteger? value) => value is { } integer && Fits(integer) ? integer : null;

    /// <summary>Checks all decimal places before accepting an exact decimal.</summary>
    /// <param name="value">Fixed point operand.</param>
    /// <returns>Its integral value.</returns>
    /// <exception cref="FormatException">Nonzero fractional digits.</exception>
    private static BigInteger RequireIntegralDecimal(ExactDecimal value)
    {
        var result = BigInteger.DivRem(value.Coefficient, SqlExactDecimal.Power(value.Scale), out var remainder);
        return remainder.IsZero ? result : throw new FormatException("Expected an integer.");
    }

    /// <summary>Performs arithmetic after promotion.</summary>
    /// <param name="a">Left operand.</param>
    /// <param name="b">Right operand.</param>
    /// <param name="operation">SQL operator.</param>
    /// <returns>Integer result or null for a zero divisor.</returns>
    /// <exception cref="OverflowException">Result exceeds the supported size.</exception>
    private static BigInteger? Calculate(BigInteger a, BigInteger b, string operation)
    {
        if (b.IsZero && operation is "//" or "%")
        {
            return null;
        }

        var result = operation switch
        {
            "+" => a + b,
            "-" => a - b,
            "*" => Multiply(a, b),
            "%" => a % b,
            _ => a / b,
        };
        return Checked(result);
    }

    /// <summary>Rejects products whose minimum bit length already exceeds the budget.</summary>
    /// <param name="a">Left operand.</param>
    /// <param name="b">Right operand.</param>
    /// <returns>The exact product.</returns>
    /// <exception cref="OverflowException">The product cannot fit.</exception>
    private static BigInteger Multiply(BigInteger a, BigInteger b)
    {
        if (!a.IsZero && !b.IsZero
            && BigInteger.Abs(a).GetBitLength() + BigInteger.Abs(b).GetBitLength() - 1 > (SqlBigNumberLimit.Active?.Bits ?? BoundaryBits))
        {
            throw new OverflowException("BIGNUM result exceeds the decimal digit limit.");
        }

        return a * b;
    }

    /// <summary>Evaluates unsigned operands without arbitrary precision temporaries.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="operation">Operator.</param>
    /// <returns>Unsigned result or null for a zero divisor.</returns>
    private static object? Unsigned(UInt128 left, UInt128 right, string operation) => operation switch
    {
        "+" => checked(left + right),
        "-" => checked(left - right),
        "*" => checked(left * right),
        _ when right == 0 => null,
        "%" => left % right,
        _ => left / right,
    };

    /// <summary>Validates the digit budget before parsing.</summary>
    /// <param name="text">Trimmed input.</param>
    /// <returns>Number or null.</returns>
    private static BigInteger? Parse(ReadOnlySpan<char> text)
    {
        var digits = !text.IsEmpty && text[0] is '+' or '-' ? text[1..] : text;
        return digits.Length <= (SqlBigNumberLimit.Active?.Digits ?? MaximumDigits)
            && BigInteger.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var result) ? result : null;
    }

    /// <summary>Rounds finite floating values to nearest even.</summary>
    /// <param name="value">Input number.</param>
    /// <returns>Integer or null for nonfinite inputs.</returns>
    private static BigInteger? Round(double value) => double.IsFinite(value) ? new BigInteger(Math.Round(value)) : null;

    /// <summary>Compares only boundary-sized results with the decimal threshold.</summary>
    /// <param name="value">Integer under test.</param>
    /// <returns>Whether the magnitude fits.</returns>
    private static bool Fits(BigInteger value)
    {
        if (SqlBigNumberLimit.Active is { } limit)
        {
            return limit.Fits(value);
        }

        var magnitude = BigInteger.Abs(value);
        var bits = magnitude.GetBitLength();
        return bits < BoundaryBits || (bits == BoundaryBits && magnitude < Limit.Exclusive);
    }

    /// <summary>Computes the decimal threshold only for boundary values.</summary>
    private static class Limit
    {
        /// <summary>First unsupported positive integer.</summary>
        internal static readonly BigInteger Exclusive = BigInteger.Pow(10, MaximumDigits);
    }
}
