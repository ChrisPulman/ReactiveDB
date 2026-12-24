// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB;

/// <summary>Provides live SQL Server queries using caller-owned connection factories.</summary>
public static partial class SqlServerLive
{
    /// <summary>Creates a relational database backed by SQL Server connections.</summary>
    /// <param name="connectionFactory">Factory producing a connection for each query.</param>
    /// <returns>The relational database.</returns>
    /// <exception cref="ArgumentNullException">The factory is null.</exception>
    public static RelationalDatabase Connect(Func<DbConnection> connectionFactory)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        return new(connectionFactory) { SavepointDialect = RelationalDialect.SqlServer };
    }

    /// <summary>Lists base tables in a schema, ordered by table name.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="schema">SQL Server schema name.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Information schema table metadata.</returns>
    /// <exception cref="ArgumentNullException">The database is null.</exception>
    /// <exception cref="ArgumentException">The schema is empty.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> TablesAsync(
        RelationalDatabase database,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        return database.ReadCatalogAsync(
            """
            SELECT TABLE_CATALOG, TABLE_SCHEMA, TABLE_NAME, TABLE_TYPE
            FROM INFORMATION_SCHEMA.TABLES
            WHERE TABLE_SCHEMA = @schema AND TABLE_TYPE = 'BASE TABLE'
            ORDER BY TABLE_NAME
            """,
            new Dictionary<string, object?> { ["@schema"] = schema },
            cancellationToken);
    }

    /// <summary>Lists a table's columns in declaration order.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Table name.</param>
    /// <param name="schema">SQL Server schema name.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Information schema column metadata.</returns>
    /// <exception cref="ArgumentNullException">The database is null.</exception>
    /// <exception cref="ArgumentException">A table or schema name is empty.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ColumnsAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        return database.ReadCatalogAsync(
            """
            SELECT COLUMN_NAME, ORDINAL_POSITION, DATA_TYPE, IS_NULLABLE, COLUMN_DEFAULT,
                   CHARACTER_MAXIMUM_LENGTH, NUMERIC_PRECISION, NUMERIC_SCALE
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @tableName
            ORDER BY ORDINAL_POSITION
            """,
            new Dictionary<string, object?> { ["@schema"] = schema, ["@tableName"] = tableName },
            cancellationToken);
    }

    /// <summary>Streams all columns from a safely quoted table identifier.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Literal table name, without SQL quoting.</param>
    /// <param name="schema">Literal schema name, without SQL quoting.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Table rows.</returns>
    /// <exception cref="ArgumentNullException">The database is null.</exception>
    /// <exception cref="ArgumentException">A table or schema name is empty.</exception>
    /// <exception cref="ArgumentException">An identifier contains a null character.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadTableAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        var quotedSchema = schema.Replace("]", "]]", StringComparison.Ordinal);
        var quotedTable = tableName.Replace("]", "]]", StringComparison.Ordinal);
        if (schema.Contains('\0') || tableName.Contains('\0'))
        {
            throw new ArgumentException("Identifiers cannot contain a null character.");
        }

        return database.ReadCatalogAsync($"SELECT * FROM [{quotedSchema}].[{quotedTable}]", null, cancellationToken);
    }
}
