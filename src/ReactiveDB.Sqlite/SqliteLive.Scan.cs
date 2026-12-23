// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB;

/// <summary>Scans live SQLite tables with projected columns, filters and ordering.</summary>
public static partial class SqliteLive
{
    /// <summary>Streams detached rows from a live table using the specified scan.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="tableName">Table or view name.</param>
    /// <param name="schema">SQLite database name.</param>
    /// <param name="options">Columns, filters, ordering and row range.</param>
    /// <param name="cancellationToken">Cancels connection and row reads.</param>
    /// <returns>Detached rows in scan order.</returns>
    /// <exception cref="ArgumentNullException">The database or a required scan argument is null.</exception>
    /// <exception cref="ArgumentException">A scan argument is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ScanAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        RelationalScan options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var (sql, parameters) = RelationalScanSql.Build(RelationalDialect.Sqlite, tableName, schema, options);
        return database.ReadCatalogAsync(sql, parameters, cancellationToken);
    }

    /// <summary>Streams projected records from a live table using the specified scan.</summary>
    /// <typeparam name="T">Projected row type.</typeparam>
    /// <param name="database">Live database.</param>
    /// <param name="tableName">Table or view name.</param>
    /// <param name="schema">SQLite database name.</param>
    /// <param name="options">Columns, filters, ordering and row range.</param>
    /// <param name="project">Projects each record before the reader advances.</param>
    /// <param name="cancellationToken">Cancels connection and row reads.</param>
    /// <returns>Projected rows in scan order.</returns>
    /// <exception cref="ArgumentNullException">The database, projector or a required scan argument is null.</exception>
    /// <exception cref="ArgumentException">A scan argument is invalid.</exception>
    public static IAsyncEnumerable<T> ScanAsync<T>(
        RelationalDatabase database,
        string tableName,
        string schema,
        RelationalScan options,
        Func<IDataRecord, T> project,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(project);
        var (sql, parameters) = RelationalScanSql.Build(RelationalDialect.Sqlite, tableName, schema, options);
        return database.ReadCatalogAsync(sql, parameters, project, cancellationToken);
    }
}
