// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Converts the text values of conditions to the types of their columns.</summary>
internal static class FilterValues
{
    /// <summary>Converts a condition. A date compared with a date and time stands for the whole day.</summary>
    /// <param name="source">Source.</param>
    /// <param name="column">Column.</param>
    /// <param name="filter">Condition.</param>
    /// <returns>Conditions that must all hold.</returns>
    /// <exception cref="ArgumentException">A value does not suit the column. The message can be shown as it is.</exception>
    internal static IReadOnlyList<ColumnFilter> Convert(GuideSource source, ColumnModel column, QuestionFilter filter)
    {
        var format = source.Format(column);
        return format.Kind is ValueKind.Timestamp or ValueKind.Instant && AreDays(filter.Values) && Days(filter) is { } days
            ? SqlList.Map(days, day => new ColumnFilter(column, day.Operator, [Parse(column, format, Text(day.Day))]))
            : [new(column, filter.Operator, SqlList.Map(filter.Values, value => IsText(filter.Operator) ? value : Parse(column, format, value)))];
    }

    /// <summary>Writes a value that a person typed for a column.</summary>
    /// <param name="source">Source.</param>
    /// <param name="column">Column.</param>
    /// <param name="value">Typed text.</param>
    /// <returns>The SQL literal with the type of the column.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Literal(GuideSource source, ColumnModel column, string value) => source.Dialect.Literal(Parse(column, source.Format(column), value), column.Type);

    /// <summary>Reports whether a comparison searches a part of a text.</summary>
    /// <param name="comparison">Comparison.</param>
    /// <returns>Whether values stay text for every column type.</returns>
    private static bool IsText(FilterOperator comparison) => comparison is FilterOperator.Contains or FilterOperator.StartsWith or FilterOperator.EndsWith;

    /// <summary>Converts one value.</summary>
    /// <param name="column">Column.</param>
    /// <param name="format">Rules of the column.</param>
    /// <param name="value">Text without regional formats.</param>
    /// <returns>The typed value.</returns>
    /// <exception cref="ArgumentException">The value does not suit the column.</exception>
    private static object? Parse(ColumnModel column, ColumnFormat format, string value)
    {
        var parsed = ValueParser.Parse(value, format, null, CultureInfo.InvariantCulture);
        Require.That(parsed.IsValid, $"{column.Name}: {parsed.Error}");
        return parsed.Value;
    }

    /// <summary>Reports whether every value is a date without a time.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Whether each one stands for a whole day.</returns>
    private static bool AreDays(IReadOnlyList<string> values)
    {
        foreach (var value in values)
        {
            if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                return false;
            }
        }

        return values.Count != 0;
    }

    /// <summary>Writes a day.</summary>
    /// <param name="day">Day.</param>
    /// <returns>The date with the start of the day.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Text(DateOnly day) => string.Create(CultureInfo.InvariantCulture, $"{day:yyyy-MM-dd} 00:00:00");

    /// <summary>Replaces comparisons with whole days by comparisons with their first moments.</summary>
    /// <param name="filter">Condition with dates.</param>
    /// <returns>Comparisons, or null when the comparison needs no change.</returns>
    private static IReadOnlyList<(FilterOperator Operator, DateOnly Day)>? Days(QuestionFilter filter)
    {
        var first = DateOnly.Parse(filter.Values[0], CultureInfo.InvariantCulture);
        return filter.Operator switch
        {
            FilterOperator.Equal => [(FilterOperator.GreaterOrEqual, first), (FilterOperator.Less, first.AddDays(1))],
            FilterOperator.Greater => [(FilterOperator.GreaterOrEqual, first.AddDays(1))],
            FilterOperator.LessOrEqual => [(FilterOperator.Less, first.AddDays(1))],
            FilterOperator.GreaterOrEqual or FilterOperator.Less => [(filter.Operator, first)],
            FilterOperator.Between when filter.Values.Count > 1 =>
                [(FilterOperator.GreaterOrEqual, first), (FilterOperator.Less, DateOnly.Parse(filter.Values[1], CultureInfo.InvariantCulture).AddDays(1))],
            _ => null,
        };
    }
}
