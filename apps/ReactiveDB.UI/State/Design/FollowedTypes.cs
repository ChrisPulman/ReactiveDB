// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Finds columns that get another type together with the column of another table that they refer to.</summary>
/// <param name="stored">Stored definition of the referring table.</param>
/// <param name="wanted">Requested definition.</param>
/// <param name="find">Finds the change of another table, or null when it does not change.</param>
internal sealed class FollowedTypes(TableModel stored, TableModel wanted, Func<CatalogItem, StructureDifference?> find)
{
    /// <summary>Gets a sentence for each column.</summary>
    internal List<string> Details { get; } = [];

    /// <summary>Describes the table as it is after the other tables have changed.</summary>
    /// <returns>The definition.</returns>
    internal TableModel Apply()
    {
        ColumnModel[] columns = [.. stored.Columns];
        foreach (var key in stored.ForeignKeys)
        {
            if (find(key.Target) is not { Stored: { } before, Wanted: { } after })
            {
                continue;
            }

            for (var index = 0; index < key.TargetColumns.Count; index++)
            {
                if (before.Column(key.TargetColumns[index])?.Type != after.Column(key.TargetColumns[index])?.Type)
                {
                    Follow(columns, key.Columns[index], after.Item.Name);
                }
            }
        }

        return stored with { Columns = columns };
    }

    /// <summary>Gives a column its requested type.</summary>
    /// <param name="columns">Columns of the table.</param>
    /// <param name="name">Column name.</param>
    /// <param name="target">Table that changes the type.</param>
    private void Follow(ColumnModel[] columns, string name, string target)
    {
        var position = Array.FindIndex(columns, column => column.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (position < 0 || wanted.Column(name) is not { } requested || requested.Type == columns[position].Type)
        {
            return;
        }

        Details.Add($"Change column {name}: {columns[position].Type} becomes {requested.Type}, together with {target}");
        columns[position] = columns[position] with { Type = requested.Type };
    }
}
