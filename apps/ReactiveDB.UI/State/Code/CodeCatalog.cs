// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Code;

/// <summary>Names of a source that an editor can offer, as they were at one moment.</summary>
/// <param name="Schemas">Schemas and databases that an editor can select.</param>
/// <param name="Tables">Tables and views with their columns and references.</param>
/// <param name="Functions">Functions and macros.</param>
internal sealed record CodeCatalog(IReadOnlyList<CatalogItem> Schemas, IReadOnlyList<TableModel> Tables, CodeFunctions Functions)
{
    /// <summary>Distance of a table that is not found without its schema.</summary>
    private const int Far = 2;

    /// <summary>Gets a catalog without names.</summary>
    internal static CodeCatalog Empty { get; } = new([], [], new([]));

    /// <summary>Reports whether a table is found without its schema.</summary>
    /// <param name="item">Table.</param>
    /// <param name="schema">Schema that is searched first, or null.</param>
    /// <returns>Whether its schema is the selected or the usual one.</returns>
    internal static bool IsLocal(CatalogItem item, string? schema) => Distance(item, schema) < Far;

    /// <summary>Finds a table or view.</summary>
    /// <param name="name">Name with or without its schema and database, from the largest part to the smallest one.</param>
    /// <param name="schema">Schema that is searched first, or null.</param>
    /// <returns>The definition, or null.</returns>
    internal TableModel? Find(IReadOnlyList<string> name, string? schema)
    {
        TableModel? found = null;
        var nearest = int.MaxValue;
        foreach (var table in Tables)
        {
            var distance = Distance(table.Item, schema);
            if (distance < nearest && Matches(table.Item, name))
            {
                (found, nearest) = (table, distance);
            }
        }

        return found;
    }

    /// <summary>Rates how early a source finds a table whose schema is not written.</summary>
    /// <param name="item">Table.</param>
    /// <param name="schema">Schema that is searched first, or null.</param>
    /// <returns>0 for the selected schema, 1 for the usual one, and <see cref="Far"/> for the others.</returns>
    private static int Distance(CatalogItem item, string? schema)
    {
        if (item.Database is not null)
        {
            return Far;
        }

        if (string.Equals(item.Schema, schema, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        return item.Schema is null or "main" or "public" or "dbo" ? 1 : Far;
    }

    /// <summary>Compares an entry with a name.</summary>
    /// <param name="item">Catalog entry.</param>
    /// <param name="name">Parts of the name.</param>
    /// <returns>Whether every written part is equal.</returns>
    private static bool Matches(CatalogItem item, IReadOnlyList<string> name)
    {
        string?[] parts = [item.Name, item.Schema, item.Database];
        for (var index = 0; index < name.Count && index < parts.Length; index++)
        {
            // The names of the primary database and of a source without schemas are not part of an entry.
            if (parts[index] is { } part && !part.Equals(name[^(index + 1)], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return name.Count > 0;
    }
}
