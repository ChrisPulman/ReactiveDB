// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads live SQLite foreign key declarations.</summary>
public static partial class SqliteLive
{
    /// <summary>Lists foreign key columns in constraint and column order.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="tableName">Literal table name, without schema qualification.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>SQLite foreign_key_list metadata ordered by id and sequence.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ForeignKeysAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        Validate(tableName);
        Validate(schema);
        return database.ReadCatalogAsync(
            "SELECT id, seq, \"table\", \"from\", \"to\", on_update, on_delete, \"match\" FROM temp.pragma_foreign_key_list(@table, @schema) ORDER BY id, seq",
            new Dictionary<string, object?> { ["@table"] = tableName, ["@schema"] = schema },
            cancellationToken);
    }
}
