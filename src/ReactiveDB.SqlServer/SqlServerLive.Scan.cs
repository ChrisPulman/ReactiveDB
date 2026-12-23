// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB;

/// <summary>Provides live SQL Server queries using caller-owned connection factories.</summary>
public static partial class SqlServerLive
{
    /// <summary>Streams a table using validated projection, filters, ordering and row bounds.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Literal table name, without SQL quoting.</param>
    /// <param name="schema">Literal schema name, without SQL quoting.</param>
    /// <param name="options">Projection, filters, ordering and row bounds.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Rows detached from the provider reader.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">An identifier, filter or option collection is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A comparison or row bound is out of range.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ScanAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        RelationalScan options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var (sql, parameters) = RelationalScanSql.Build(RelationalDialect.SqlServer, tableName, schema, options);
        return database.ReadCatalogAsync(sql, parameters, cancellationToken);
    }

    /// <summary>Streams projected table rows using validated scan settings.</summary>
    /// <typeparam name="T">Projected row type.</typeparam>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Literal table name, without SQL quoting.</param>
    /// <param name="schema">Literal schema name, without SQL quoting.</param>
    /// <param name="options">Projection, filters, ordering and row bounds.</param>
    /// <param name="project">Projects each provider record before the reader advances.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Projected rows.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">An identifier, filter or option collection is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A comparison or row bound is out of range.</exception>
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
        var (sql, parameters) = RelationalScanSql.Build(RelationalDialect.SqlServer, tableName, schema, options);
        return database.ReadCatalogAsync(sql, parameters, project, cancellationToken);
    }
}
