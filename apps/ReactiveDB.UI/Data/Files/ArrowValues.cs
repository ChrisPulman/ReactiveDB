// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Turns the values that only Arrow files have into those that every part of the application shows, compares and stores.</summary>
internal static class ArrowValues
{
    /// <summary>Microseconds in a millisecond, and nanoseconds in a microsecond.</summary>
    private const int Thousand = 1000;

    /// <summary>Base of decimal numbers.</summary>
    private const int Ten = 10;

    /// <summary>Converts the values of a row.</summary>
    /// <param name="row">Row of the file.</param>
    /// <returns>The same row when nothing has to change.</returns>
    internal static IReadOnlyDictionary<string, object?> Convert(IReadOnlyDictionary<string, object?> row)
    {
        Dictionary<string, object?>? changed = null;
        foreach (var (name, value) in row)
        {
            var converted = Convert(value);
            if (ReferenceEquals(converted, value))
            {
                continue;
            }

            changed ??= new(row, StringComparer.Ordinal);
            changed[name] = converted;
        }

        return changed ?? row;
    }

    /// <summary>Converts a value and the parts of lists and structures.</summary>
    /// <param name="value">Value of the file.</param>
    /// <returns>The same object when it is known everywhere.</returns>
    private static object? Convert(object? value) => value switch
    {
        ArrowDecimalValue { Scale: < 0 } number => new OrcDecimal(number.Coefficient * BigInteger.Pow(Ten, -number.Scale), 0),
        ArrowDecimalValue number => new OrcDecimal(number.Coefficient, number.Scale),
        ArrowYearMonthInterval interval => new Interval(interval.Months, 0, 0),
        ArrowDayTimeInterval interval => new Interval(0, interval.Days, (long)interval.Milliseconds * Thousand),
        ArrowMonthDayNanosecondInterval interval when interval.Nanoseconds % Thousand == 0 => new Interval(interval.Months, interval.Days, interval.Nanoseconds / Thousand),
        ArrowMonthDayNanosecondInterval interval => string.Create(CultureInfo.InvariantCulture, $"{interval.Months} months {interval.Days} days {interval.Nanoseconds} nanoseconds"),
        IReadOnlyDictionary<string, object?> fields => Convert(fields),
        object?[] items => ConvertAll(items),
        _ => value,
    };

    /// <summary>Converts the items of a list.</summary>
    /// <param name="items">Items.</param>
    /// <returns>The same list when nothing has to change.</returns>
    private static object?[] ConvertAll(object?[] items)
    {
        object?[]? changed = null;
        for (var index = 0; index < items.Length; index++)
        {
            var converted = Convert(items[index]);
            if (ReferenceEquals(converted, items[index]))
            {
                continue;
            }

            changed ??= [.. items];
            changed[index] = converted;
        }

        return changed ?? items;
    }
}
