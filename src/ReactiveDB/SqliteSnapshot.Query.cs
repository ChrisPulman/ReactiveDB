// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Queries declared columns on the current snapshot.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Describes a stored table in declaration order.</summary>
    /// <param name="tableName">Catalog name.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Column definitions and their physical positions.</returns>
    public async ValueTask<SqliteTableInfo> DescribeTableAsync(string tableName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        var entry = await ResolveTableAsync(tableName, cancellationToken).ConfigureAwait(false);
        return SqliteLogicalRow.Describe(entry);
    }

    /// <summary>Streams named values in declaration order, including integer primary key aliases.</summary>
    /// <param name="tableName">Catalog name.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>One case-insensitive mapping per row.</returns>
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadNamedRowsAsync(string tableName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        return ReadNamedCoreAsync(tableName, null, cancellationToken);
    }

    /// <summary>Reads a single named record by signed rowid, restoring aliases and generated values.</summary>
    /// <param name="tableName">Literal table name.</param>
    /// <param name="rowId">Signed SQLite row identifier.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Logical column values, or null when the key is absent.</returns>
    public async ValueTask<IReadOnlyDictionary<string, object?>?> ReadNamedRowAsync(string tableName, long rowId, CancellationToken cancellationToken)
    {
        await using var cursor = ReadNamedRowRangeAsync(tableName, rowId, rowId, cancellationToken).GetAsyncEnumerator(cancellationToken);
        return await cursor.MoveNextAsync().ConfigureAwait(false) ? cursor.Current : null;
    }

    /// <summary>Streams named records within an inclusive signed rowid interval.</summary>
    /// <param name="tableName">Literal table name.</param>
    /// <param name="minRowId">First rowid to include.</param>
    /// <param name="maxRowId">Last rowid to include.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Logical column values in signed rowid order.</returns>
    /// <exception cref="ArgumentException">The table name is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The upper bound precedes the lower bound.</exception>
    /// <exception cref="NotSupportedException">The table uses WITHOUT ROWID storage.</exception>
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadNamedRowRangeAsync(
        string tableName,
        long minRowId,
        long maxRowId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRowId, minRowId);
        return ReadNamedCoreAsync(tableName, new(minRowId, maxRowId), cancellationToken);
    }

    /// <summary>Executes a query over sqlite_scan('input', 'table') on this snapshot.</summary>
    /// <param name="sql">SQL selecting a single snapshot table.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Projected rows.</returns>
    public async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QuerySqliteAsync(
        string sql,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var binding = SqliteScanBinding.Bind(sql);
        var entry = await ResolveTableAsync(binding.Table, cancellationToken).ConfigureAwait(false);
        var info = SqliteLogicalRow.Describe(entry);
        var readers = SqliteGeneratedPlan.Bind(info, CaptureFunctions(cancellationToken));
        var columns = new Dictionary<string, Func<SqliteLogicalRow, object?>>(info.Columns.Count, SqliteNameComparer.Instance);
        foreach (var column in info.Columns)
        {
            columns.Add(column.Name, readers is null ? row => row.Read(column) : readers[column.Ordinal]);
        }

        var rows = ReadLogicalRowsAsync(entry.RootPage, info, cancellationToken);
        await foreach (var row in rows.QuerySql(binding.Sql, columns, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Materializes one selected row in declaration order using the scan's prebound readers.</summary>
    /// <param name="info">Owning schema.</param>
    /// <param name="readers">Generated field readers, when required.</param>
    /// <param name="row">Logical source record.</param>
    /// <returns>Independent named values.</returns>
    private static Dictionary<string, object?> ProjectNamedRow(
        SqliteTableInfo info,
        Func<SqliteLogicalRow, object?>[]? readers,
        SqliteLogicalRow row)
    {
        var values = new Dictionary<string, object?>(info.Columns.Count, SqliteNameComparer.Instance);
        for (var index = 0; index < info.Columns.Count; index++)
        {
            var column = info.Columns[index];
            values.Add(column.Name, readers is null ? row.Read(column) : readers[index](row));
        }

        return values;
    }

    /// <summary>Maps each record to its declared column names.</summary>
    /// <param name="tableName">Catalog name.</param>
    /// <param name="range">Optional inclusive rowid interval.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Named snapshot records.</returns>
    /// <exception cref="NotSupportedException">Cannot seek by rowid on index storage.</exception>
    private async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadNamedCoreAsync(
        string tableName,
        RowRange? range,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var entry = await ResolveTableAsync(tableName, cancellationToken).ConfigureAwait(false);
        var info = SqliteLogicalRow.Describe(entry);
        if (range.HasValue && info.WithoutRowId)
        {
            throw new NotSupportedException("Cannot seek by rowid on a WITHOUT ROWID table.");
        }

        var readers = SqliteGeneratedPlan.Bind(info, CaptureFunctions(cancellationToken));
        await foreach (var row in ReadLogicalRowsAsync(entry.RootPage, info, cancellationToken, range).ConfigureAwait(false))
        {
            yield return ProjectNamedRow(info, readers, row);
        }
    }

    /// <summary>Streams records from the declared storage layout.</summary>
    /// <param name="root">Physical root page.</param>
    /// <param name="info">Table declaration.</param>
    /// <param name="token">Read cancellation.</param>
    /// <param name="range">Optional rowid interval.</param>
    /// <returns>Logical records.</returns>
    private IAsyncEnumerable<SqliteLogicalRow> ReadLogicalRowsAsync(uint root, SqliteTableInfo info, CancellationToken token, RowRange? range = null) =>
        info.WithoutRowId
            ? ReadIndexPagesAsync(root, token).Select(static values => new SqliteLogicalRow(0, values))
            : ReadTreeAsync(root, token, range).Select(static row => new SqliteLogicalRow(row.RowId, row.Values));
}
