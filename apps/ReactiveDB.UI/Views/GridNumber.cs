// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Views;

/// <summary>A number that stays exact as long as a decimal can hold it.</summary>
/// <param name="Exact">Decimal value.</param>
/// <param name="Real">Approximate value, used when the decimal is not exact.</param>
/// <param name="IsExact">Whether the decimal value is used.</param>
internal readonly record struct GridNumber(decimal Exact, double Real, bool IsExact) : IComparable<GridNumber>
{
    /// <summary>Compares two numbers.</summary>
    /// <param name="left">First number.</param>
    /// <param name="right">Second number.</param>
    /// <returns>Whether the first one is smaller.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static bool operator <(GridNumber left, GridNumber right) => left.CompareTo(right) < 0;

    /// <summary>Compares two numbers.</summary>
    /// <param name="left">First number.</param>
    /// <param name="right">Second number.</param>
    /// <returns>Whether the first one is larger.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static bool operator >(GridNumber left, GridNumber right) => left.CompareTo(right) > 0;

    /// <summary>Compares two numbers.</summary>
    /// <param name="left">First number.</param>
    /// <param name="right">Second number.</param>
    /// <returns>Whether the first one is not larger.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static bool operator <=(GridNumber left, GridNumber right) => left.CompareTo(right) <= 0;

    /// <summary>Compares two numbers.</summary>
    /// <param name="left">First number.</param>
    /// <param name="right">Second number.</param>
    /// <returns>Whether the first one is not smaller.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static bool operator >=(GridNumber left, GridNumber right) => left.CompareTo(right) >= 0;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int CompareTo(GridNumber other) => IsExact && other.IsExact ? Exact.CompareTo(other.Exact) : Real.CompareTo(other.Real);

    /// <inheritdoc/>
    public override string ToString() => IsExact ? Exact.ToString("#,0.######", CultureInfo.CurrentCulture) : Real.ToString("#,0.######", CultureInfo.CurrentCulture);

    /// <summary>Reads a numeric value.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>The number, or null for other values.</returns>
    internal static GridNumber? From(object? value) => value switch
    {
        int number => new(number, number, true),
        long number => new(number, number, true),
        decimal number => new(number, (double)number, true),
        double number => new(0, number, false),
        float number => new(0, number, false),
        _ when CellText.IsNumeric(value) => Parse(CellText.Format(value)),
        _ => null,
    };

    /// <summary>Adds a number.</summary>
    /// <param name="other">Number.</param>
    /// <returns>The sum.</returns>
    internal GridNumber Plus(in GridNumber other)
    {
        var real = Real + other.Real;
        if (!IsExact || !other.IsExact)
        {
            return new(0, real, false);
        }

        // A sum beyond the range of decimals continues as an approximate number.
        const double limit = 7.9e28;
        return Math.Abs(real) < limit ? new(Exact + other.Exact, real, true) : new(0, real, false);
    }

    /// <summary>Divides by a count.</summary>
    /// <param name="count">Positive count.</param>
    /// <returns>The average.</returns>
    internal GridNumber Over(long count) => new(IsExact ? Exact / count : 0, Real / count, IsExact);

    /// <summary>Reads the invariant text of a number.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The number, or null for text such as NaN that is no decimal and no real number.</returns>
    private static GridNumber? Parse(string text)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var real))
        {
            return null;
        }

        return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var exact) ? new(exact, real, true) : new(0, real, false);
    }
}
