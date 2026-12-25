// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Data.Results;

/// <summary>Orders the values of a list: numbers, times, then other text without regard to case. Missing values come last.</summary>
internal static class ValueOrder
{
    /// <summary>Characters of a long value that decide its place.</summary>
    private const int KeyLength = 200;

    /// <summary>Calculates the order of the values of a column.</summary>
    /// <param name="keys">Values in their present order, converted by <see cref="Key"/>.</param>
    /// <param name="isDescending">Whether the largest value comes first.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Positions of the values in their new order. Equal values keep their order.</returns>
    /// <exception cref="OperationCanceledException">The order is no longer needed.</exception>
    internal static int[] Sort(object?[] keys, bool isDescending, CancellationToken cancellationToken)
    {
        if (Array.Exists(keys, static key => key is double))
        {
            // Numbers of different types can be compared only after all of them were converted in the same way.
            keys = Array.ConvertAll(keys, static key => key is long or decimal ? Convert.ToDouble(key, CultureInfo.InvariantCulture) : key);
        }

        var order = new int[keys.Length];
        for (var index = 0; index < order.Length; index++)
        {
            order[index] = index;
        }

        try
        {
            Array.Sort(order, (left, right) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = Compare(keys[left], keys[right], isDescending);
                return result == 0 ? left.CompareTo(right) : result;
            });
        }
        catch (InvalidOperationException error) when (error.InnerException is OperationCanceledException)
        {
            // Sorting wraps what a comparison throws.
            throw new OperationCanceledException(error.InnerException.Message, error, cancellationToken);
        }

        return order;
    }

    /// <summary>Converts a value to one of the few types that are compared.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>A number, a time, an interval, the start of a text, or null.</returns>
    internal static object? Key(object? value) => value switch
    {
        string { Length: > KeyLength } text => text[..KeyLength],
        null or string or long or decimal or double or DateTime or Interval => value,
        _ => Number(value) ?? Time(value) ?? CellText.Format(value, KeyLength),
    };

    /// <summary>Converts a number.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>An exact number when the type allows it, a floating-point number, or null for other values.</returns>
    private static object? Number(object value) => value switch
    {
        sbyte or byte or short or ushort or int or uint => Convert.ToInt64(value, CultureInfo.InvariantCulture),
        ulong number => (decimal)number,
        _ => ChartValue.IsNumber(value) ? ChartValue.Number(value) : null,
    };

    /// <summary>Converts a date or time.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>A time, its ticks, or null for other values.</returns>
    private static object? Time(object value) => value switch
    {
        DateOnly date => date.ToDateTime(default),
        DateTimeOffset time => time.UtcDateTime,
        TimeOnly time => time.Ticks,
        TimeSpan time => time.Ticks,
        _ => null,
    };

    /// <summary>Compares two converted values.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <param name="isDescending">Whether the largest value comes first.</param>
    /// <returns>A negative number when the first value comes first.</returns>
    private static int Compare(object? left, object? right, bool isDescending)
    {
        if (left is null || right is null)
        {
            return (left is null ? 1 : 0) - (right is null ? 1 : 0);
        }

        var result = Compare(left, right);
        return isDescending ? -result : result;
    }

    /// <summary>Compares two converted values that are not missing.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>A negative number when the first value is smaller.</returns>
    private static int Compare(object left, object right) => (left, right) switch
    {
        (long number, long other) => number.CompareTo(other),
        (double number, double other) => number.CompareTo(other),
        (long or decimal, long or decimal) => Convert.ToDecimal(left, CultureInfo.InvariantCulture).CompareTo(Convert.ToDecimal(right, CultureInfo.InvariantCulture)),
        (DateTime time, DateTime other) => time.CompareTo(other),
        (Interval interval, Interval other) => interval.CompareTo(other),
        (string text, string other) => string.Compare(text, other, StringComparison.CurrentCultureIgnoreCase),
        _ => Rank(left).CompareTo(Rank(right)),
    };

    /// <summary>Orders values of different types.</summary>
    /// <param name="key">Converted value.</param>
    /// <returns>The place of its type.</returns>
    private static int Rank(object key)
    {
        const int time = 1;
        const int interval = 2;
        const int text = 3;
        return key switch
        {
            string => text,
            Interval => interval,
            DateTime => time,
            _ => 0,
        };
    }
}
