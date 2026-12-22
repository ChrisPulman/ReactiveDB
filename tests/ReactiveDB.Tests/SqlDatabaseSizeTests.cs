// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks database size metadata against immutable snapshots.</summary>
public sealed class SqlDatabaseSizeTests
{
    /// <summary>Estimated cell slots.</summary>
    private const long Slots = 5L;

    /// <summary>Field Count.</summary>
    private const int FieldCount = 9;

    /// <summary>Display and native forms report the snapshot's table contents, excluding views.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InMemorySnapshots()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT, label TEXT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE numbers (value INT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE VIEW item_view AS SELECT id, label FROM items", CancellationToken.None);
        var empty = db.Current;
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'one'), (2, 'two')", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO numbers VALUES (3)", CancellationToken.None);
        var populated = db.Current;

        foreach (var sql in new[] { "PRAGMA database_size", "PRAGMA database_size()", "SELECT * FROM pragma_database_size()" })
        {
            await CheckAsync(empty, sql, 0L, display: true);
            await CheckAsync(populated, sql, Slots * IntPtr.Size, display: true);
        }

        const string native = "SELECT * FROM reactivedb_database_size()";
        await CheckAsync(empty, native, 0L, display: false);
        await CheckAsync(populated, native, Slots * IntPtr.Size, display: false);
    }

    /// <summary>Verifies all columns and their values for one in-memory snapshot.</summary>
    /// <param name="snapshot">Snapshot to query.</param>
    /// <param name="sql">Metadata query.</param>
    /// <param name="memory">Expected memory usage in bytes.</param>
    /// <param name="display">Whether byte sizes are formatted for display.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(DatabaseSnapshot snapshot, string sql, long memory, bool display)
    {
        var rows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        var row = rows[0];
        await Assert.That(row.Count).IsEqualTo(FieldCount);
        await Assert.That(row["database_name"]).IsEqualTo(SqlInformation.Catalog);
        await Assert.That(row["database_size"]).IsEqualTo(display ? (object)"0 bytes" : 0L);
        await Assert.That(row["block_size"]).IsEqualTo(0L);
        await Assert.That(row["total_blocks"]).IsEqualTo(0L);
        await Assert.That(row["used_blocks"]).IsEqualTo(0L);
        await Assert.That(row["free_blocks"]).IsEqualTo(0L);
        await Assert.That(row["wal_size"]).IsEqualTo(display ? (object)"0 bytes" : 0L);
        await Assert.That(row["memory_usage"]).IsEqualTo(display ? (object)$"{memory} bytes" : memory);
        await Assert.That(row["memory_limit"]).IsNull();
    }
}
