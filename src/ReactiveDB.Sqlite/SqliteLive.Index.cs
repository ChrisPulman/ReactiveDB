// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Creates live SQLite connections and reads their catalog and table contents.</summary>
public static partial class SqliteLive
{
    /// <summary>Lists indexes on a table in SQLite sequence order.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="tableName">Literal table name, without schema qualification.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>SQLite index_list metadata ordered by sequence.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> IndexesAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        Validate(tableName);
        Validate(schema);
        return database.ReadCatalogAsync(
            "SELECT seq, name, \"unique\", origin, partial FROM temp.pragma_index_list(@table, @schema) ORDER BY seq",
            new Dictionary<string, object?> { ["@table"] = tableName, ["@schema"] = schema },
            cancellationToken);
    }

    /// <summary>Lists all index columns, including auxiliary columns, in sequence order.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="indexName">Literal index name, without schema qualification.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>SQLite index_xinfo metadata ordered by column sequence.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> IndexColumnsAsync(
        RelationalDatabase database,
        string indexName,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        Validate(indexName);
        Validate(schema);
        return database.ReadCatalogAsync(
            "SELECT seqno, cid, name, \"desc\", coll, \"key\" FROM temp.pragma_index_xinfo(@index, @schema) ORDER BY seqno",
            new Dictionary<string, object?> { ["@index"] = indexName, ["@schema"] = schema },
            cancellationToken);
    }
}
