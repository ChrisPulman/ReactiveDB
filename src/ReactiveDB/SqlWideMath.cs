// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Checked signed 128-bit arithmetic.</summary>
internal static class SqlWideMath
{
    /// <summary>Applies integer arithmetic without narrowing operands.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="operation">Operator.</param>
    /// <returns>Computed value.</returns>
    internal static object Binary(object left, object right, string operation)
    {
        if (left is float or double || right is float or double)
        {
            return SqlMath.Binary(ToDouble(left), ToDouble(right), operation)!;
        }

        if (left is decimal || right is decimal)
        {
            return DecimalArithmetic(left, right, operation);
        }

        var a = Integer(left);
        var b = Integer(right);
        if (operation == "/")
        {
            return (double)a / (double)b;
        }

        var value = operation switch
        {
            "+" => checked(a + b),
            "-" => checked(a - b),
            "*" => checked(a * b),
            "%" => a % b,
            _ => checked(a / b),
        };
        return value;
    }

    /// <summary>Compares wide and ordinary numeric values.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <returns>Relative order.</returns>
    internal static int Compare(object left, object right) =>
        left is Int128 wide ? CompareWide(wide, right) : -CompareWide((Int128)right, left);

    /// <summary>Reads an exact integral operand.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Signed integer.</returns>
    internal static Int128 Integer(object value) => value is Int128 wide ? wide : (Int128)Convert.ToDecimal(value, CultureInfo.InvariantCulture);

    /// <summary>Converts wide or ordinary floating operands.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Double.</returns>
    internal static double ToDouble(object? value) => value switch
    {
        UInt128 unsigned => (double)unsigned,
        System.Numerics.BigInteger integer => SqlIntegerRatio.ToDouble(integer),
        Int128 wide => (double)wide,
        ExactDecimal exact => exact.ToDouble(),
        decimal number => SqlRealNumber.FromDecimal(number),
        _ => Convert.ToDouble(value, CultureInfo.InvariantCulture),
    };

    /// <summary>Converts wide, ordinary and floating operands. A floating value gives the shortest digits of its own type on every target.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Decimal.</returns>
    internal static decimal ToDecimal(object? value) => value switch
    {
        Int128 wide => checked((decimal)wide),
        double real => SqlRealNumber.ToDecimal(real),
        float real when float.IsFinite(real) => decimal.Parse(real.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture),
        _ => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
    };

    /// <summary>Combines a wide integer and a decimal without narrowing either operand.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="operation">Bound operator.</param>
    /// <returns>Exact arithmetic result or an approximate quotient.</returns>
    private static object DecimalArithmetic(object left, object right, string operation) =>
        operation is "/" or "//" ? ToDouble(left) / ToDouble(right) : SqlDecimalMath.Binary(left, right, operation)!;

    /// <summary>Compares a wide integer against a numeric value.</summary>
    /// <param name="wide">Wide operand.</param>
    /// <param name="other">Other operand.</param>
    /// <returns>Relative order.</returns>
    private static int CompareWide(Int128 wide, object other)
    {
        if (other is Int128 integer)
        {
            return wide.CompareTo(integer);
        }

        var number = Convert.ToDecimal(other, CultureInfo.InvariantCulture);
        var order = wide.CompareTo((Int128)number);
        return order == 0 ? -number.CompareTo(decimal.Truncate(number)) : order;
    }
}
