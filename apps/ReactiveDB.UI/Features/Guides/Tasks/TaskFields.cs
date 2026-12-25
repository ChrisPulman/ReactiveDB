// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides.Tasks;

/// <summary>Choices that several tasks share.</summary>
internal static class TaskFields
{
    /// <summary>Value name of the column with the numbers.</summary>
    internal const string Value = "value";

    /// <summary>Value name of the column that forms groups.</summary>
    internal const string Group = "group";

    /// <summary>Value name of the column that puts rows into an order.</summary>
    internal const string Order = "order";

    /// <summary>Value name of the total.</summary>
    internal const string Total = "total";

    /// <summary>Value name of the period.</summary>
    internal const string Period = "period";

    /// <summary>Value name of a number of rows.</summary>
    internal const string Count = "count";

    /// <summary>Largest number of rows, parts or days that can be entered.</summary>
    private const int Largest = 1_000_000;

    /// <summary>Periods that follow each other.</summary>
    private static readonly DatePeriod[] Periods = [DatePeriod.Month, DatePeriod.Day, DatePeriod.Week, DatePeriod.Quarter, DatePeriod.Year, DatePeriod.Hour];

    /// <summary>Offers the totals.</summary>
    /// <param name="hasRows">Whether the number of rows is offered.</param>
    /// <returns>The field.</returns>
    internal static FormField TotalField(bool hasRows)
    {
        FormChoice[] totals = [new("Sum", TotalKind.Sum), new("Average", TotalKind.Average), new("Smallest value", TotalKind.Minimum), new("Largest value", TotalKind.Maximum)];
        return FormField.Choice(Total, "Show", hasRows ? [new("Number of rows", TotalKind.Rows), .. totals] : totals);
    }

    /// <summary>Reports whether the total needs a column with numbers.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Whether it is not the number of rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool NeedsValue(FormValues values) => values.Choice<TotalKind>(Total) is not TotalKind.Rows;

    /// <summary>Offers a period for a chosen date.</summary>
    /// <param name="form">Form.</param>
    /// <param name="id">Value name.</param>
    /// <param name="column">Value name of the column.</param>
    /// <returns>The field, which is visible only for dates.</returns>
    internal static FormField PeriodField(GuideForm form, string id, string column) => PeriodField(id) with
    {
        IsVisible = values => IsDate(form, values, column),
    };

    /// <summary>Offers a period.</summary>
    /// <param name="id">Value name.</param>
    /// <returns>The field.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static FormField PeriodField(string id) =>
        FormField.Choice(id, "For each", Array.ConvertAll(Periods, static period => new FormChoice(QuestionText.Period(period), period)));

    /// <summary>Reports whether a chosen column holds dates.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="column">Value name of the column.</param>
    /// <returns>Whether periods apply.</returns>
    internal static bool IsDate(GuideForm form, FormValues values, string column) =>
        values.Choice<object>(GuideForm.Table) is not null && form.Find(values, column) is { } model && QuestionColumns.IsDate(form.Source.Format(model).Kind);

    /// <summary>Explains how to write a value of a chosen column.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="column">Value name of the column.</param>
    /// <returns>One sentence, or an empty string for values that are written as they are read.</returns>
    internal static string WritingHint(GuideForm form, FormValues values, string column)
    {
        if (values.Choice<TableModel>(GuideForm.Table) is not { } table || form.Find(values, column) is not { } model)
        {
            return string.Empty;
        }

        if (ColumnFit.Score(form.Source, table, model, ColumnUse.Date) != ColumnFit.None)
        {
            return "Write dates as 2024-01-31.";
        }

        return form.Source.Format(model).Kind is ValueKind.Number or ValueKind.Real ? "Write decimals with a point, such as 1.5." : string.Empty;
    }

    /// <summary>Asks for a whole number.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="value">First value.</param>
    /// <returns>The field.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static FormField WholeField(string id, string label, int value) => FormField.Number(id, label, value) with { IsWhole = true, IsRequired = true, Minimum = 1, Maximum = Largest };

    /// <summary>Reads a whole number.</summary>
    /// <param name="values">Values.</param>
    /// <param name="id">Value name.</param>
    /// <returns>The number.</returns>
    /// <exception cref="ArgumentException">There is no positive whole number.</exception>
    internal static int Whole(FormValues values, string id) => values.Number(id) is { } number and >= 1 and <= Largest && number == decimal.Truncate(number)
        ? (int)number
        : throw new ArgumentException($"Enter a whole number from 1 to {Largest:N0}.");

    /// <summary>Writes the value of a group, which is the start of a period for dates.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="column">Value name of the column.</param>
    /// <param name="period">Value name of the period.</param>
    /// <returns>The SQL expression.</returns>
    internal static string GroupValue(GuideForm form, FormValues values, string column, string period)
    {
        var value = form.Value(values, column);
        return IsDate(form, values, column) ? form.Parts.Period(value, values.Choice<DatePeriod>(period)) : value;
    }

    /// <summary>Names a group.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="column">Value name of the column.</param>
    /// <param name="period">Value name of the period.</param>
    /// <returns>Display text.</returns>
    internal static string GroupName(GuideForm form, FormValues values, string column, string period)
    {
        var name = form.Name(values, column);
        return IsDate(form, values, column) ? $"{QuestionText.Period(values.Choice<DatePeriod>(period))} of {name}" : name;
    }

    /// <summary>Names a total.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>Display text.</returns>
    internal static string TotalName(GuideForm form, FormValues values)
    {
        var total = values.Choice<TotalKind>(Total);
        return QuestionText.Value(new(string.Empty) { Total = total, Column = total is TotalKind.Rows ? null : new(string.Empty, form.Name(values, Value)) });
    }
}
