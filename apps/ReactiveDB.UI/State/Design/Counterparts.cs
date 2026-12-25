// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Finds the tables of one structure by the names of another one.</summary>
internal sealed class Counterparts
{
    /// <summary>Tables by name in lower case. Several names can differ only in their letter case.</summary>
    private readonly Dictionary<(CatalogKind Kind, string Schema, string Name), List<TableModel>> _tables = [];

    /// <summary>Initializes a new instance of the <see cref="Counterparts"/> class.</summary>
    /// <param name="tables">Tables and views.</param>
    internal Counterparts(IReadOnlyList<TableModel> tables)
    {
        foreach (var table in tables)
        {
            ref var same = ref CollectionsMarshal.GetValueRefOrAddDefault(_tables, Key(table.Item), out _);
            same ??= [];
            same.Add(table);
        }
    }

    /// <summary>Gets the tables that were not taken.</summary>
    internal IEnumerable<TableModel> Remaining
    {
        get
        {
            foreach (var same in _tables.Values)
            {
                foreach (var table in same)
                {
                    yield return table;
                }
            }
        }
    }

    /// <summary>Finds a table and removes it from the remaining ones. The same letter case is preferred.</summary>
    /// <param name="item">Name.</param>
    /// <returns>The table, or null.</returns>
    internal TableModel? Take(CatalogItem item)
    {
        if (!_tables.TryGetValue(Key(item), out var same) || same.Count == 0)
        {
            return null;
        }

        var index = Math.Max(0, same.FindIndex(table => table.Item.Name == item.Name));
        var found = same[index];
        same.RemoveAt(index);
        return found;
    }

    /// <summary>Identifies a table.</summary>
    /// <param name="item">Table.</param>
    /// <returns>Its kind, schema and name.</returns>
    private static (CatalogKind Kind, string Schema, string Name) Key(CatalogItem item) =>
        (item.Kind, item.Schema?.ToUpperInvariant() ?? string.Empty, item.Name.ToUpperInvariant());
}
