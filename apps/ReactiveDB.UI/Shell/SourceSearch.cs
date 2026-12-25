// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Shell;

/// <summary>Searches the names that the catalog of a source knows, including parts that the explorer has not read.</summary>
internal static class SourceSearch
{
    /// <summary>Creates the search of a source.</summary>
    /// <param name="session">Source.</param>
    /// <returns>The search, or null when the source has no catalog.</returns>
    internal static CatalogSearch? For(IDataSession session) =>
        session.Catalog is { } catalog ? (text, limit, cancellationToken) => FindAsync(catalog, text, limit, cancellationToken) : null;

    /// <summary>Streams the entries that a catalog found.</summary>
    /// <param name="catalog">Catalog.</param>
    /// <param name="text">Text that names must contain.</param>
    /// <param name="limit">Largest number of results.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Matching entries, best first.</returns>
    private static async IAsyncEnumerable<CatalogItem> FindAsync(ISchemaCatalog catalog, string text, int limit, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var item in await catalog.SearchAsync(text, limit, cancellationToken).ConfigureAwait(false))
        {
            yield return item;
        }
    }
}
