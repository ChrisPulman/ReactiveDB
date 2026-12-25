// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>The tables that refer to a changed table, with the types of their columns kept equal to the keys they refer to.</summary>
internal sealed class ReferencingTables
{
    /// <summary>Requested type of each changed column by table and column name.</summary>
    private readonly Dictionary<(string Table, string Column), string> _types = [];

    /// <summary>Source rules.</summary>
    private readonly DiffRules _rules;

    /// <summary>Initializes a new instance of the <see cref="ReferencingTables"/> class.</summary>
    /// <param name="rules">Source rules.</param>
    /// <param name="before">Stored definition of the changed table.</param>
    /// <param name="after">Requested definition with current names.</param>
    /// <param name="renamed">Renamed columns of the changed table.</param>
    internal ReferencingTables(DiffRules rules, TableModel before, TableModel after, SqlRename renamed)
    {
        _rules = rules;
        var stored = rules.Relation(before.Item);
        var tables = new List<TableModel>(before.ReferencedBy.Count);
        foreach (var other in before.ReferencedBy)
        {
            if (rules.Relation(other.Item) == stored)
            {
                continue;
            }

            tables.Add(other with
            {
                ReferencedBy = [],
                ForeignKeys = SqlList.Map(other.ForeignKeys, key => rules.Relation(key.Target) == stored
                    ? key with { Target = after.Item, TargetColumns = renamed.Names(key.TargetColumns) }
                    : key),
            });
        }

        CollectTypes(before, after);
        var requested = FollowAll(tables);
        var all = new (TableModel Before, TableModel After)[tables.Count];
        for (var index = 0; index < all.Length; index++)
        {
            all[index] = (tables[index], requested[index]);
        }

        All = all;
    }

    /// <summary>Gets every table that refers to the changed one directly or through others.</summary>
    internal IReadOnlyList<(TableModel Before, TableModel After)> All { get; }

    /// <summary>Gets the tables whose columns change.</summary>
    internal IReadOnlyList<(TableModel Before, TableModel After)> Changed => Array.FindAll([.. All], static table => !ReferenceEquals(table.Before, table.After));

    /// <summary>Reports whether a reference accepts both types.</summary>
    /// <param name="left">First type.</param>
    /// <param name="right">Second type.</param>
    /// <returns>Whether they can be the two sides of a reference.</returns>
    private bool Refers(string left, string right) => _rules.Refers is not { } refers || refers(left, right);

    /// <summary>Collects the columns whose new type does not match the old one.</summary>
    /// <param name="before">Stored definition of the changed table.</param>
    /// <param name="after">Requested definition.</param>
    private void CollectTypes(TableModel before, TableModel after)
    {
        var name = _rules.Relation(after.Item);
        foreach (var column in after.Columns)
        {
            var stored = column.Original is { } original ? before.Column(original) : null;
            if (stored is not null && !Refers(stored.Type, column.Type))
            {
                _types[(name, column.Name)] = column.Type;
            }
        }
    }

    /// <summary>Copies the types of changed keys until every table fits. References in a circle end after one round for each table.</summary>
    /// <param name="tables">Stored definitions.</param>
    /// <returns>Requested definitions in the same order.</returns>
    private TableModel[] FollowAll(List<TableModel> tables)
    {
        TableModel[] requested = [.. tables];
        var remaining = _types.Count == 0 ? 0 : requested.Length + 1;
        while (remaining > 0)
        {
            var hasChanged = false;
            for (var index = 0; index < requested.Length; index++)
            {
                var table = Follow(requested[index]);
                hasChanged |= !ReferenceEquals(table, requested[index]);
                requested[index] = table;
            }

            remaining = hasChanged ? remaining - 1 : 0;
        }

        return requested;
    }

    /// <summary>Copies the types of changed keys to the columns that refer to them.</summary>
    /// <param name="table">Referring table.</param>
    /// <returns>The changed table, or the same one when every type fits.</returns>
    private TableModel Follow(TableModel table)
    {
        ColumnModel[]? columns = null;
        var name = _rules.Relation(table.Item);
        foreach (var key in table.ForeignKeys)
        {
            var target = _rules.Relation(key.Target);
            for (var index = 0; index < key.TargetColumns.Count; index++)
            {
                var column = table.Column(key.Columns[index]);
                if (column is null || !_types.TryGetValue((target, key.TargetColumns[index]), out var type) || Refers(column.Type, type))
                {
                    continue;
                }

                columns ??= [.. table.Columns];
                columns[Array.IndexOf(columns, column)] = column with { Type = type };
                _types[(name, column.Name)] = type;
            }
        }

        return columns is null ? table : table with { Columns = columns };
    }
}
