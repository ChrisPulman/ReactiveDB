// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads ReactiveDB relations from one state of each database, so that pages stay consistent while other writers commit.</summary>
/// <param name="states">Gets the newest state of the database of the session, for null, or of an attachment.</param>
/// <param name="dialect">Writes the statements.</param>
internal sealed class NativeRelationReader(Func<string?, DatabaseSnapshot> states, ISqlDialect dialect) : IRelationReader
{
    /// <summary>Lists the exact number of rows of every table.</summary>
    private const string SizesSql = "SELECT schema_name, table_name, estimated_size FROM reactivedb_tables()";

    /// <summary>State of the database of the session when the reader was opened.</summary>
    private readonly DatabaseSnapshot _primary = states(null);

    /// <summary>States of attachments when they were first read.</summary>
    private readonly ConcurrentDictionary<string, DatabaseSnapshot> _attached = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public async ValueTask<object?[][]> ReadAsync(TableQuery query, long offset, int count, CancellationToken cancellationToken)
    {
        // The stored order is stable within a snapshot, so only a requested order needs the key to place equal rows.
        var (snapshot, local) = Locate(query);
        var ordered = local.Sort.Count == 0 ? local : RowOrder.Complete(local);
        var projector = new RowProjector(local.Table.Columns);
        var rows = new List<object?[]>(count);
        await foreach (var row in snapshot.QuerySql(dialect.Select(ordered, offset, count), cancellationToken).ConfigureAwait(false))
        {
            rows.Add(projector.FromNamed(row));
        }

        return [.. rows];
    }

    /// <inheritdoc/>
    public async ValueTask<long> CountAsync(TableQuery query, CancellationToken cancellationToken)
    {
        var (snapshot, local) = Locate(query);
        var item = local.Table.Item;
        var isWhole = local is { Filters.Count: 0, Find: null or "" } && item.Kind is CatalogKind.Table;
        var size = isWhole ? await SizeAsync(snapshot, item, cancellationToken).ConfigureAwait(false) : null;
        return size ?? await CountQuery.ReadAsync(ResultSet.FromNamed(snapshot.QuerySql(dialect.Count(local), cancellationToken), cancellationToken).Rows).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>Finds the size that the catalog keeps for a table.</summary>
    /// <param name="snapshot">State that holds the table.</param>
    /// <param name="item">Table.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>The exact number of rows, or null when the catalog does not list the table.</returns>
    private static async ValueTask<long?> SizeAsync(DatabaseSnapshot snapshot, CatalogItem item, CancellationToken cancellationToken)
    {
        await foreach (var row in snapshot.QuerySql(SizesSql, cancellationToken).ConfigureAwait(false))
        {
            if ((item.Schema is null || Equals(row["schema_name"], item.Schema)) && Equals(row["table_name"], item.Name) && row["estimated_size"] is { } size)
            {
                return CountQuery.Number(size);
            }
        }

        return null;
    }

    /// <summary>Finds the state that holds a relation. Within that state its database has no name.</summary>
    /// <param name="query">Requested rows.</param>
    /// <returns>The state and the query to run on it.</returns>
    private (DatabaseSnapshot Snapshot, TableQuery Query) Locate(TableQuery query) => query.Table.Item.Database is { } database
        ? (_attached.GetOrAdd(database, states), query with { Table = query.Table.WithoutDatabase() })
        : (_primary, query);
}
