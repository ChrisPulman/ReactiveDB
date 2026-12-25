// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Tables;

/// <summary>Selects and names the comparisons that suit a column, and writes conditions as plain sentences.</summary>
internal static class FilterText
{
    /// <summary>Values named by a condition with a list.</summary>
    private const int NamedValues = 3;

    /// <summary>Characters of a value in a condition.</summary>
    private const int ValueLength = 40;

    /// <summary>Comparisons that ignore the value.</summary>
    private static readonly ImmutableArray<FilterOperator> Presence = [FilterOperator.IsEmpty, FilterOperator.IsNotEmpty];

    /// <summary>Comparisons of one of a few values.</summary>
    private static readonly ImmutableArray<FilterOperator> Choice = [FilterOperator.OneOf, FilterOperator.Equal, FilterOperator.NotEqual, .. Presence];

    /// <summary>Comparisons of values without an order that means something.</summary>
    private static readonly ImmutableArray<FilterOperator> Identity = [FilterOperator.Equal, FilterOperator.NotEqual, FilterOperator.OneOf, .. Presence];

    /// <summary>Comparisons of text.</summary>
    private static readonly ImmutableArray<FilterOperator> Text =
        [FilterOperator.Contains, FilterOperator.Equal, FilterOperator.NotEqual, FilterOperator.StartsWith, FilterOperator.EndsWith, FilterOperator.OneOf, FilterOperator.Between, .. Presence];

    /// <summary>Comparisons of numbers and times.</summary>
    private static readonly ImmutableArray<FilterOperator> Order =
    [
        FilterOperator.Equal,
        FilterOperator.NotEqual,
        FilterOperator.GreaterOrEqual,
        FilterOperator.LessOrEqual,
        FilterOperator.Greater,
        FilterOperator.Less,
        FilterOperator.Between,
        FilterOperator.OneOf,
        .. Presence,
    ];

    /// <summary>Comparisons of dates with a time. A single moment is hardly ever left out, and a day cannot be.</summary>
    private static readonly ImmutableArray<FilterOperator> Moment = Order.Remove(FilterOperator.NotEqual);

    /// <summary>Comparisons of a column that keeps the type of each value.</summary>
    private static readonly ImmutableArray<FilterOperator> Any = [.. Text, FilterOperator.GreaterOrEqual, FilterOperator.LessOrEqual, FilterOperator.Greater, FilterOperator.Less];

    /// <summary>Lists the comparisons of a column, most useful first.</summary>
    /// <param name="format">Column rules.</param>
    /// <param name="hasChoices">Whether the column accepts only a few values.</param>
    /// <returns>The comparisons.</returns>
    internal static IReadOnlyList<FilterOperator> Operators(ColumnFormat format, bool hasChoices) => format.Kind switch
    {
        ValueKind.Boolean => [FilterOperator.Equal, .. Presence],
        ValueKind.Binary or ValueKind.Fixed => Presence,
        ValueKind.Json or ValueKind.Nested => [FilterOperator.Contains, .. Presence],
        _ when hasChoices => Choice,
        ValueKind.Identifier or ValueKind.Converted => Identity,
        ValueKind.Text => Text,
        ValueKind.Untyped => Any,
        ValueKind.Timestamp or ValueKind.Instant => Moment,
        _ => Order,
    };

    /// <summary>Counts the values that a comparison needs.</summary>
    /// <param name="comparison">Comparison.</param>
    /// <returns>None, one or two. A list counts as one.</returns>
    internal static int Inputs(FilterOperator comparison) => comparison switch
    {
        FilterOperator.IsEmpty or FilterOperator.IsNotEmpty => 0,
        FilterOperator.Between => 1 + 1,
        _ => 1,
    };

    /// <summary>Names a comparison.</summary>
    /// <param name="comparison">Comparison.</param>
    /// <param name="kind">Kind of the values.</param>
    /// <returns>Words that follow the column name.</returns>
    internal static string Name(FilterOperator comparison, ValueKind kind)
    {
        var isTime = kind is ValueKind.Date or ValueKind.Time or ValueKind.Timestamp or ValueKind.Instant;
        return comparison switch
        {
            FilterOperator.Equal => "is",
            FilterOperator.NotEqual => "is not",
            FilterOperator.Less => isTime ? "is before" : "is less than",
            FilterOperator.LessOrEqual => isTime ? "is on or before" : "is at most",
            FilterOperator.Greater => isTime ? "is after" : "is greater than",
            FilterOperator.GreaterOrEqual => isTime ? "is on or after" : "is at least",
            FilterOperator.Contains => "contains",
            FilterOperator.StartsWith => "starts with",
            FilterOperator.EndsWith => "ends with",
            FilterOperator.IsEmpty => "is empty",
            FilterOperator.IsNotEmpty => "is not empty",
            FilterOperator.OneOf => "is one of",
            _ => "is between",
        };
    }

    /// <summary>Writes a condition as a sentence.</summary>
    /// <param name="condition">Condition.</param>
    /// <param name="format">Rules of its column.</param>
    /// <returns>Text such as <c>price is between 5 and 10</c>.</returns>
    internal static string Describe(FilterCondition condition, ColumnFormat format)
    {
        var name = condition.Column.Name;
        var inputs = condition.Inputs;
        return condition.Operator switch
        {
            FilterOperator.Between when inputs[0].Length == 0 => Sentence(FilterOperator.LessOrEqual, inputs[1]),
            FilterOperator.Between when inputs[1].Length == 0 => Sentence(FilterOperator.GreaterOrEqual, inputs[0]),
            FilterOperator.Between => Sentence(FilterOperator.Between, $"{Shorten(inputs[0])} and {Shorten(inputs[1])}"),
            FilterOperator.OneOf => Sentence(FilterOperator.OneOf, List(inputs)),
            _ => Sentence(condition.Operator, inputs.Count == 0 ? string.Empty : Shorten(inputs[0])),
        };

        string Sentence(FilterOperator comparison, string values) => $"{name} {Name(comparison, format.Kind)} {values}".TrimEnd();
    }

    /// <summary>Lists the first values.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Text such as <c>red, green and 3 more</c>.</returns>
    private static string List(IReadOnlyList<string> values)
    {
        var names = new List<string>(NamedValues);
        for (var index = 0; index < Math.Min(values.Count, NamedValues); index++)
        {
            names.Add(Shorten(values[index]));
        }

        return values.Count > NamedValues ? $"{string.Join(", ", names)} and {values.Count - NamedValues:N0} more" : string.Join(", ", names);
    }

    /// <summary>Shortens a value to a part of one line.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Text that is never empty.</returns>
    private static string Shorten(string value)
    {
        var text = CellText.Preview(value);
        return text.Length switch
        {
            0 => "\"\"",
            > ValueLength => $"{text.AsSpan(0, ValueLength)}…",
            _ => text,
        };
    }
}
