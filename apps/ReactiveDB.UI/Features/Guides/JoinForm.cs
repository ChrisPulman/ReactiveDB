// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Describes the forms that add a table by choosing its columns, and that sort the answer.</summary>
/// <param name="question">Question.</param>
/// <param name="columns">Columns that it can use.</param>
internal sealed class JoinForm(Question question, QuestionColumns columns)
{
    /// <summary>Value name of the table.</summary>
    private const string Table = "table";

    /// <summary>Value name of the column of an earlier table.</summary>
    private const string Left = "left";

    /// <summary>Value name of the column of the new table.</summary>
    private const string Right = "right";

    /// <summary>Value name of the choice to keep all rows.</summary>
    private const string Keeps = "keeps";

    /// <summary>Value name of the sort key.</summary>
    private const string Key = "key";

    /// <summary>Value name of the direction.</summary>
    private const string Descending = "descending";

    /// <summary>Asks for a table and the columns that connect it.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="database">Every table of the source.</param>
    /// <returns>The changed question, or null when the user canceled.</returns>
    internal async Task<Question?> JoinAsync(AppShell shell, IReadOnlyList<TableModel> database)
    {
        var tables = new List<FormChoice>(database.Count);
        foreach (var model in database)
        {
            tables.Add(new(GuideTables.Name(model.Item), model));
        }

        var used = new List<FormChoice>();
        foreach (var (column, _) in columns.All())
        {
            used.Add(new(columns.Name(column), column));
        }

        var spec = new FormSpec(
            "Add a table",
            "Add",
            [
                FormField.Choice(Table, "Table", [.. tables]) with { IsRequired = true },
                FormField.Choice(Left, "Rows belong together when this column", [.. used]) with { IsRequired = true },
                FormField.Choice(Right, "is equal to this column of the new table") with
                {
                    IsRequired = true,
                    DependsOn = [Table],
                    Load = static (values, _) => Task.FromResult<IReadOnlyList<FormChoice>>(Columns(values.Choice<TableModel>(Table))),
                },
                FormField.Check(Keeps, "Also show rows without a partner in the new table"),
            ]);
        if (await FormDialog.ShowAsync(shell, spec) is not { } result || result.Choice<TableModel>(Table) is not { } table || result.Choice<QuestionColumn>(Left) is not { } left)
        {
            return null;
        }

        var added = new QuestionTable(RelationHints.Alias(question, table.Item.Name), table.Item.Name, table.Item.Schema, table.Item.Database)
        {
            Links = [new(left, result.Text(Right))],
            KeepsAll = result.Flag(Keeps),
        };
        return question with { Tables = [.. question.Tables, added] };
    }

    /// <summary>Asks how to sort the answer.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="index">Position, or -1 for a new sort key.</param>
    /// <returns>The changed question, or null when the user canceled.</returns>
    internal async Task<Question?> SortAsync(AppShell shell, int index)
    {
        var labels = SqlList.Map(question.Fields.Count == 0 ? columns.Fields() : question.Fields, static field => field.Label);
        var sort = index < 0 ? new(labels[^1], true) : question.Sorts[index];
        var spec = new FormSpec(
            index < 0 ? "Add sorting" : "Change sorting",
            index < 0 ? "Add" : "Change",
            [
                FormField.Choice(Key, "Sort by", FormChoice.From(labels)) with { Default = sort.Label },
                FormField.Choice(Descending, "Order", new("Largest, latest or Z first", true), new("Smallest, earliest or A first", false)) with { Default = sort.Descending },
            ]);
        return await FormDialog.ShowAsync(shell, spec) is { } values
            ? question with { Sorts = question.Sorts.Put(index, new(values.Text(Key), values.Choice<bool>(Descending))) }
            : null;
    }

    /// <summary>Lists the columns of a table.</summary>
    /// <param name="table">Table, or null.</param>
    /// <returns>Choices.</returns>
    private static FormChoice[] Columns(TableModel? table) => table is null ? [] : SqlList.Map(table.Columns, static column => new FormChoice(column.Name));
}
