// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Admin;

/// <summary>A PostgreSQL view that keeps its rows until the next refresh.</summary>
/// <param name="Name">Quoted name with its schema.</param>
/// <param name="CanStayReadable">Whether others can read the present rows while the new ones are calculated.</param>
internal sealed record StoredView(string Name, bool CanStayReadable)
{
    /// <summary>Returns a row when a view has rows and a unique index that covers all of them, which a refresh beside readers needs.</summary>
    private const string ReadableSql = """
        SELECT 1 FROM pg_class c JOIN pg_index x ON x.indrelid = c.oid
        WHERE c.oid = to_regclass(@view) AND c.relispopulated AND x.indisunique AND x.indisvalid AND x.indpred IS NULL AND x.indexprs IS NULL
        """;

    /// <summary>Reports whether an entry is a view with rows of its own.</summary>
    /// <param name="item">Entry, or null.</param>
    /// <returns>Whether it is.</returns>
    internal static bool Is(CatalogItem? item) => item?.Subtype == CatalogEntries.StoredView;

    /// <summary>Reads what a refresh of a view can do.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">View.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The view.</returns>
    internal static async Task<StoredView> ReadAsync(ProviderSession session, CatalogItem item, CancellationToken cancellationToken)
    {
        var name = session.Dialect.Relation(item);
        var values = new Dictionary<string, object?>(StringComparer.Ordinal) { ["view"] = name };
        await using var rows = session.RowsAsync(ReadableSql, values, cancellationToken).GetAsyncEnumerator(cancellationToken);
        return new(name, await rows.MoveNextAsync().ConfigureAwait(false));
    }

    /// <summary>Writes the statement that calculates the rows again.</summary>
    /// <param name="staysReadable">Whether others can read the present rows meanwhile.</param>
    /// <returns>The statement.</returns>
    internal string Refresh(bool staysReadable) => $"REFRESH MATERIALIZED VIEW {(staysReadable ? "CONCURRENTLY " : null)}{Name}";
}
