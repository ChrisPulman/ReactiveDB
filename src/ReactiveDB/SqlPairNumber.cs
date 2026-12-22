// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compares pair operands in the shared SQL numeric domain without boxing.</summary>
internal static class SqlPairNumber
{
    /// <summary>Compares floating operands using SQL decimal rounding and nonfinite ordering.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <returns>Relative numeric order.</returns>
    internal static int Compare(double left, double right)
    {
        if (double.IsNaN(left) || double.IsNaN(right))
        {
            return double.IsNaN(left).CompareTo(double.IsNaN(right));
        }

        return OutsideDecimal(left) || OutsideDecimal(right)
            ? left.CompareTo(right)
            : ((decimal)left).CompareTo((decimal)right);
    }

    /// <summary>Compares an exact integer with a floating operand using SQL decimal rounding.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <returns>Relative numeric order.</returns>
    internal static int Compare(long left, double right)
    {
        if (double.IsNaN(right))
        {
            return -1;
        }

        return OutsideDecimal(right)
            ? ((double)left).CompareTo(right)
            : ((decimal)left).CompareTo((decimal)right);
    }

    /// <summary>Compares a floating operand with an exact integer using SQL decimal rounding.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <returns>Relative numeric order.</returns>
    internal static int Compare(double left, long right) => -Compare(right, left);

    /// <summary>Detects floating endpoints requiring the floating comparison domain.</summary>
    /// <param name="value">Floating operand.</param>
    /// <returns>Whether decimal conversion is unavailable.</returns>
    private static bool OutsideDecimal(double value) => value <= (double)decimal.MinValue || value >= (double)decimal.MaxValue || SqlNumericKeys.Tiny(value);
}
