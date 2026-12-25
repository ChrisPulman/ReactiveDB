// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Tables;

/// <summary>Turns typed texts and cell values into conditions.</summary>
internal static class FilterParser
{
    /// <summary>Message for a missing value.</summary>
    private const string Missing = "Enter a value.";

    /// <summary>Time between the last instant of a day that every source can store and the next day.</summary>
    private static readonly TimeSpan Precision = TimeSpan.FromMicroseconds(1);

    /// <summary>Creates a condition from typed texts.</summary>
    /// <param name="column">Column.</param>
    /// <param name="format">Column rules.</param>
    /// <param name="comparison">Comparison.</param>
    /// <param name="inputs">Typed texts. A list has one text for each value.</param>
    /// <returns>The condition, or what to correct and the position of the text.</returns>
    internal static (FilterCondition? Condition, string? Error, int Input) Parse(ColumnModel column, ColumnFormat format, FilterOperator comparison, IReadOnlyList<string> inputs)
    {
        if (FilterText.Inputs(comparison) == 0)
        {
            return (ForPresence(column, format, comparison), null, 0);
        }

        if (comparison is FilterOperator.Contains or FilterOperator.StartsWith or FilterOperator.EndsWith)
        {
            return inputs[0].Length == 0 ? (null, Missing, 0) : Accept([inputs[0]], comparison, [inputs[0]]);
        }

        var (texts, values, error, position) = ParseAll(format, inputs, comparison is FilterOperator.OneOf);
        if (error is not null)
        {
            return (null, error, position);
        }

        if (values.TrueForAll(static value => value is null))
        {
            return (null, Missing, 0);
        }

        var (actual, bounds) = Widen(comparison, texts, values, format.Kind);
        return Accept(texts, actual, bounds);

        (FilterCondition? Condition, string? Error, int Input) Accept(IReadOnlyList<string> typed, FilterOperator evaluated, IReadOnlyList<object?> arguments) =>
            (new(column, comparison, typed, new(column, evaluated, arguments)), null, 0);
    }

    /// <summary>Creates a condition from the value of a cell.</summary>
    /// <param name="column">Column.</param>
    /// <param name="format">Column rules.</param>
    /// <param name="value">Stored value.</param>
    /// <param name="comparison">Comparison with the value. Only equality works with a missing value.</param>
    /// <returns>The condition.</returns>
    internal static FilterCondition FromValue(ColumnModel column, ColumnFormat format, object? value, FilterOperator comparison = FilterOperator.Equal)
    {
        if (value is null)
        {
            return ForPresence(column, format, comparison is FilterOperator.NotEqual ? FilterOperator.IsNotEmpty : FilterOperator.IsEmpty);
        }

        return new(column, comparison, [ValueText.For(value, format)], new(column, comparison, [value]));
    }

    /// <summary>Creates a condition about cells without a value. A text without characters looks empty too.</summary>
    /// <param name="column">Column.</param>
    /// <param name="format">Column rules.</param>
    /// <param name="comparison">Whether empty or other cells are accepted.</param>
    /// <returns>The condition.</returns>
    private static FilterCondition ForPresence(ColumnModel column, ColumnFormat format, FilterOperator comparison) =>
        new(column, comparison, [], new(column, comparison, format.Kind is ValueKind.Text ? [string.Empty] : []));

    /// <summary>Reads the texts of a condition.</summary>
    /// <param name="format">Column rules.</param>
    /// <param name="inputs">Typed texts.</param>
    /// <param name="skipsEmpty">Whether empty texts are left out.</param>
    /// <returns>The used texts and their values, or what to correct and its position.</returns>
    private static (List<string> Texts, List<object?> Values, string? Error, int Position) ParseAll(ColumnFormat format, IReadOnlyList<string> inputs, bool skipsEmpty)
    {
        // The size of the column does not limit what can be compared with it.
        var rules = format with { Length = 0, Precision = 0 };
        var texts = new List<string>(inputs.Count);
        var values = new List<object?>(inputs.Count);
        for (var index = 0; index < inputs.Count; index++)
        {
            var (value, error) = ParseText(inputs[index], rules);
            if (error is not null)
            {
                return (texts, values, error, index);
            }

            if (value is null && skipsEmpty)
            {
                continue;
            }

            texts.Add(inputs[index]);
            values.Add(value);
        }

        return (texts, values, null, 0);
    }

    /// <summary>Reads one text.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Rules without a size.</param>
    /// <returns>The value, which is null without a text, or what to correct.</returns>
    private static (object? Value, string? Error) ParseText(string text, ColumnFormat format)
    {
        if (text.Length == 0)
        {
            return (null, null);
        }

        var parsed = ValueParser.Parse(text, format);
        return (parsed.Value, parsed.Error);
    }

    /// <summary>Extends a day to all of its times when the column stores times.</summary>
    /// <param name="comparison">Chosen comparison.</param>
    /// <param name="texts">Typed texts.</param>
    /// <param name="values">Their values.</param>
    /// <param name="kind">Kind of the column.</param>
    /// <returns>The comparison and values that include the whole day.</returns>
    private static (FilterOperator Operator, IReadOnlyList<object?> Values) Widen(FilterOperator comparison, List<string> texts, List<object?> values, ValueKind kind)
    {
        if (kind is not (ValueKind.Timestamp or ValueKind.Instant))
        {
            return (comparison, values);
        }

        var last = texts.Count - 1;
        var isDay = texts[last].Length != 0 && !texts[last].Contains(':', StringComparison.Ordinal) && !texts[last].Contains('T', StringComparison.Ordinal);
        return comparison switch
        {
            FilterOperator.Equal when isDay => (FilterOperator.Between, [values[0], EndOf(values[0])]),
            FilterOperator.Between when isDay => (comparison, [values[0], EndOf(values[last])]),
            FilterOperator.LessOrEqual or FilterOperator.Greater when isDay => (comparison, [EndOf(values[0])]),
            _ => (comparison, values),
        };
    }

    /// <summary>Finds the last instant of the day that starts at a value.</summary>
    /// <param name="value">Start of the day.</param>
    /// <returns>A value of the same type.</returns>
    private static object? EndOf(object? value) => value switch
    {
        DateTime time => time.AddDays(1) - Precision,
        DateTimeOffset instant => instant.AddDays(1) - Precision,

        // Text that starts with the day continues with a space or a T, and both come before this letter.
        string text => $"{text}Z",
        _ => value,
    };
}
