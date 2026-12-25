// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Describes a question and its parts in plain words.</summary>
internal static class QuestionText
{
    /// <summary>Describes a question in one sentence.</summary>
    /// <param name="question">Question.</param>
    /// <returns>A complete sentence.</returns>
    internal static string Describe(Question question)
    {
        if (question.Tables.Count == 0)
        {
            return "Choose a table to begin.";
        }

        var parts = new List<string> { $"{Capitalize(Subject(question))} of {Tables(question)}" };
        if (question.Filters.Count != 0)
        {
            parts.Add($"where {List(SqlList.Map(question.Filters, Filter))}");
        }

        if (question.Sorts.Count != 0)
        {
            parts.Add($"sorted by {List(SqlList.Map(question.Sorts, Sort))}");
        }

        if (question.Limit != 0)
        {
            parts.Add(question.Limit == 1 ? "only the first row" : $"only the first {question.Limit:N0} rows");
        }

        return $"{string.Join(", ", parts)}.";
    }

    /// <summary>Describes a column of the answer with its name.</summary>
    /// <param name="field">Column of the answer.</param>
    /// <returns>Text such as <c>Total sales (sum of quantity × price)</c>.</returns>
    internal static string Field(QuestionField field)
    {
        var value = Value(field);
        return string.Equals(value, field.Label, StringComparison.OrdinalIgnoreCase) ? value : $"{field.Label} ({value})";
    }

    /// <summary>Describes the value of a column of the answer.</summary>
    /// <param name="field">Column of the answer.</param>
    /// <returns>Text such as <c>sum of quantity × price</c>, which is also the suggested name.</returns>
    internal static string Value(QuestionField field)
    {
        var value = field switch
        {
            { Column: { } column } => column.Name,
            { Calculation: { } calculation } => Calculation(calculation),
            _ => field.Formula ?? string.Empty,
        };
        value = field.Period is DatePeriod.None ? value : $"{Period(field.Period)} of {value}";
        return field.Total switch
        {
            TotalKind.Rows => "number of rows",
            TotalKind.Distinct => $"number of different {value}",
            TotalKind.Sum => $"sum of {value}",
            TotalKind.Average => $"average of {value}",
            TotalKind.Minimum => $"smallest {value}",
            TotalKind.Maximum => $"largest {value}",
            _ => value,
        };
    }

    /// <summary>Names a period.</summary>
    /// <param name="period">Period.</param>
    /// <returns>Text in lower case.</returns>
    internal static string Period(DatePeriod period) => period switch
    {
        DatePeriod.MonthOfYear => "month number",
        DatePeriod.DayOfWeek => "weekday number",
        DatePeriod.HourOfDay => "hour of the day",
        DatePeriod.None => "exact value",
        _ => SqlParts.Unit(period),
    };

    /// <summary>Describes a condition.</summary>
    /// <param name="filter">Condition.</param>
    /// <returns>Text such as <c>status is open</c>.</returns>
    internal static string Filter(QuestionFilter filter)
    {
        var name = filter.Column?.Name ?? filter.Label ?? string.Empty;
        var first = filter.Values.Count == 0 ? string.Empty : filter.Values[0];
        return filter.Operator switch
        {
            FilterOperator.Between when filter.Values.Count > 1 => $"{name} is between {first} and {filter.Values[1]}",
            FilterOperator.OneOf => $"{name} is one of {string.Join(SqlList.Comma, filter.Values)}",
            FilterOperator.IsEmpty or FilterOperator.IsNotEmpty => $"{name} {Operator(filter.Operator)}",
            _ => $"{name} {Operator(filter.Operator)} {first}",
        };
    }

    /// <summary>Names a comparison.</summary>
    /// <param name="comparison">Comparison.</param>
    /// <returns>Words between the name and the value.</returns>
    internal static string Operator(FilterOperator comparison) => comparison switch
    {
        FilterOperator.Equal => "is",
        FilterOperator.NotEqual => "is not",
        FilterOperator.Less => "is less than",
        FilterOperator.LessOrEqual => "is at most",
        FilterOperator.Greater => "is greater than",
        FilterOperator.GreaterOrEqual => "is at least",
        FilterOperator.Contains => "contains",
        FilterOperator.StartsWith => "starts with",
        FilterOperator.EndsWith => "ends with",
        FilterOperator.IsEmpty => "is empty",
        FilterOperator.IsNotEmpty => "is not empty",
        FilterOperator.OneOf => "is one of",
        _ => "is between",
    };

    /// <summary>Describes a sort key.</summary>
    /// <param name="sort">Sort key.</param>
    /// <returns>Text such as <c>city</c> or <c>Total sales, largest first</c>.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Sort(QuestionSort sort) => sort.Descending ? $"{sort.Label} from the largest" : sort.Label;

    /// <summary>Describes a calculation.</summary>
    /// <param name="calculation">Calculation.</param>
    /// <returns>Text such as <c>quantity × price</c>.</returns>
    internal static string Calculation(Calculation calculation)
    {
        var left = calculation.Left.Name;
        var right = calculation.Right?.Name ?? $"{calculation.Number:0.############}";
        return calculation.Kind switch
        {
            CalculationKind.Multiply => $"{left} × {right}",
            CalculationKind.Divide => $"{left} ÷ {right}",
            CalculationKind.Add => $"{left} + {right}",
            CalculationKind.Subtract => $"{left} − {right}",
            CalculationKind.Percent => $"{left} in percent of {right}",
            CalculationKind.Days => $"days from {left} to {right}",
            _ => $"{left} with {right}",
        };
    }

    /// <summary>Joins texts with commas and a final "and".</summary>
    /// <param name="items">Texts.</param>
    /// <returns>One text.</returns>
    internal static string List(IReadOnlyList<string> items) => items.Count switch
    {
        0 => string.Empty,
        1 => items[0],
        _ => $"{string.Join(SqlList.Comma, [.. items], 0, items.Count - 1)} and {items[^1]}",
    };

    /// <summary>Describes the columns of the answer.</summary>
    /// <param name="question">Question.</param>
    /// <returns>Text without a capital letter.</returns>
    private static string Subject(Question question)
    {
        var totals = new List<string>();
        var values = new List<string>();
        foreach (var field in question.Fields)
        {
            (field.Total is TotalKind.None ? values : totals).Add(Field(field));
        }

        if (totals.Count != 0)
        {
            return values.Count == 0 ? List(totals) : $"{List(totals)} for each {List(values)}";
        }

        var columns = values.Count == 0 ? "every column" : List(values);
        return question.IsDistinct ? $"every different combination of {columns}" : columns;
    }

    /// <summary>Starts a sentence with a capital letter unless it starts with a name.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The sentence.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Capitalize(string text) => text.Length == 0 ? text : string.Concat(text[..1].ToUpperInvariant(), text.AsSpan(1));

    /// <summary>Names the tables.</summary>
    /// <param name="question">Question with at least one table.</param>
    /// <returns>Text such as <c>orders with stores and customers</c>.</returns>
    private static string Tables(Question question)
    {
        var tables = question.Tables;
        var others = new List<string>(tables.Count);
        for (var index = 1; index < tables.Count; index++)
        {
            others.Add(tables[index].KeepsAll ? $"any {tables[index].Alias}" : tables[index].Alias);
        }

        if (question.Fields.Count == 0)
        {
            return List([tables[0].Alias, .. others]);
        }

        return others.Count == 0 ? tables[0].Alias : $"{tables[0].Alias} with {List(others)}";
    }
}
