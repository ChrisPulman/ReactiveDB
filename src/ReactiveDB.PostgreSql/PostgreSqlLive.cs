// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB;

/// <summary>Provides live PostgreSQL catalog and table queries using a caller-supplied provider.</summary>
public static partial class PostgreSqlLive
{
    /// <summary>Creates a relational database backed by the supplied PostgreSQL connection factory.</summary>
    /// <param name="connectionFactory">Factory that creates a PostgreSQL connection for each operation.</param>
    /// <returns>A relational database using the supplied factory.</returns>
    /// <exception cref="ArgumentNullException">The connection factory is null.</exception>
    public static RelationalDatabase Connect(Func<DbConnection> connectionFactory)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        return new(connectionFactory);
    }

    /// <summary>Lists visible tables and views in a schema in name order.</summary>
    /// <param name="database">The live relational database.</param>
    /// <param name="schema">PostgreSQL schema name.</param>
    /// <param name="cancellationToken">Cancellation token for the query.</param>
    /// <returns>Rows containing table_schema, table_name and table_type.</returns>
    /// <exception cref="ArgumentNullException">The database or schema is null.</exception>
    /// <exception cref="ArgumentException">The schema is empty.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> TablesAsync(
        RelationalDatabase database,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrEmpty(schema);
        const string sql = "SELECT table_schema, table_name, table_type FROM information_schema.tables WHERE table_schema = @schema ORDER BY table_name";
        return database.ReadCatalogAsync(sql, new Dictionary<string, object?> { ["@schema"] = schema }, cancellationToken);
    }

    /// <summary>Lists visible columns of a table or view in ordinal order.</summary>
    /// <param name="database">The live relational database.</param>
    /// <param name="tableName">Unqualified table or view name.</param>
    /// <param name="schema">PostgreSQL schema name.</param>
    /// <param name="cancellationToken">Cancellation token for the query.</param>
    /// <returns>Rows containing column names, ordinals, types, nullability and defaults.</returns>
    /// <exception cref="ArgumentNullException">The database, table name or schema is null.</exception>
    /// <exception cref="ArgumentException">The table name or schema is empty.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ColumnsAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrEmpty(tableName);
        ArgumentException.ThrowIfNullOrEmpty(schema);
        const string sql = "SELECT table_schema, table_name, column_name, ordinal_position, data_type, is_nullable, column_default "
            + "FROM information_schema.columns WHERE table_schema = @schema AND table_name = @table ORDER BY ordinal_position";
        return database.ReadCatalogAsync(sql, new Dictionary<string, object?> { ["@schema"] = schema, ["@table"] = tableName }, cancellationToken);
    }

    /// <summary>Reads all rows of a schema-qualified table or view.</summary>
    /// <param name="database">The live relational database.</param>
    /// <param name="tableName">Unqualified table or view name.</param>
    /// <param name="schema">PostgreSQL schema name.</param>
    /// <param name="cancellationToken">Cancellation token for the query.</param>
    /// <returns>Rows in the order returned by PostgreSQL.</returns>
    /// <exception cref="ArgumentNullException">The database, table name or schema is null.</exception>
    /// <exception cref="ArgumentException">The table name or schema is empty.</exception>
    /// <exception cref="ArgumentException">An identifier contains a null character.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadTableAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrEmpty(tableName);
        ArgumentException.ThrowIfNullOrEmpty(schema);
        if (schema.Contains('\0') || tableName.Contains('\0'))
        {
            throw new ArgumentException("Identifiers cannot contain a null character.");
        }

        return database.ReadCatalogAsync($"SELECT * FROM {QuoteIdentifier(schema)}.{QuoteIdentifier(tableName)}", null, cancellationToken);
    }

    /// <summary>Quotes one PostgreSQL identifier, preserving its exact spelling.</summary>
    /// <param name="identifier">A single schema, table or view name.</param>
    /// <returns>A delimited identifier.</returns>
    private static string QuoteIdentifier(string identifier) => $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
