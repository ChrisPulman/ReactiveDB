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
        TableModel? first = null;
        foreach (var model in database)
        {
            tables.Add(new(GuideTables.Name(model.Item), model));
            first ??= RelationHints.For(question, model, database) is null ? null : model;
        }

        var spec = new FormSpec(
            "Add a table",
            "Add",
            [
                FormField.Choice(Table, "Table", [.. tables]) with { IsRequired = true, Default = first },
                FormField.Choice(Left, "Rows belong together when this column") with
                {
                    IsRequired = true,
                    DependsOn = [Table],
                    Load = (values, _) => Task.FromResult<IReadOnlyList<FormChoice>>(Used(Hint(values, database))),
                },
                FormField.Choice(Right, "is equal to this column of the new table") with
                {
                    IsRequired = true,
                    DependsOn = [Table],
                    Load = (values, _) => Task.FromResult<IReadOnlyList<FormChoice>>(Added(values.Choice<TableModel>(Table), Hint(values, database))),
                },
                FormField.Check(Keeps, "Also show rows without a partner in the new table"),
            ]);
        if (await FormDialog.ShowAsync(shell, spec) is not { } result || result.Choice<TableModel>(Table) is not { } table || result.Choice<QuestionColumn>(Left) is not { } left)
        {
            return null;
        }

        var link = new QuestionLink(left, result.Text(Right));
        var added = new QuestionTable(RelationHints.Alias(question, table.Item.Name), table.Item.Name, table.Item.Schema, table.Item.Database)
        {
            // A relation can need more than the two columns that the form shows.
            Links = Hint(result, database) is { Table.Links: [var suggested, ..] links } && suggested == link ? links : [link],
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

    /// <summary>Lists the columns of a new table.</summary>
    /// <param name="table">Table, or null.</param>
    /// <param name="hint">Suggested connection, or null.</param>
    /// <returns>Choices, with the suggested one selected.</returns>
    private static List<FormChoice> Added(TableModel? table, RelationHint? hint)
    {
        var choices = Start(hint);
        foreach (var column in table?.Columns ?? [])
        {
            choices.Add(new(column.Name, column.Name, string.Empty, column.Name == hint?.Table.Links[0].Column));
        }

        return choices;
    }

    /// <summary>Starts a list of columns. Without a suggestion the user has to choose, because any other column would only look like one.</summary>
    /// <param name="hint">Suggested connection, or null.</param>
    /// <returns>The first choices.</returns>
    private static List<FormChoice> Start(RelationHint? hint) => hint is null ? [new("(choose a column)", string.Empty, string.Empty, true)] : [];

    /// <summary>Finds the connection to suggest for the chosen table.</summary>
    /// <param name="values">Values.</param>
    /// <param name="database">Every table of the source.</param>
    /// <returns>The suggestion, or null.</returns>
    private RelationHint? Hint(FormValues values, IReadOnlyList<TableModel> database) => values.Choice<TableModel>(Table) is { } table ? RelationHints.For(question, table, database) : null;

    /// <summary>Lists the columns of the tables that the question already has.</summary>
    /// <param name="hint">Suggested connection, or null.</param>
    /// <returns>Choices, with the suggested one selected.</returns>
    private List<FormChoice> Used(RelationHint? hint)
    {
        var choices = Start(hint);
        foreach (var (column, _) in columns.All())
        {
            choices.Add(new(columns.Name(column), column, string.Empty, column == hint?.Table.Links[0].Left));
        }

        return choices;
    }
}
