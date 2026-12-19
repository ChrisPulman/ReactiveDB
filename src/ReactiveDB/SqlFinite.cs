// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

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

    /// <summary>Reads the sign bit, including for negative zero and signed NaNs.</summary>
    /// <param name="value">Numeric operand.</param>
    /// <returns>Boxed Boolean.</returns>
    internal static object SignBit(object value) => SqlComparison.Box(double.IsNegative(Number(value, false)))!;

    /// <summary>Moves one representable number toward a target of the same or a wider precision.</summary>
    /// <param name="source">Starting value.</param>
    /// <param name="target">Direction of movement.</param>
    /// <returns>Adjacent number or null for missing operands.</returns>
    internal static object? NextAfter(object? source, object? target)
    {
        if (source is null || target is null)
        {
            return null;
        }

        return source is float single && target is float direction
            ? (object)Step(single, direction)
            : Step(Number(source, false), Number(target, false));
    }

    /// <summary>Validates the input domain without converting floating-point values to decimal.</summary>
    /// <param name="value">Operand.</param>
    /// <param name="calendar">Whether calendar values are accepted.</param>
    /// <returns>Floating-point classification operand.</returns>
    /// <exception cref="FormatException">Unsupported input type.</exception>
    internal static double Number(object value, bool calendar)
    {
        if (calendar && SqlExtendedTemporal.IsCalendar(value))
        {
            return value switch
            {
                SqlExtendedTemporal { IsInfinite: true, Count: < 0 } => double.NegativeInfinity,
                SqlExtendedTemporal { IsInfinite: true } => double.PositiveInfinity,
                _ => 0,
            };
        }

        if (value is Int128 wide)
        {
            return (double)wide;
        }

        if (value is SqlExactDecimal exact)
        {
            return exact.ToDouble();
        }

        return SqlComparison.IsNumber(value)
            ? Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture)
            : throw new FormatException("Expected a compatible numeric or calendar operand.");
    }

    /// <summary>Preserves the target sign for equal zeros and propagates unordered operands.</summary>
    /// <typeparam name="T">IEEE floating-point type.</typeparam>
    /// <param name="source">Starting value.</param>
    /// <param name="target">Direction of movement.</param>
    /// <returns>Next representable value or the equal target.</returns>
    private static T Step<T>(T source, T target)
        where T : IFloatingPointIeee754<T>
    {
        if (source < target)
        {
            return T.BitIncrement(source);
        }

        if (source > target)
        {
            return T.BitDecrement(source);
        }

        return T.IsNaN(source) ? source : target;
    }
}
