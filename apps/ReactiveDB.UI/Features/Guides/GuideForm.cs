// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Offers the tables and columns of a source to a task, and reads the chosen ones.</summary>
/// <param name="source">Source.</param>
/// <param name="tables">Every table and view.</param>
/// <param name="start">Table or view to start with, or null.</param>
internal sealed class GuideForm(GuideSource source, IReadOnlyList<TableModel> tables, CatalogItem? start)
{
    /// <summary>Value name of the table.</summary>
    internal const string Table = "table";

    /// <summary>Text of the choice that leaves a column out.</summary>
    private const string Nothing = "(none)";

    /// <summary>Schema that needs no mention, or null when the names of all tables need their schema.</summary>
    private readonly string? _schema = CommonSchema(tables);

    /// <summary>Gets the source.</summary>
    internal GuideSource Source => source;

    /// <summary>Gets the writer of expressions.</summary>
    internal SqlParts Parts { get; } = new(source.Flavor, source.Dialect);

    /// <summary>Gets or sets every table and view.</summary>
    internal IReadOnlyList<TableModel> Tables { get; set; } = tables;

    /// <summary>Gets the places in documents that hold only numbers. They are found while the values are read for a choice.</summary>
    internal ConcurrentDictionary<string, bool> Numbers { get; } = new(StringComparer.Ordinal);

    /// <summary>Reports whether a column was chosen.</summary>
    /// <param name="values">Values.</param>
    /// <param name="id">Value name.</param>
    /// <returns>Whether the choice is not empty.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Has(FormValues values, string id) => values.Text(id).Length != 0;

    /// <summary>Gets the selected entries of a list.</summary>
    /// <param name="values">Values.</param>
    /// <param name="id">Value name.</param>
    /// <returns>Exact names.</returns>
    /// <exception cref="ArgumentException">Nothing is selected.</exception>
    internal static IReadOnlyList<string> Selected(FormValues values, string id) =>
        values.Columns(id) is { Count: > 0 } columns ? columns : throw new ArgumentException("Select at least one entry.");

    /// <summary>Offers the column that another field uses last or not at all, so that both fields start with different columns.</summary>
    /// <param name="field">Field with a column.</param>
    /// <param name="other">Value name of the other field.</param>
    /// <param name="canRepeat">Whether both fields can use the same column, such as a date with two periods.</param>
    /// <returns>The field.</returns>
    internal static FormField Other(FormField field, string other, bool canRepeat) => field with
    {
        DependsOn = [.. field.DependsOn, other],
        Load = async (values, token) =>
        {
            var choices = new List<FormChoice>(await field.Load!(values, token).ConfigureAwait(false));
            var used = choices.FindIndex(choice => choice.Text == values.Text(other));
            if (used < 0)
            {
                // The other field still waits for the columns of the chosen table, and starts this load again.
                return [];
            }

            var repeated = choices[used];
            choices.RemoveAt(used);
            if (canRepeat || choices.Count == 0)
            {
                choices.Add(repeated);
            }

            return choices;
        },
    };

    /// <summary>Selects the columns of a list by their names at first.</summary>
    /// <param name="field">Field with a list of columns.</param>
    /// <param name="isChecked">Reports whether a column of the chosen table starts selected.</param>
    /// <param name="table">Value name of the table.</param>
    /// <returns>The field.</returns>
    internal static FormField Checked(FormField field, Func<TableModel, string, bool> isChecked, string table = Table) => field with
    {
        Load = async (values, token) =>
        {
            var choices = new List<FormChoice>(await field.Load!(values, token).ConfigureAwait(false));
            for (var index = 0; index < choices.Count; index++)
            {
                choices[index] = choices[index] with { IsChecked = values.Choice<TableModel>(table) is { } model && isChecked(model, choices[index].Text) };
            }

            return choices;
        },
    };

    /// <summary>Finds a name for a column of the answer that the columns of a table do not use.</summary>
    /// <param name="table">Table.</param>
    /// <param name="wanted">Preferred name.</param>
    /// <returns>A free name.</returns>
    internal static string Free(TableModel table, string wanted)
    {
        var name = wanted;
        for (var suffix = 2; IsUsed(table, name); suffix++)
        {
            name = $"{wanted}_{suffix}";
        }

        return name;
    }

    /// <summary>Offers the tables that have a column for every need.</summary>
    /// <param name="uses">Needs.</param>
    /// <returns>The field.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal FormField TableField(params ReadOnlySpan<ColumnUse> uses) => TableField(Table, nameof(Table), false, null, uses);

    /// <summary>Offers tables.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="changes">Whether the table is changed, which leaves out views and attached databases.</param>
    /// <param name="other">Table that another field starts with, so that this one starts with a different table when there is one, or null.</param>
    /// <param name="uses">Needs.</param>
    /// <returns>The field.</returns>
    internal FormField TableField(string id, string label, bool changes, TableModel? other, ReadOnlySpan<ColumnUse> uses)
    {
        var choices = new List<FormChoice>();
        (TableModel? Table, int Rate) first = default;
        foreach (var table in Tables)
        {
            var rate = changes && !CanChange(table) ? ColumnFit.None : ColumnFit.Rate(source, table, uses);
            if (rate == ColumnFit.None)
            {
                continue;
            }

            choices.Add(new(GuideTables.Name(table.Item, _schema), table));
            first = !ReferenceEquals(table, other) && IsBetter((table, rate), first) ? (table, rate) : first;
        }

        return FormField.Choice(id, label, [.. choices]) with
        {
            Default = first.Table ?? other,
            IsRequired = true,
            Help = choices.Count == 0 ? $"No table of {source.Session.Name} {Missing(uses)}." : string.Empty,
        };
    }

    /// <summary>Offers the tables that can be changed and have a column for every need.</summary>
    /// <param name="uses">Needs.</param>
    /// <returns>The field.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal FormField ChangedField(params ReadOnlySpan<ColumnUse> uses) => TableField(Table, nameof(Table), true, null, uses);

    /// <summary>Offers columns, the most suitable first.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="use">Need.</param>
    /// <param name="isOptional">Whether no column can be chosen, which is the first choice.</param>
    /// <param name="table">Value name of the table.</param>
    /// <returns>The field.</returns>
    internal FormField ColumnField(string id, string label, ColumnUse use, bool isOptional = false, string table = Table) => FormField.Choice(id, label) with
    {
        DependsOn = [table],
        IsRequired = !isOptional,
        Load = (values, _) =>
        {
            var choices = Offer(values.Choice<TableModel>(table), use);
            if (isOptional)
            {
                choices.Insert(0, new(Nothing, string.Empty));
            }

            return Task.FromResult<IReadOnlyList<FormChoice>>(choices);
        },
    };

    /// <summary>Offers columns to select several of them.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="use">Need.</param>
    /// <param name="selected">Number of suitable columns that are selected at first.</param>
    /// <param name="table">Value name of the table.</param>
    /// <returns>The field.</returns>
    internal FormField ColumnsField(string id, string label, ColumnUse use, int selected, string table = Table) => FormField.Columns(id, label) with
    {
        DependsOn = [table],
        IsRequired = true,
        Load = (values, _) =>
        {
            var choices = Offer(values.Choice<TableModel>(table), use);
            for (var index = 0; index < Math.Min(selected, choices.Count); index++)
            {
                choices[index] = choices[index] with { IsChecked = true };
            }

            return Task.FromResult<IReadOnlyList<FormChoice>>(choices);
        },
    };

    /// <summary>Offers the groups of a summary. Those that divide the rows into kinds are selected at first, because the rows of one key are hardly ever a group of their own.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="selected">Largest number of columns that are selected at first.</param>
    /// <returns>The field.</returns>
    internal FormField GroupsField(string id, string label, int selected) => ColumnsField(id, label, ColumnUse.Group, 0) with
    {
        Load = (values, _) =>
        {
            var table = values.Choice<TableModel>(Table);
            var choices = Offer(table, ColumnUse.Group);
            var count = 0;
            for (var index = 0; index < choices.Count && count < selected; index++)
            {
                if (!ColumnFit.IsCategory(source, table!, choices[index].Text))
                {
                    continue;
                }

                choices[index] = choices[index] with { IsChecked = true };
                count++;
            }

            if (count == 0 && choices.Count != 0)
            {
                choices[0] = choices[0] with { IsChecked = true };
            }

            return Task.FromResult<IReadOnlyList<FormChoice>>(choices);
        },
    };

    /// <summary>Gets the chosen table.</summary>
    /// <param name="values">Values.</param>
    /// <param name="id">Value name.</param>
    /// <returns>The definition.</returns>
    /// <exception cref="ArgumentException">No table is chosen.</exception>
    internal TableModel Model(FormValues values, string id = Table) =>
        values.Choice<TableModel>(id) ?? throw new ArgumentException(Tables.Count == 0 ? "This source has no tables yet." : "No table of this source suits this task.");

    /// <summary>Writes the chosen table.</summary>
    /// <param name="values">Values.</param>
    /// <param name="id">Value name.</param>
    /// <returns>The SQL name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string From(FormValues values, string id = Table) => source.Dialect.Relation(Model(values, id).Item);

    /// <summary>Gets the definition of a chosen column.</summary>
    /// <param name="values">Values.</param>
    /// <param name="id">Value name.</param>
    /// <param name="table">Value name of the table.</param>
    /// <returns>The definition, or null when none is chosen.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ColumnModel? Find(FormValues values, string id, string table = Table) => Model(values, table).Column(values.Text(id));

    /// <summary>Gets the definition of a column that the task needs.</summary>
    /// <param name="values">Values.</param>
    /// <param name="id">Value name.</param>
    /// <param name="table">Value name of the table.</param>
    /// <returns>The definition.</returns>
    /// <exception cref="ArgumentException">No column is chosen, or the chosen one belongs to the table that was chosen before.</exception>
    internal ColumnModel Definition(FormValues values, string id, string table = Table) => Find(values, id, table) ?? throw new ArgumentException("Choose the columns first.");

    /// <summary>Gets the name of a chosen column.</summary>
    /// <param name="values">Values.</param>
    /// <param name="id">Value name.</param>
    /// <param name="table">Value name of the table.</param>
    /// <returns>The exact name.</returns>
    /// <exception cref="ArgumentException">No column is chosen.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Name(FormValues values, string id, string table = Table) => Definition(values, id, table).Name;

    /// <summary>Writes a chosen column.</summary>
    /// <param name="values">Values.</param>
    /// <param name="id">Value name.</param>
    /// <param name="table">Value name of the table.</param>
    /// <returns>The SQL expression.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Value(FormValues values, string id, string table = Table) => source.Dialect.Column(Name(values, id, table));

    /// <summary>Writes a column where it is read.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>The SQL name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Read(string name) => source.Dialect.Column(name);

    /// <summary>Writes the name of a column of the answer.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The keyword and the SQL name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string As(string name) => $" AS {source.Dialect.Column(name)}";

    /// <summary>Writes text.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The SQL literal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Literal(string text) => source.Dialect.Literal(text);

    /// <summary>Finds the schema that all tables share.</summary>
    /// <param name="tables">Tables and views.</param>
    /// <returns>The schema, or the usual one of ReactiveDB when there are several.</returns>
    private static string? CommonSchema(IReadOnlyList<TableModel> tables)
    {
        var schema = tables.Count == 0 ? null : tables[0].Item.Schema;
        foreach (var table in tables)
        {
            if (table.Item.Schema != schema)
            {
                return NativeNames.DefaultSchema;
            }
        }

        return schema;
    }

    /// <summary>Reports whether the rows of a table can be changed here.</summary>
    /// <param name="table">Table or view.</param>
    /// <returns>Whether it is a writable table of the primary database.</returns>
    private static bool CanChange(TableModel table) => table is { Item: { Kind: CatalogKind.Table, Database: null }, ReadOnlyReason: null };

    /// <summary>Reports whether a table has a column, without regard to case.</summary>
    /// <param name="table">Table.</param>
    /// <param name="name">Name.</param>
    /// <returns>Whether the name is used.</returns>
    private static bool IsUsed(TableModel table, string name)
    {
        foreach (var column in table.Columns)
        {
            if (column.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Selects the table that a form shows first: the one that the user started with, one of the opened database, the one with the best columns, or the largest one.</summary>
    /// <param name="table">Table or view and how well it suits.</param>
    /// <param name="first">Best table so far, or null.</param>
    /// <returns>Whether the table is a better start.</returns>
    private bool IsBetter((TableModel Table, int Rate) table, (TableModel? Table, int Rate) first)
    {
        if (first.Table is null || IsStart(table.Table.Item))
        {
            return true;
        }

        var isHome = GuideTables.IsHome(source.Session, table.Table.Item);
        return !IsStart(first.Table.Item)
            && (isHome, table.Rate, table.Table.Rows ?? 0).CompareTo((GuideTables.IsHome(source.Session, first.Table.Item), first.Rate, first.Table.Rows ?? 0)) > 0;
    }

    /// <summary>Tells why no table can be offered.</summary>
    /// <param name="uses">Needs.</param>
    /// <returns>End of a sentence about the tables.</returns>
    private string Missing(ReadOnlySpan<ColumnUse> uses)
    {
        foreach (var use in uses)
        {
            var isMissing = true;
            foreach (var table in Tables)
            {
                isMissing &= ColumnFit.Rate(source, table, [use]) == ColumnFit.None;
            }

            if (isMissing)
            {
                return $"has {ColumnFit.Describe(use)}";
            }
        }

        return "suits this task";
    }

    /// <summary>Reports whether the user started with a table.</summary>
    /// <param name="item">Table or view.</param>
    /// <returns>Whether the names are equal. The schema of the primary database can be left out.</returns>
    private bool IsStart(CatalogItem item) =>
        start is not null && item.Name == start.Name && item.Database == start.Database && (start.Schema is null || item.Schema is null || item.Schema == start.Schema);

    /// <summary>Lists the columns that suit a need, the best first.</summary>
    /// <param name="table">Table, or null.</param>
    /// <param name="use">Need.</param>
    /// <returns>Choices with the column names as values.</returns>
    private List<FormChoice> Offer(TableModel? table, ColumnUse use)
    {
        var rated = new List<(int Score, int Position, ColumnModel Column)>();
        for (var index = 0; index < (table?.Columns.Count ?? 0); index++)
        {
            var column = table!.Columns[index];
            if (ColumnFit.Score(source, table, column, use) is not ColumnFit.None and var score)
            {
                rated.Add((score, index, column));
            }
        }

        rated.Sort(static (left, right) => left.Score == right.Score ? left.Position.CompareTo(right.Position) : right.Score.CompareTo(left.Score));
        return rated.ConvertAll(static entry => new FormChoice(entry.Column.Name, entry.Column.Name, entry.Column.Type.ToLowerInvariant()));
    }
}
