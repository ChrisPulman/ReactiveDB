// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Classifies numeric IEEE values and represented calendar values.</summary>
internal static class SqlFinite
{
    /// <summary>Checks whether an operand has a finite value.</summary>
    /// <param name="value">Numeric, date or timestamp operand.</param>
    /// <returns>Boxed Boolean.</returns>
    internal static object Finite(object value) => SqlComparison.Box(double.IsFinite(Number(value, true)))!;

    /// <summary>Checks either sign of infinity.</summary>
    /// <param name="value">Numeric, date or timestamp operand.</param>
    /// <returns>Boxed Boolean.</returns>
    internal static object Infinite(object value) => SqlComparison.Box(double.IsInfinity(Number(value, true)))!;

    /// <summary>Checks IEEE not-a-number values.</summary>
    /// <param name="value">Numeric operand.</param>
    /// <returns>Boxed Boolean.</returns>
    internal static object NaN(object value) => SqlComparison.Box(double.IsNaN(Number(value, false)))!;

    /// <summary>Validates the input domain without converting floating-point values to decimal.</summary>
    /// <param name="value">Operand.</param>
    /// <param name="calendar">Whether calendar values are accepted.</param>
    /// <returns>Floating-point classification operand.</returns>
    /// <exception cref="FormatException">Unsupported input type.</exception>
    private static double Number(object value, bool calendar)
    {
        if (calendar && value is DateOnly or DateTime)
        {
            return 0;
        }

        if (value is Int128 wide)
        {
            return (double)wide;
        }

        return SqlComparison.IsNumber(value)
            ? Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture)
            : throw new FormatException("Expected a compatible numeric or calendar operand.");
    }
}
