// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compares and hashes nullable raw double keys using SQL numeric grouping semantics.</summary>
internal static class SqlDoubleGroupKey
{
    /// <summary>Determines whether two nullable floating keys belong to the same group.</summary>
    /// <param name="first">First nullable IEEE representation.</param>
    /// <param name="second">Second nullable IEEE representation.</param>
    /// <returns>Whether the keys are peers.</returns>
    internal static bool Equal(long? first, long? second)
    {
        if (first == second)
        {
            return true;
        }

        if (!first.HasValue || !second.HasValue)
        {
            return false;
        }

        var left = BitConverter.Int64BitsToDouble(first.Value);
        var right = BitConverter.Int64BitsToDouble(second.Value);
        if (double.IsNaN(left) || double.IsNaN(right))
        {
            return double.IsNaN(left) && double.IsNaN(right);
        }

        return OutsideDecimal(left) || OutsideDecimal(right) || SqlNumericKeys.EitherTiny(left, right)
            ? left.CompareTo(right) == 0
            : (decimal)left == (decimal)right;
    }

    /// <summary>Hashes a nullable floating key in its shared SQL numeric domain.</summary>
    /// <param name="bits">Nullable IEEE representation.</param>
    /// <returns>The normalized scalar hash.</returns>
    internal static int Hash(long? bits)
    {
        if (!bits.HasValue)
        {
            return 0;
        }

        var value = BitConverter.Int64BitsToDouble(bits.Value);
        if (SqlNumericKeys.Tiny(value))
        {
            return value.GetHashCode();
        }

        if (OutsideDecimal(value) || double.IsNaN(value))
        {
            return value >= (double)Int128.MinValue && value < (double)Int128.MaxValue
                ? ((Int128)value).GetHashCode()
                : value.GetHashCode();
        }

        return ((decimal)value).GetHashCode();
    }

    /// <summary>Identifies values outside the floating bounds available for decimal conversion.</summary>
    /// <param name="value">Floating value.</param>
    /// <returns>Whether conversion uses the wider numeric domain.</returns>
    private static bool OutsideDecimal(double value) => value <= (double)decimal.MinValue || value >= (double)decimal.MaxValue;
}
