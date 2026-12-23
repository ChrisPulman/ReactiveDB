// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB;

/// <summary>Creates live SQLite connections and reads their catalog and table contents.</summary>
public static partial class SqliteLive
{
    /// <summary>Creates a database that opens a provider connection for each operation.</summary>
    /// <param name="connectionFactory">Factory for new SQLite provider connections.</param>
    /// <returns>The live relational database.</returns>
    public static RelationalDatabase Connect(Func<DbConnection> connectionFactory)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        return new(connectionFactory);
    }

    /// <summary>Lists live tables and views in a SQLite schema, ordered by name.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Rows containing schema, name, type and SQL definition.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> TablesAsync(
        RelationalDatabase database,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var identifier = Quote(schema);
        return database.ReadCatalogAsync(
            $"SELECT @schema AS schema, name, type, sql FROM {identifier}.sqlite_schema WHERE type IN ('table','view') ORDER BY name COLLATE BINARY",
            new Dictionary<string, object?> { ["@schema"] = schema },
            cancellationToken);
    }

    /// <summary>Lists all columns, including generated and hidden columns, in declared order.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="tableName">Literal table or view name, without schema qualification.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>SQLite table_xinfo metadata ordered by column ordinal.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ColumnsAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        Validate(tableName);
        Validate(schema);
        return database.ReadCatalogAsync(
            "SELECT cid, name, type, \"notnull\", dflt_value, pk, hidden FROM temp.pragma_table_xinfo(@table, @schema) ORDER BY cid",
            new Dictionary<string, object?> { ["@table"] = tableName, ["@schema"] = schema },
            cancellationToken);
    }

    /// <summary>Streams a live table or view using separately quoted schema and relation names.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="tableName">Literal table or view name, including any embedded dots.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Rows in provider encounter order.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadTableAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        return database.ReadCatalogAsync($"SELECT * FROM {Quote(schema)}.{Quote(tableName)}", null, cancellationToken);
    }

    /// <summary>Streams projected rows from a live table or view.</summary>
    /// <typeparam name="T">Projected row type.</typeparam>
    /// <param name="database">Live database.</param>
    /// <param name="tableName">Literal table or view name, including any embedded dots.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="project">Projects the current provider row before the reader advances.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Projected rows in provider encounter order.</returns>
    public static IAsyncEnumerable<T> ReadTableAsync<T>(
        RelationalDatabase database,
        string tableName,
        string schema,
        Func<IDataRecord, T> project,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(project);
        return database.ReadCatalogAsync($"SELECT * FROM {Quote(schema)}.{Quote(tableName)}", null, project, cancellationToken);
    }

    /// <summary>Streams projected rows while selecting only the requested columns.</summary>
    /// <typeparam name="T">Projected row type.</typeparam>
    /// <param name="database">Live database.</param>
    /// <param name="tableName">Literal table or view name, including any embedded dots.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="columns">Nonempty list of literal column names in projection order.</param>
    /// <param name="project">Projects the current provider row before the reader advances.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Projected rows in provider encounter order.</returns>
    /// <exception cref="ArgumentException">The column list is empty or an identifier is invalid.</exception>
    public static IAsyncEnumerable<T> ReadTableAsync<T>(
        RelationalDatabase database,
        string tableName,
        string schema,
        IReadOnlyList<string> columns,
        Func<IDataRecord, T> project,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(project);
        if (columns.Count == 0)
        {
            throw new ArgumentException("At least one column is required.", nameof(columns));
        }

        var relation = $"{Quote(schema)}.{Quote(tableName)}";
        var selection = new string[columns.Count];
        for (var i = 0; i < columns.Count; i++)
        {
            // Qualification makes an unknown quoted column an error instead of a string literal.
            selection[i] = $"{relation}.{Quote(columns[i])}";
        }

        return database.ReadCatalogAsync($"SELECT {string.Join(", ", selection)} FROM {relation}", null, project, cancellationToken);
    }

    /// <summary>Quotes one SQLite identifier without interpreting embedded punctuation.</summary>
    /// <param name="identifier">Literal identifier.</param>
    /// <returns>Delimited identifier with escaped double quotes.</returns>
    /// <exception cref="ArgumentException">Identifier contains an invalid character.</exception>
    private static string Quote(string identifier)
    {
        Validate(identifier);
        return $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    /// <summary>Rejects empty identifiers and embedded string terminators.</summary>
    /// <param name="identifier">Literal identifier.</param>
    /// <exception cref="ArgumentException">Identifier contains a null character.</exception>
    private static void Validate(string identifier)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);
        if (identifier.Contains('\0'))
        {
            throw new ArgumentException("SQLite identifiers cannot contain a null character.", nameof(identifier));
        }
    }
}
