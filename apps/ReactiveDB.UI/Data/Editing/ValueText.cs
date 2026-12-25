// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;
using System.Text;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Writes the text shown while a value is edited. <see cref="ValueParser"/> reads it back to the same value.</summary>
internal static class ValueText
{
    /// <summary>Formats a value for editing.</summary>
    /// <param name="value">Stored value, or null.</param>
    /// <param name="format">Column rules.</param>
    /// <returns>Complete text, empty for a missing value.</returns>
    internal static string For(object? value, ColumnFormat format) => value switch
    {
        null => string.Empty,
        string text => text,
        _ when format.Kind is ValueKind.Boolean && ValueComparer.TryNumber(value, out var number) => number == 0 ? "false" : "true",
        DateTime time => Time(time, format),
        DateTimeOffset instant when format.Kind is ValueKind.Converted => instant.ToString("HH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture),
        TimeSpan span when format.Kind is ValueKind.Converted => Interval(span),
        TimeSpan span => TimeText.Duration(span),
        BitArray bits => Bits(bits),
        Array items and not byte[] when format.Kind is ValueKind.Converted => Array(items),
        IEnumerable when format.Kind is ValueKind.Nested => NestedText.Write(value),
        _ => CellText.Format(value),
    };

    /// <summary>Formats a date and time without dropping a midnight time.</summary>
    /// <param name="time">Stored value.</param>
    /// <param name="format">Column rules.</param>
    /// <returns>ISO text, with an offset when the column stores a point in time.</returns>
    private static string Time(DateTime time, ColumnFormat format) => format.Kind switch
    {
        ValueKind.Date => time.ToString(TimeText.DatePattern, CultureInfo.InvariantCulture),
        ValueKind.Instant => $"{time.ToString(TimeText.TimestampPattern, CultureInfo.InvariantCulture)}+00:00",
        _ => time.ToString(TimeText.TimestampPattern, CultureInfo.InvariantCulture),
    };

    /// <summary>Formats an interval in the form that servers read.</summary>
    /// <param name="value">Interval.</param>
    /// <returns>Days and a time.</returns>
    private static string Interval(TimeSpan value)
    {
        var rest = TimeText.Duration(value - TimeSpan.FromDays(value.Days));
        return value.Days == 0 ? rest : string.Create(CultureInfo.InvariantCulture, $"{value.Days} days {rest}");
    }

    /// <summary>Formats a bit string.</summary>
    /// <param name="bits">Bits in order.</param>
    /// <returns>Zeros and ones.</returns>
    private static string Bits(BitArray bits)
    {
        var text = new StringBuilder(bits.Length);
        for (var index = 0; index < bits.Length; index++)
        {
            _ = text.Append(bits[index] ? '1' : '0');
        }

        return text.ToString();
    }

    /// <summary>Formats an array in the PostgreSQL form.</summary>
    /// <param name="items">Array with one or more dimensions.</param>
    /// <returns>Elements in braces.</returns>
    private static string Array(Array items)
    {
        var text = new StringBuilder();
        Append(text, items, new int[items.Rank], 0);
        return text.ToString();
    }

    /// <summary>Appends one dimension of an array.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="items">Array.</param>
    /// <param name="indices">Current position in the outer dimensions.</param>
    /// <param name="dimension">Dimension to write.</param>
    private static void Append(StringBuilder text, Array items, int[] indices, int dimension)
    {
        _ = text.Append('{');
        for (var index = 0; index < items.GetLength(dimension); index++)
        {
            _ = index == 0 ? text : text.Append(',');
            indices[dimension] = index + items.GetLowerBound(dimension);
            if (dimension + 1 < items.Rank)
            {
                Append(text, items, indices, dimension + 1);
                continue;
            }

            _ = items.GetValue(indices) is { } item ? text.Append(Quoted(item)) : text.Append("NULL");
        }

        _ = text.Append('}');
    }

    /// <summary>Quotes an array element.</summary>
    /// <param name="item">Element.</param>
    /// <returns>A number as it is, and any other value in quotes.</returns>
    private static string Quoted(object item) => CellText.IsNumeric(item)
        ? CellText.Format(item)
        : $"\"{For(item, new(ValueKind.Converted, item.GetType())).Replace("\\", @"\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
}
