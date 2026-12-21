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
        return ReadNamedCoreAsync(tableName, cancellationToken);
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
        var readers = SqliteGeneratedPlan.Bind(info);
        var columns = new Dictionary<string, Func<SqliteLogicalRow, object?>>(info.Columns.Count, StringComparer.OrdinalIgnoreCase);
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

    /// <summary>Maps each record to its declared column names.</summary>
    /// <param name="tableName">Catalog name.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Named snapshot records.</returns>
    private async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadNamedCoreAsync(
        string tableName,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var entry = await ResolveTableAsync(tableName, cancellationToken).ConfigureAwait(false);
        var info = SqliteLogicalRow.Describe(entry);
        var readers = SqliteGeneratedPlan.Bind(info);
        await foreach (var row in ReadLogicalRowsAsync(entry.RootPage, info, cancellationToken).ConfigureAwait(false))
        {
            var values = new Dictionary<string, object?>(info.Columns.Count, StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < info.Columns.Count; index++)
            {
                var column = info.Columns[index];
                values.Add(column.Name, readers is null ? row.Read(column) : readers[index](row));
            }

            yield return values;
        }
    }

    /// <summary>Streams records from the declared storage layout.</summary>
    /// <param name="root">Physical root page.</param>
    /// <param name="info">Table declaration.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Logical records.</returns>
    private IAsyncEnumerable<SqliteLogicalRow> ReadLogicalRowsAsync(uint root, SqliteTableInfo info, CancellationToken token) =>
        info.WithoutRowId
            ? ReadIndexPagesAsync(root, token).Select(static values => new SqliteLogicalRow(0, values))
            : ReadTreeAsync(root, token).Select(static row => new SqliteLogicalRow(row.RowId, row.Values));
}
