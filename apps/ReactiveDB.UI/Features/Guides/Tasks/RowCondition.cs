// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides.Tasks;

/// <summary>Limits a change to the rows that meet one condition.</summary>
/// <param name="form">Form.</param>
internal sealed class RowCondition(GuideForm form)
{
    /// <summary>Value name of the column.</summary>
    internal const string Column = "where";

    /// <summary>Value name of the comparison.</summary>
    private const string Comparison = "comparison";

    /// <summary>Value name of the compared value.</summary>
    private const string Value = "than";

    /// <summary>Largest number of suggested values.</summary>
    private const int Suggested = 200;

    /// <summary>Writes a condition as the dialect of the source does.</summary>
    /// <param name="form">Form.</param>
    /// <param name="table">Table.</param>
    /// <param name="column">Column.</param>
    /// <param name="filter">Comparison and values.</param>
    /// <returns>The SQL condition.</returns>
    internal static string Write(GuideForm form, TableModel table, ColumnModel column, QuestionFilter filter)
    {
        const string where = " WHERE ";
        var rows = new TableQuery(table with { Columns = [table.Columns[0]] }, [], []);
        var all = form.Source.Dialect.Select(rows);
        var some = form.Source.Dialect.Select(rows with { Filters = FilterValues.Convert(form.Source, column, filter) });
        return some[(all.Length + where.Length)..];
    }

    /// <summary>Describes the fields.</summary>
    /// <returns>The fields.</returns>
    internal FormField[] Fields() =>
    [
        form.ColumnField(Column, "Only rows whose", ColumnUse.Any, true),
        FormField.Choice(Comparison, "Comparison") with
        {
            DependsOn = [GuideForm.Table, Column],
            IsVisible = static values => GuideForm.Has(values, Column),
            Load = (values, _) => Task.FromResult<IReadOnlyList<FormChoice>>(Comparisons(values)),
        },
        FormField.EditableChoice(Value, "Value") with
        {
            DependsOn = [GuideForm.Table, Column],
            IsVisible = static values => GuideForm.Has(values, Column) && NeedsValue(values),
            Hint = values => TaskFields.WritingHint(form, values, Column),
            Load = async (values, token) => Model(values) is { } column && form.Source.Format(column).Kind is ValueKind.Text or ValueKind.Choice
                ? await ColumnValues.ReadAsync(form.Source, values.Choice<TableModel>(GuideForm.Table)!, values.Text(Column), Suggested, token).ConfigureAwait(false)
                : [],
        },
    ];

    /// <summary>Writes the condition.</summary>
    /// <param name="values">Values.</param>
    /// <returns>The SQL condition, or an empty string for all rows.</returns>
    /// <exception cref="ArgumentException">The value is missing or does not suit the column.</exception>
    internal string Write(FormValues values)
    {
        if (Model(values) is not { } column)
        {
            return string.Empty;
        }

        var text = values.Text(Value);
        if (NeedsValue(values) && text.Length == 0)
        {
            throw new ArgumentException($"Enter the value that {column.Name} is compared with.");
        }

        return Write(form, form.Model(values), column, new(values.Choice<FilterOperator>(Comparison), NeedsValue(values) ? [text] : []));
    }

    /// <summary>Describes the condition.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Text such as "where city is Oslo", or an empty string for all rows.</returns>
    internal string Describe(FormValues values)
    {
        if (Model(values) is not { } column)
        {
            return string.Empty;
        }

        var value = NeedsValue(values) ? $" {values.Text(Value)}" : string.Empty;
        return $" where {column.Name} {QuestionText.Operator(values.Choice<FilterOperator>(Comparison))}{value}";
    }

    /// <summary>Reports whether the comparison needs a value.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Whether to show the input.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool NeedsValue(FormValues values) => values.Choice<FilterOperator>(Comparison) is not (FilterOperator.IsEmpty or FilterOperator.IsNotEmpty);

    /// <summary>Gets the compared column.</summary>
    /// <param name="values">Values.</param>
    /// <returns>The definition, or null for all rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private ColumnModel? Model(FormValues values) => values.Choice<TableModel>(GuideForm.Table) is null ? null : form.Find(values, Column);

    /// <summary>Lists the comparisons with one value or none.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Choices.</returns>
    private List<FormChoice> Comparisons(FormValues values)
    {
        var choices = new List<FormChoice>();
        if (Model(values) is not { } column)
        {
            return choices;
        }

        foreach (var choice in FilterForm.Comparisons(form.Source.Format(column).Kind, false))
        {
            if (choice.Result is not (FilterOperator.Between or FilterOperator.OneOf))
            {
                choices.Add(choice);
            }
        }

        return choices;
    }
}
