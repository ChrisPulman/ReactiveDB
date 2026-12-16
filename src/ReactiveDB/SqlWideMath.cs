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
            return SqlMath.Binary(ToDecimal(left), ToDecimal(right), operation)!;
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

    /// <summary>Hashes wide numbers compatibly with decimal integral keys.</summary>
    /// <param name="value">Number.</param>
    /// <returns>Hash.</returns>
    internal static int Hash(Int128 value) =>
        value >= (Int128)decimal.MinValue && value <= (Int128)decimal.MaxValue ? ((decimal)value).GetHashCode() : value.GetHashCode();

    /// <summary>Reads an exact integral operand.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Signed integer.</returns>
    internal static Int128 Integer(object value) => value is Int128 wide ? wide : (Int128)Convert.ToDecimal(value, CultureInfo.InvariantCulture);

    /// <summary>Converts wide or ordinary floating operands.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Double.</returns>
    internal static double ToDouble(object? value) => value is Int128 wide ? (double)wide : Convert.ToDouble(value, CultureInfo.InvariantCulture);

    /// <summary>Converts wide or ordinary decimal operands.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Decimal.</returns>
    internal static decimal ToDecimal(object? value) => value is Int128 wide ? checked((decimal)wide) : Convert.ToDecimal(value, CultureInfo.InvariantCulture);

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

        if (other is float or double)
        {
            return ((double)wide).CompareTo(ToDouble(other));
        }

        var number = Convert.ToDecimal(other, CultureInfo.InvariantCulture);
        var order = wide.CompareTo((Int128)number);
        return order == 0 ? -number.CompareTo(decimal.Truncate(number)) : order;
    }
}
