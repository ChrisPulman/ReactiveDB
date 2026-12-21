// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;
using ReactiveDB.Tests;

namespace Smoke;

/// <summary>Checks SQLite WAL snapshots in published applications.</summary>
internal static class SqliteWalChecks
{
    /// <summary>Reads committed WAL rows through the physical and SQL interfaces.</summary>
    /// <returns>Whether the rows and table metadata match the committed snapshot.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        await using var database = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream(SqliteWalFixture.Wal());
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, true, CancellationToken.None).ConfigureAwait(false);
        var rows = new List<SqliteRow>();
        await foreach (var row in snapshot.ReadTableAsync("readings", CancellationToken.None).ConfigureAwait(false))
        {
            rows.Add(row);
        }

        const long secondId = 2;
        const int expectedCount = 2;
        return rows.Count == expectedCount
            && rows[0].RowId == 1 && rows[0].Values is [null, "after"]
            && rows[1].RowId == secondId && rows[1].Values is [null, "second"]
            && await VerifyQueryAsync(snapshot).ConfigureAwait(false)
            && await VerifyMigrationAsync(snapshot).ConfigureAwait(false);
    }

    /// <summary>Verifies that SQL exposes the committed row and its restored key.</summary>
    /// <param name="snapshot">Open WAL snapshot.</param>
    /// <returns>Whether metadata and values agree.</returns>
    private static async Task<bool> VerifyQueryAsync(SqliteSnapshot snapshot)
    {
        const long secondId = 2;
        const int expectedQueryCount = 1;
        var table = await snapshot.DescribeTableAsync("readings", CancellationToken.None).ConfigureAwait(false);
        var queryRows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in snapshot.QuerySqliteAsync("SELECT id, value FROM sqlite_scan('input','readings') WHERE id = 2", CancellationToken.None).ConfigureAwait(false))
        {
            queryRows.Add(row);
        }

        return table.Columns.Count > 0 && table.Columns[0].IsRowIdAlias
            && queryRows.Count == expectedQueryCount
            && queryRows[0].TryGetValue("id", out var id) && id is secondId
            && queryRows[0].TryGetValue("value", out var value) && value is "second";
    }

    /// <summary>Imports committed identifiers through a projected query into a typed catalog.</summary>
    /// <param name="snapshot">Open WAL snapshot.</param>
    /// <returns>Whether the restored identifier was published.</returns>
    private static async Task<bool> VerifyMigrationAsync(SqliteSnapshot snapshot)
    {
        const long expectedId = 2;
        var database = new Database();
        var keys = new TableDefinition<long, long>("keys", static row => row);
        var result = await SqliteMigration.ImportQueryAsync(
            database,
            snapshot,
            "SELECT id FROM sqlite_scan('input','readings') WHERE id = 2",
            keys,
            static row => (long)row["id"]!,
            new() { ExpectedRows = 1, ExpectedColumns = 1 },
            CancellationToken.None).ConfigureAwait(false);
        return result.Atomic && database.Current.Open(keys).Current.Rows[expectedId] == expectedId;
    }
}
