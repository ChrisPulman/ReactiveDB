// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading;

namespace ReactiveDB;

/// <summary>Provides live MySQL catalog discovery and table reads.</summary>
public static partial class MySqlLive
{
    /// <summary>Creates a database using caller-owned connection configuration.</summary>
    /// <param name="connectionFactory">Factory producing database connections.</param>
    /// <returns>A relational database facade.</returns>
    public static RelationalDatabase Connect(Func<DbConnection> connectionFactory)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        return new(connectionFactory) { SavepointDialect = RelationalDialect.MySql };
    }

    /// <summary>Lists tables in catalog order in the selected or current database.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="schema">Database name, or null for the connection's current database.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ordered information schema table rows.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> TablesAsync(
        RelationalDatabase database,
        string? schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        return database.ReadCatalogAsync(
            "SELECT TABLE_SCHEMA, TABLE_NAME, TABLE_TYPE FROM information_schema.TABLES WHERE TABLE_SCHEMA = COALESCE(@schema, DATABASE()) ORDER BY TABLE_SCHEMA, TABLE_NAME",
            new Dictionary<string, object?> { ["schema"] = schema },
            cancellationToken);
    }

    /// <summary>Lists columns in their declared table order.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Unqualified table name.</param>
    /// <param name="schema">Database name, or null for the current database.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ordered information schema column rows.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ColumnsAsync(
        RelationalDatabase database,
        string tableName,
        string? schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        return database.ReadCatalogAsync(
            "SELECT TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME, ORDINAL_POSITION, COLUMN_DEFAULT, IS_NULLABLE, DATA_TYPE, COLUMN_TYPE, "
            + "CHARACTER_MAXIMUM_LENGTH, NUMERIC_PRECISION, NUMERIC_SCALE "
            + "FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = COALESCE(@schema, DATABASE()) AND TABLE_NAME = @table ORDER BY ORDINAL_POSITION",
            new Dictionary<string, object?> { ["schema"] = schema, ["table"] = tableName },
            cancellationToken);
    }

    /// <summary>Streams a table using safely quoted MySQL identifiers.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Unqualified table name.</param>
    /// <param name="schema">Database name, or null for the current database.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The table rows.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadTableAsync(
        RelationalDatabase database,
        string tableName,
        string? schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var target = schema is null ? Quote(tableName) : $"{Quote(schema)}.{Quote(tableName)}";
        return database.ReadCatalogAsync($"SELECT * FROM {target}", null, cancellationToken);
    }

    /// <summary>Quotes one identifier without interpreting qualified name syntax.</summary>
    /// <param name="identifier">Identifier to quote.</param>
    /// <returns>An escaped MySQL identifier.</returns>
    /// <exception cref="ArgumentException">Identifier contains an invalid character.</exception>
    private static string Quote(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        if (identifier.Contains('\0'))
        {
            throw new ArgumentException("Identifiers cannot contain a null character.", nameof(identifier));
        }

        return $"`{identifier.Replace("`", "``", StringComparison.Ordinal)}`";
    }
}
