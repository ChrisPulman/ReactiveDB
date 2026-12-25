// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Orders tables so that referenced rows exist before the rows that refer to them.</summary>
internal static class TableOrder
{
    /// <summary>Sorts tables by their references. Tables that refer to each other keep their order.</summary>
    /// <param name="tables">Tables.</param>
    /// <returns>Referenced tables before the tables with the references.</returns>
    internal static List<TableModel> Sort(IReadOnlyList<TableModel> tables)
    {
        var sorted = new List<TableModel>(tables.Count);
        var visited = new HashSet<TableModel>(ReferenceEqualityComparer.Instance);
        foreach (var table in tables)
        {
            Visit(table, tables, visited, sorted);
        }

        return sorted;
    }

    /// <summary>Finds the tables that refer to another one of the list, or that another one refers to.</summary>
    /// <param name="tables">Tables.</param>
    /// <returns>Related tables in their order.</returns>
    internal static List<TableModel> Related(IReadOnlyList<TableModel> tables)
    {
        var related = new HashSet<TableModel>(ReferenceEqualityComparer.Instance);
        foreach (var table in tables)
        {
            foreach (var key in table.ForeignKeys)
            {
                foreach (var candidate in tables)
                {
                    if (ReferenceEquals(candidate, table) || !IsTarget(candidate, key))
                    {
                        continue;
                    }

                    _ = related.Add(table);
                    _ = related.Add(candidate);
                }
            }
        }

        var found = new List<TableModel>(related.Count);
        foreach (var table in tables)
        {
            if (related.Contains(table))
            {
                found.Add(table);
            }
        }

        return found;
    }

    /// <summary>Reports whether a reference leads to a table.</summary>
    /// <param name="table">Table.</param>
    /// <param name="key">Reference.</param>
    /// <returns>Whether the names are the same.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsTarget(TableModel table, ForeignKeyModel key) =>
        table.Item.Name == key.Target.Name && (table.Item.Schema is null || key.Target.Schema is null || table.Item.Schema == key.Target.Schema);

    /// <summary>Adds a table after the tables that it refers to.</summary>
    /// <param name="table">Table.</param>
    /// <param name="tables">All tables.</param>
    /// <param name="visited">Tables that were started.</param>
    /// <param name="sorted">Receives the order.</param>
    private static void Visit(TableModel table, IReadOnlyList<TableModel> tables, HashSet<TableModel> visited, List<TableModel> sorted)
    {
        if (!visited.Add(table))
        {
            return;
        }

        foreach (var key in table.ForeignKeys)
        {
            foreach (var candidate in tables)
            {
                if (IsTarget(candidate, key))
                {
                    Visit(candidate, tables, visited, sorted);
                }
            }
        }

        sorted.Add(table);
    }
}
