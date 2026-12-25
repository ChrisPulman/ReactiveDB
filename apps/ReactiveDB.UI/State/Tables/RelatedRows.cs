// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Tables;

/// <summary>Finds the rows to which a row refers and the rows that refer to it.</summary>
internal static class RelatedRows
{
    /// <summary>Rules for key values, whose texts are only shown.</summary>
    private static readonly ColumnFormat Plain = new(ValueKind.Untyped, typeof(object));

    /// <summary>Finds the foreign key that contains a column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column name.</param>
    /// <returns>The key, or null.</returns>
    internal static ForeignKeyModel? KeyOf(TableModel table, string column)
    {
        foreach (var key in table.ForeignKeys)
        {
            if (IsComplete(key) && NameList.Contains(key.Columns, column))
            {
                return key;
            }
        }

        return null;
    }

    /// <summary>Lists the rows to which a row refers.</summary>
    /// <param name="table">Table.</param>
    /// <param name="row">Values of the row in the column order of the table.</param>
    /// <returns>One link for each foreign key that has a value.</returns>
    internal static List<RowLink> Outgoing(TableModel table, object?[] row)
    {
        var links = new List<RowLink>();
        foreach (var key in table.ForeignKeys)
        {
            if (IsComplete(key) && Conditions(table, key.Columns, row, key.TargetColumns) is { } conditions)
            {
                links.Add(new($"Go to {key.Target.Name} {Values(conditions)}", key.Target, conditions));
            }
        }

        return links;
    }

    /// <summary>Lists the rows that refer to a row.</summary>
    /// <param name="table">Table.</param>
    /// <param name="referring">Other tables with foreign keys to it.</param>
    /// <param name="row">Values of the row in the column order of the table.</param>
    /// <returns>One link for each foreign key of another table, or of the same one.</returns>
    internal static List<RowLink> Incoming(TableModel table, IReadOnlyList<TableModel> referring, object?[] row)
    {
        var links = new List<RowLink>();
        Add(table);
        foreach (var other in referring)
        {
            Add(other);
        }

        return links;

        void Add(TableModel other)
        {
            foreach (var key in other.ForeignKeys)
            {
                if (IsComplete(key) && IsSame(key.Target, table.Item) && Conditions(table, key.TargetColumns, row, key.Columns) is { } conditions)
                {
                    links.Add(new($"Rows of {other.Item.Name} with this {string.Join(", ", key.Columns)}", other.Item, conditions));
                }
            }
        }
    }

    /// <summary>Reports whether every column of a key has a counterpart.</summary>
    /// <param name="key">Foreign key.</param>
    /// <returns>Whether the key can be followed.</returns>
    private static bool IsComplete(ForeignKeyModel key) => key.Columns.Count != 0 && key.Columns.Count == key.TargetColumns.Count;

    /// <summary>Compares catalog entries by name.</summary>
    /// <param name="left">First table.</param>
    /// <param name="right">Second table.</param>
    /// <returns>Whether they are the same table. A missing schema matches any.</returns>
    private static bool IsSame(CatalogItem left, CatalogItem right) =>
        left.Name == right.Name && left.Database == right.Database && (left.Schema is null || right.Schema is null || left.Schema == right.Schema);

    /// <summary>Creates conditions that compare columns with the values of a row.</summary>
    /// <param name="table">Table of the row.</param>
    /// <param name="sources">Columns of the row.</param>
    /// <param name="row">Values.</param>
    /// <param name="targets">Columns of the related rows.</param>
    /// <returns>The conditions, or null when a value is missing or not saved.</returns>
    private static List<FilterCondition>? Conditions(TableModel table, IReadOnlyList<string> sources, object?[] row, IReadOnlyList<string> targets)
    {
        var conditions = new List<FilterCondition>(sources.Count);
        for (var index = 0; index < sources.Count; index++)
        {
            var position = Position(table, sources[index]);
            if (position < 0 || position >= row.Length || row[position] is not { } value || value is DefaultValue or RejectedText)
            {
                return null;
            }

            conditions.Add(FilterParser.FromValue(new(targets[index], table.Columns[position].Type), Plain, value));
        }

        return conditions;
    }

    /// <summary>Finds a column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="name">Column name.</param>
    /// <returns>Its position, or -1.</returns>
    private static int Position(TableModel table, string name)
    {
        for (var column = 0; column < table.Columns.Count; column++)
        {
            if (table.Columns[column].Name == name)
            {
                return column;
            }
        }

        return -1;
    }

    /// <summary>Writes the values of conditions.</summary>
    /// <param name="conditions">Conditions.</param>
    /// <returns>Text such as <c>5</c>.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Values(List<FilterCondition> conditions) => string.Join(", ", conditions.ConvertAll(static condition => CellText.Preview(condition.Inputs[0])));
}
