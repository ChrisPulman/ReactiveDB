// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Converts stored values to positions on an axis.</summary>
internal static class ChartValue
{
    /// <summary>Name of the group of missing values.</summary>
    internal const string Missing = "(empty)";

    /// <summary>Longest name of a group.</summary>
    private const int NameLength = 120;

    /// <summary>Length of the shortest text that holds a date.</summary>
    private const int DateLength = 10;

    /// <summary>Longest text that holds a date with a time.</summary>
    private const int MomentLength = 35;

    /// <summary>Position of the first hyphen of a date.</summary>
    private const int Hyphen = 4;

    /// <summary>Reads a number.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>The number, or not a number for every other value.</returns>
    internal static double Number(object? value) => value switch
    {
        double number => double.IsFinite(number) ? number : double.NaN,
        decimal number => (double)number,
        int number => number,
        long number => number,
        float number => float.IsFinite(number) ? number : double.NaN,
        BigInteger number => (double)number,
        Int128 number => (double)number,
        UInt128 number => (double)number,
        ExactDecimal number => Scaled(number.Coefficient, number.Scale),
        AvroDecimal number => Scaled(number.UnscaledValue, number.Scale),
        OrcDecimal number => Scaled(number.UnscaledValue, number.Scale),
        IConvertible number when IsNumber(number) => number.ToDouble(CultureInfo.InvariantCulture),
        _ => double.NaN,
    };

    /// <summary>Tells whether a value is a number.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>Whether it can be drawn on an axis of numbers.</returns>
    internal static bool IsNumber(object value) => value is IConvertible convertible
        ? convertible.GetTypeCode() is >= TypeCode.SByte and <= TypeCode.Decimal
        : value is BigInteger or Int128 or UInt128 or ExactDecimal or AvroDecimal or OrcDecimal;

    /// <summary>Reads a point in time.</summary>
    /// <param name="value">Stored value, or text in the form that databases without date types use.</param>
    /// <returns>Seconds since 1970, or not a number for every other value.</returns>
    internal static double Seconds(object? value) => value switch
    {
        DateTime time => Seconds(time.Ticks),
        DateTimeOffset time => Seconds(time.UtcTicks),
        DateOnly date => Seconds(date.ToDateTime(default).Ticks),
        NanosecondTimestamp time => Seconds(CellTime.Text(time)),
        OrcTimestamp time => Seconds(CellTime.Text(time)),
        string text when IsDate(text) && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var time) => Seconds(time.Ticks),
        _ => double.NaN,
    };

    /// <summary>Returns a point in time.</summary>
    /// <param name="seconds">Seconds since 1970.</param>
    /// <returns>The time, limited to the years that can be displayed.</returns>
    internal static DateTime Time(double seconds)
    {
        var ticks = DateTime.UnixEpoch.Ticks + (seconds * TimeSpan.TicksPerSecond);
        return ticks >= DateTime.MaxValue.Ticks ? DateTime.MaxValue : new((long)Math.Max(0, ticks), DateTimeKind.Utc);
    }

    /// <summary>Names a group.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>Short text.</returns>
    internal static string Name(object? value) => value switch
    {
        null => Missing,
        string { Length: 0 } => "(blank)",
        string { Length: <= NameLength } text => text,
        _ => CellText.Format(value, NameLength),
    };

    /// <summary>Converts a value for an axis.</summary>
    /// <param name="kind">Kind of the axis.</param>
    /// <param name="value">Stored value.</param>
    /// <returns>Seconds since 1970, a number, or not a number.</returns>
    internal static double Place(AxisKind kind, object? value) => kind is AxisKind.Time ? Seconds(value) : Number(value);

    /// <summary>Places a value on the axis of its column.</summary>
    /// <param name="column">Column, or null for the position of the row.</param>
    /// <param name="row">Values in column order.</param>
    /// <param name="position">Position of the row.</param>
    /// <returns>The place, or not a number for a missing value.</returns>
    internal static double Place(ChartColumn? column, object?[] row, long position)
    {
        if (column is null)
        {
            return position;
        }

        var value = Cell(row, column);
        return Place(column.Kind, value);
    }

    /// <summary>Reads a cell. A row can be shorter than the list of columns.</summary>
    /// <param name="row">Values in column order.</param>
    /// <param name="column">Column.</param>
    /// <returns>The value, or null.</returns>
    internal static object? Cell(object?[] row, ChartColumn column) => column.Index < row.Length ? row[column.Index] : null;

    /// <summary>Tells whether text starts like a date, before the slower conversion is tried.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Whether it starts with a year and a hyphen.</returns>
    private static bool IsDate(string text) => text.Length is >= DateLength and <= MomentLength && text[Hyphen] is '-' && char.IsAsciiDigit(text[0]) && char.IsAsciiDigit(text[DateLength - 1]);

    /// <summary>Converts ticks.</summary>
    /// <param name="ticks">Ticks since the year 1.</param>
    /// <returns>Seconds since 1970.</returns>
    private static double Seconds(long ticks) => (ticks - DateTime.UnixEpoch.Ticks) / (double)TimeSpan.TicksPerSecond;

    /// <summary>Converts an exact number that no .NET type can hold.</summary>
    /// <param name="value">Unscaled integer.</param>
    /// <param name="scale">Digits after the point.</param>
    /// <returns>The nearest real number.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static double Scaled(BigInteger value, int scale) => double.Parse(CellNumber.Scaled(value, scale), CultureInfo.InvariantCulture);
}
