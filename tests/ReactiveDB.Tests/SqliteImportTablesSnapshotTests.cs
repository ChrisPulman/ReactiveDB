// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks direct snapshot table migration with WAL and empty sources.</summary>
public sealed class SqliteImportTablesSnapshotTests
{
    /// <summary>Number of committed WAL rows.</summary>
    private const int WalRows = 2;

    /// <summary>Table backed by the WAL fixture.</summary>
    private static readonly string[] Readings = ["readings"];

    /// <summary>Empty table backed by an index fixture.</summary>
    private static readonly string[] Events = ["events"];

    /// <summary>Imports committed WAL values and creates queryable typed columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImportsCommittedWalSnapshot()
    {
        await using var data = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream(SqliteWalFixture.Wal());
        await using var source = await SqliteSnapshot.OpenWalAsync(data, wal, true, CancellationToken.None);
        var destination = new Database();
        var result = await SqliteMigration.ImportTablesAsync(destination, source, Readings, 1, CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo((long)WalRows);
        var rows = await destination.Current.QuerySql("SELECT id, value FROM readings ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(WalRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(rows[0]["value"]).IsEqualTo("after");
        await Assert.That(rows[1]["id"]).IsEqualTo((long)WalRows);
        await Assert.That(rows[1]["value"]).IsEqualTo("second");
    }

    /// <summary>An empty source still creates its declared columns and types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImportsEmptyTableSchema()
    {
        await using var data = new MemoryStream(SqliteIndexFixtures.Empty());
        await using var source = await SqliteSnapshot.OpenAsync(data, true, CancellationToken.None);
        var destination = new Database();
        var result = await SqliteMigration.ImportTablesAsync(destination, source, Events, 1, CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo(0L);
        var schema = await destination.Current.QuerySql(
            "SELECT string_agg(name, ', ' ORDER BY cid) AS names, string_agg(type, ', ' ORDER BY cid) AS types FROM pragma_table_info('events')",
            CancellationToken.None).SingleAsync();
        await Assert.That(schema["names"]).IsEqualTo("value, sensor, tick");
        await Assert.That(schema["types"]).IsEqualTo("VARCHAR, BIGINT, BIGINT");
        var rows = await destination.Current.QuerySql("SELECT value, sensor, tick FROM events", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows).IsEmpty();
    }
}
