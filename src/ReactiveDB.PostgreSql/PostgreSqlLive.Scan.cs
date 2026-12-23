// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB;

/// <summary>Provides live PostgreSQL catalog and table queries using a caller-supplied provider.</summary>
public static partial class PostgreSqlLive
{
    /// <summary>Streams a filtered, ordered and optionally bounded PostgreSQL table scan.</summary>
    /// <param name="database">The live relational database.</param>
    /// <param name="tableName">Unqualified table or view name.</param>
    /// <param name="schema">PostgreSQL schema name.</param>
    /// <param name="options">Columns, comparisons, ordering and row bounds.</param>
    /// <param name="cancellationToken">Cancellation token for the query.</param>
    /// <returns>Rows containing the selected fields.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">A name, list or comparison value is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An option value is out of range.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ScanAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        RelationalScan options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var query = RelationalScanSql.Build(RelationalDialect.PostgreSql, tableName, schema, options);
        return database.ReadCatalogAsync(query.Sql, query.Parameters, cancellationToken);
    }

    /// <summary>Streams projected results from a filtered, ordered and optionally bounded PostgreSQL table scan.</summary>
    /// <typeparam name="T">Projected result type.</typeparam>
    /// <param name="database">The live relational database.</param>
    /// <param name="tableName">Unqualified table or view name.</param>
    /// <param name="schema">PostgreSQL schema name.</param>
    /// <param name="options">Columns, comparisons, ordering and row bounds.</param>
    /// <param name="project">Projects the current record before the reader advances.</param>
    /// <param name="cancellationToken">Cancellation token for the query.</param>
    /// <returns>Projected query results.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">A name, list or comparison value is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An option value is out of range.</exception>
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
        var query = RelationalScanSql.Build(RelationalDialect.PostgreSql, tableName, schema, options);
        return database.ReadCatalogAsync(query.Sql, query.Parameters, project, cancellationToken);
    }
}
