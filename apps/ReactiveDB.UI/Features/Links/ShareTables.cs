// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Features.Links;

/// <summary>Finds the tables whose rows can be shared.</summary>
internal static class ShareTables
{
    /// <summary>Schema that is left out of a displayed name.</summary>
    private const string MainSchema = "main";

    /// <summary>Lists the tables and views of a database.</summary>
    /// <param name="session">Database.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Entries by displayed name.</returns>
    internal static async Task<OrderedDictionary<string, CatalogItem>> ReadAsync(IDataSession session, CancellationToken cancellationToken)
    {
        var tables = new OrderedDictionary<string, CatalogItem>();
        await foreach (var entry in session.BrowseAsync(null, cancellationToken).ConfigureAwait(false))
        {
            if (entry.IsRelation)
            {
                tables[Name(entry)] = entry;
            }
            else if (entry.Kind is CatalogKind.Schema)
            {
                await foreach (var relation in session.BrowseAsync(entry, cancellationToken).ConfigureAwait(false))
                {
                    if (relation.IsRelation)
                    {
                        tables[Name(relation)] = relation;
                    }
                }
            }
        }

        return tables;
    }

    /// <summary>Writes the name of a table for people.</summary>
    /// <param name="table">Table or view.</param>
    /// <returns>The name, with its schema when that is not the usual one.</returns>
    private static string Name(CatalogItem table)
    {
        var name = table.Schema is null or MainSchema ? table.Name : $"{table.Schema}.{table.Name}";
        return table.Database is { } database ? $"{database}.{name}" : name;
    }
}
