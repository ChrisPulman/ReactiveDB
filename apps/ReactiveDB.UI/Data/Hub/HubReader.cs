// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>Reads any part of a combined table with the reader of its source.</summary>
/// <param name="hub">Combined sources.</param>
internal sealed class HubReader(HubSession hub) : IRelationReader
{
    /// <summary>Readers by their source.</summary>
    private readonly Dictionary<IDataSession, IRelationReader> _readers = [];

    /// <summary>Guards the readers and the latest query.</summary>
    private readonly Lock _gate = new();

    /// <summary>Latest query, whose translation is reused because readers continue where they stopped.</summary>
    private TableQuery? _query;

    /// <summary>Latest query as its source understands it.</summary>
    private TableQuery? _translated;

    /// <inheritdoc/>
    public ValueTask<object?[][]> ReadAsync(TableQuery query, long offset, int count, CancellationToken cancellationToken)
    {
        var (reader, translated) = Select(query);
        return reader.ReadAsync(translated, offset, count, cancellationToken);
    }

    /// <inheritdoc/>
    public ValueTask<long> CountAsync(TableQuery query, CancellationToken cancellationToken)
    {
        var (reader, translated) = Select(query);
        return reader.CountAsync(translated, cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        foreach (var reader in _readers.Values)
        {
            await reader.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Writes a query with the names and types of the source.</summary>
    /// <param name="query">Query with the names of the combined table.</param>
    /// <param name="table">Combined table.</param>
    /// <returns>The same read in the source.</returns>
    private static TableQuery Translate(TableQuery query, HubTable table)
    {
        var columns = new List<ColumnModel>(query.Table.Columns.Count);
        foreach (var column in query.Table.Columns)
        {
            columns.Add(Origin(table, column.Name));
        }

        var filters = new List<ColumnFilter>(query.Filters.Count);
        foreach (var filter in query.Filters)
        {
            filters.Add(filter with { Column = Origin(table, filter.Column.Name) });
        }

        var sort = new List<SortColumn>(query.Sort.Count);
        foreach (var column in query.Sort)
        {
            sort.Add(column with { Column = Origin(table, column.Column).Name });
        }

        return new(table.Origin with { Columns = columns }, filters, sort, query.Find);
    }

    /// <summary>Finds a column of the source.</summary>
    /// <param name="table">Combined table.</param>
    /// <param name="name">Name in queries.</param>
    /// <returns>The column.</returns>
    /// <exception cref="InvalidOperationException">The column was removed.</exception>
    private static ColumnModel Origin(HubTable table, string name) =>
        table.Column(name)?.Origin ?? throw new InvalidOperationException($"{table.Name} has no column {name}. Refresh the explorer.");

    /// <summary>Selects the reader and translation for a query.</summary>
    /// <param name="query">Query with the names of the combined table.</param>
    /// <returns>Reader and query of the source.</returns>
    private (IRelationReader Reader, TableQuery Query) Select(TableQuery query)
    {
        var table = hub.Find(query.Table.Item.Name);
        var source = table?.Source ?? hub.Engine;
        lock (_gate)
        {
            if (!ReferenceEquals(query, _query))
            {
                _query = query;
                _translated = table is null ? query : Translate(query, table);
            }

            ref var reader = ref CollectionsMarshal.GetValueRefOrAddDefault(_readers, source, out _);
            reader ??= source.OpenReader();
            return (reader, _translated!);
        }
    }
}
