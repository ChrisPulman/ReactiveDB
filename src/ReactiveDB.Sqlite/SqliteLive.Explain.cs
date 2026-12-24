// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Creates live SQLite connections and reads their catalog and table contents.</summary>
public static partial class SqliteLive
{
    /// <summary>Streams SQLite's query plan for a synchronously validated live scan.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="tableName">Literal table or view name.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="options">Columns, filters, ordering and row range.</param>
    /// <param name="cancellationToken">Cancels connection and row reads.</param>
    /// <returns>Plan rows containing id, parent, notused and detail.</returns>
    /// <exception cref="ArgumentNullException">The database or a required scan argument is null.</exception>
    /// <exception cref="ArgumentException">A scan argument is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ExplainScanAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        RelationalScan options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        Validate(schema);
        var (sql, parameters) = RelationalScanSql.Build(RelationalDialect.Sqlite, tableName, schema, options);
        return database.ReadCatalogAsync($"EXPLAIN QUERY PLAN {sql}", parameters, cancellationToken);
    }
}
