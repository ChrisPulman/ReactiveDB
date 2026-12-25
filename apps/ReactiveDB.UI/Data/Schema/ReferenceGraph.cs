// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Which tables of a database refer to which others.</summary>
/// <param name="ignoresCase">Whether a reference can spell the name of a table with other capital letters.</param>
internal sealed class ReferenceGraph(bool ignoresCase)
{
    /// <summary>Referring tables by the table they refer to.</summary>
    private readonly Dictionary<(string Schema, string Name), List<CatalogItem>> _tables = [];

    /// <summary>Adds a reference.</summary>
    /// <param name="table">Referring table.</param>
    /// <param name="target">Table that it refers to.</param>
    internal void Add(CatalogItem table, CatalogItem target)
    {
        ref var tables = ref CollectionsMarshal.GetValueRefOrAddDefault(_tables, Key(target), out _);
        tables ??= [];
        if (tables.Count == 0 || tables[^1] != table)
        {
            tables.Add(table);
        }
    }

    /// <summary>Finds every other table that refers to one, directly or through others.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The tables, nearest first.</returns>
    internal IReadOnlyList<CatalogItem> Referring(CatalogItem table)
    {
        var found = new List<CatalogItem> { table };
        var known = new HashSet<(string Schema, string Name)> { Key(table) };
        for (var index = 0; index < found.Count; index++)
        {
            foreach (var next in _tables.GetValueOrDefault(Key(found[index])) ?? [])
            {
                if (known.Add(Key(next)))
                {
                    found.Add(next);
                }
            }
        }

        found.RemoveAt(0);
        return found;
    }

    /// <summary>Creates the key of a table.</summary>
    /// <param name="table">Table.</param>
    /// <returns>Its schema and name without regard to case.</returns>
    private (string Schema, string Name) Key(CatalogItem table)
    {
        var schema = table.Schema ?? string.Empty;
        return ignoresCase ? (schema.ToUpperInvariant(), table.Name.ToUpperInvariant()) : (schema, table.Name);
    }
}
