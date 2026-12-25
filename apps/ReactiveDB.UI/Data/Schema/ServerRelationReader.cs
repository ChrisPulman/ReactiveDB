// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads relations of a relational source. Each page uses its own pooled connection, so no transaction stays open while the user reads.</summary>
/// <param name="database">Source.</param>
/// <param name="dialect">Writes the statements.</param>
/// <param name="cell">Reads one value, or null to use the driver.</param>
internal sealed class ServerRelationReader(RelationalDatabase database, ISqlDialect dialect, Func<IDataRecord, int, object?>? cell = null) : IRelationReader
{
    /// <summary>Guards the state of the current query.</summary>
    private readonly Lock _gate = new();

    /// <summary>Query that the borders belong to.</summary>
    private TableQuery? _query;

    /// <summary>Complete order of the current query.</summary>
    private TableQuery? _ordered;

    /// <summary>Continues the current query from a known row, or null when that is not exact.</summary>
    private KeysetOrder? _keyset;

    /// <summary>Known borders of the current query.</summary>
    private PageEdges _edges = new();

    /// <inheritdoc/>
    public async ValueTask<object?[][]> ReadAsync(TableQuery query, long offset, int count, CancellationToken cancellationToken)
    {
        var (ordered, keyset, edges) = Prepare(query);
        var rows = await ContinueAsync(keyset, edges, offset, count, cancellationToken).ConfigureAwait(false)
            ?? await QueryAsync(ordered, offset, count, cancellationToken).ConfigureAwait(false);
        if (keyset is not null)
        {
            edges.Add(offset, rows);
        }

        return rows;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> CountAsync(TableQuery query, CancellationToken cancellationToken) =>
        CountQuery.ReadAsync(database.QuerySqlAsync<object?[]>(dialect.Count(query), null, static record => [record.GetValue(0)], cancellationToken));

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>Selects the state of a query, starting again when it changed.</summary>
    /// <param name="query">Rows to read.</param>
    /// <returns>The ordered query, its key comparison and its known borders.</returns>
    private (TableQuery Ordered, KeysetOrder? Keyset, PageEdges Edges) Prepare(TableQuery query)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(query, _query))
            {
                _query = query;
                _ordered = RowOrder.Complete(query);
                _keyset = KeysetOrder.Create(_ordered);
                _edges = new();
            }

            return (_ordered!, _keyset, _edges);
        }
    }

    /// <summary>Reads a page that touches a known one by comparing keys, which costs the same at any depth.</summary>
    /// <param name="keyset">Key comparison, or null.</param>
    /// <param name="edges">Known borders.</param>
    /// <param name="offset">Rows to skip.</param>
    /// <param name="count">Rows to return.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The rows, or null when they must be found by their offset.</returns>
    private async ValueTask<object?[][]?> ContinueAsync(KeysetOrder? keyset, PageEdges edges, long offset, int count, CancellationToken cancellationToken)
    {
        if (keyset is null || offset == 0)
        {
            return null;
        }

        if (edges.Before(offset) is { } before && keyset.Accepts(before))
        {
            return await BeyondAsync(keyset, before, false, count, cancellationToken).ConfigureAwait(false);
        }

        if (edges.At(offset + count) is not { } after || !keyset.Accepts(after))
        {
            return null;
        }

        // Fewer rows than expected mean that earlier rows were deleted, so the offsets no longer match.
        var rows = await BeyondAsync(keyset, after, true, count, cancellationToken).ConfigureAwait(false);
        Array.Reverse(rows);
        return rows.Length == count ? rows : null;
    }

    /// <summary>Reads the rows nearest to a border.</summary>
    /// <param name="keyset">Key comparison.</param>
    /// <param name="border">Known row next to the page.</param>
    /// <param name="backward">Whether to read towards the start.</param>
    /// <param name="count">Largest number of rows.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows by their distance from the border.</returns>
    private async ValueTask<object?[][]> BeyondAsync(KeysetOrder keyset, object?[] border, bool backward, int count, CancellationToken cancellationToken)
    {
        var rows = new List<object?[]>(count);
        foreach (var query in keyset.Beyond(border, backward))
        {
            rows.AddRange(await QueryAsync(query, 0, count - rows.Count, cancellationToken).ConfigureAwait(false));
            if (rows.Count == count)
            {
                break;
            }
        }

        return [.. rows];
    }

    /// <summary>Reads one page.</summary>
    /// <param name="query">Ordered query.</param>
    /// <param name="offset">Rows to skip.</param>
    /// <param name="count">Largest number of rows.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The rows in model order.</returns>
    private async ValueTask<object?[][]> QueryAsync(TableQuery query, long offset, int count, CancellationToken cancellationToken)
    {
        var projector = new RowProjector(query.Table.Columns, cell);
        var rows = new List<object?[]>(count);
        await foreach (var row in database.QuerySqlAsync(dialect.Select(query, offset, count), null, projector.FromRecord, cancellationToken).ConfigureAwait(false))
        {
            rows.Add(row);
        }

        return [.. rows];
    }
}
