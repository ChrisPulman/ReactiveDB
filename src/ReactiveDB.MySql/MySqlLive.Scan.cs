// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;

namespace ReactiveDB;

/// <summary>Streams safely quoted MySQL scans with bound filters and row windows.</summary>
public static partial class MySqlLive
{
    /// <summary>Streams rows using a synchronously validated snapshot of scan options.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Unqualified table identifier.</param>
    /// <param name="schema">Database name, or null for the connection's current database.</param>
    /// <param name="options">Projection, filters, ordering and row window.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <returns>Rows in the requested projection order.</returns>
    /// <exception cref="ArgumentException">An identifier or scan option is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ScanAsync(
        RelationalDatabase database,
        string tableName,
        string? schema,
        RelationalScan options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var scan = RelationalScanSql.Build(RelationalDialect.MySql, tableName, schema, options);
        return database.ReadCatalogAsync(scan.Sql, scan.Parameters, cancellationToken);
    }

    /// <summary>Streams projected rows using validated MySQL scan options.</summary>
    /// <typeparam name="T">Projected result type.</typeparam>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Unqualified table identifier.</param>
    /// <param name="schema">Database name, or null for the connection's current database.</param>
    /// <param name="options">Projection, filters, ordering and row window.</param>
    /// <param name="project">Maps the provider's current record to a result.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <returns>Projected rows.</returns>
    /// <exception cref="ArgumentException">An identifier or scan option is invalid.</exception>
    public static IAsyncEnumerable<T> ScanAsync<T>(
        RelationalDatabase database,
        string tableName,
        string? schema,
        RelationalScan options,
        Func<IDataRecord, T> project,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(project);
        var scan = RelationalScanSql.Build(RelationalDialect.MySql, tableName, schema, options);
        return database.ReadCatalogAsync(scan.Sql, scan.Parameters, project, cancellationToken);
    }
}
