// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State;

/// <summary>Collects table and column names to correct a misspelled one.</summary>
internal static class KnownNames
{
    /// <summary>Most names read from a catalog.</summary>
    private const int Maximum = 5000;

    /// <summary>Longest time spent on a suggestion.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(3);

    /// <summary>Reads the tables of a source, and the columns of those that a script names.</summary>
    /// <param name="session">Data source.</param>
    /// <param name="sql">Script.</param>
    /// <returns>Names read before the time limit. A source without a catalog has none.</returns>
    internal static async Task<IReadOnlyList<string>> ReadAsync(IDataSession session, string sql)
    {
        var names = new List<string>();
        using var limit = new CancellationTokenSource(Patience);
        try
        {
            await ReadAsync(session, null, sql, names, limit.Token).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            // A suggestion is only a help, so the names found so far are enough.
            System.Diagnostics.Trace.TraceInformation($"Catalog names are incomplete: {error.Message}");
        }

        return names;
    }

    /// <summary>Reads one level and the levels below it that can matter.</summary>
    /// <param name="session">Data source.</param>
    /// <param name="parent">Parent entry, or null.</param>
    /// <param name="sql">Script.</param>
    /// <param name="names">Collected names.</param>
    /// <param name="cancellationToken">Ends the search.</param>
    /// <returns>Completion of reading.</returns>
    private static async Task ReadAsync(IDataSession session, CatalogItem? parent, string sql, List<string> names, CancellationToken cancellationToken)
    {
        var children = new List<CatalogItem>();
        await foreach (var item in session.BrowseAsync(parent, cancellationToken).ConfigureAwait(false))
        {
            if (names.Count == Maximum)
            {
                return;
            }

            names.Add(item.Name);
            if (IsUseful(item, sql))
            {
                children.Add(item);
            }
        }

        foreach (var child in children)
        {
            await ReadAsync(session, child, sql, names, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Selects entries that contain tables, and tables and databases that the script names.</summary>
    /// <param name="item">Catalog entry.</param>
    /// <param name="sql">Script.</param>
    /// <returns>Whether to read its children.</returns>
    private static bool IsUseful(CatalogItem item, string sql) => item.Kind switch
    {
        CatalogKind.Table or CatalogKind.View or CatalogKind.Database => sql.Contains(item.Name, StringComparison.OrdinalIgnoreCase),
        CatalogKind.Folder => item.Contents is CatalogKind.Table or CatalogKind.View or CatalogKind.Column,
        _ => item.HasChildren,
    };
}
