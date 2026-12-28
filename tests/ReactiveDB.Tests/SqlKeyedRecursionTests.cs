// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises recursive CTEs with keyed accumulated state.</summary>
public sealed class SqlKeyedRecursionTests
{
    /// <summary>Pair size.</summary>
    private const int Two = 2;

    /// <summary>Final iteration.</summary>
    private const int Three = 3;

    /// <summary>Stable payload.</summary>
    private const int Ten = 10;

    /// <summary>Replaces a key's earlier payload with its last generated payload.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task LastValueWins(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE t(id, v) USING KEY (id) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM t WHERE v < 3) SELECT * FROM t";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(Three);
    }

    /// <summary>Does not continue recursively when UNION reproduces an unchanged key and payload.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task UnionConvergesOnUnchangedPayload(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE t(id, v) USING KEY (id) AS (SELECT 1, 10 UNION SELECT id, v FROM t) SELECT * FROM t";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(Ten);
    }

    /// <summary>Uses all key columns to distinguish accumulated rows.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task CompositeKeys(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE t(a, b, v) USING KEY (a, b) AS (VALUES (1, 1, 0), (1, 2, 0) UNION ALL SELECT a, b, v + 1 FROM t WHERE v < 2) SELECT * FROM t ORDER BY a, b";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["a"]).IsEqualTo(1);
        await Assert.That(rows[0]["b"]).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(Two);
        await Assert.That(rows[1]["a"]).IsEqualTo(1);
        await Assert.That(rows[1]["b"]).IsEqualTo(Two);
        await Assert.That(rows[1]["v"]).IsEqualTo(Two);
    }

    /// <summary>Replays the final accumulated state on successive enumerations.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task RepeatedEnumeration(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE t(id, v) USING KEY (id) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM t WHERE v < 2) SELECT * FROM t";
        var query = new Database().Current.QuerySql(sql, cancellationToken);
        for (var iteration = 0; iteration < Two; iteration++)
        {
            var rows = await query.ToArrayAsync(cancellationToken);
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]["id"]).IsEqualTo(1);
            await Assert.That(rows[0]["v"]).IsEqualTo(Two);
        }
    }

    /// <summary>Exposes rows from earlier generations through the recurring namespace.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task RecurringReadsEarlierGenerations(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE t(id, v) USING KEY (id) AS (SELECT 1, 0 UNION ALL SELECT d.id + 1, d.v + 1 "
            + "FROM t d JOIN recurring.t h ON h.id = 1 WHERE d.id < 3) SELECT * FROM t ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(Three);
        for (var index = 0; index < Three; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(index + 1);
            await Assert.That(rows[index]["v"]).IsEqualTo(index);
        }
    }

    /// <summary>Feeds the final keyed rows into an insert.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task FeedsInsert(CancellationToken cancellationToken)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, v INT)", cancellationToken);
        const string sql = "WITH RECURSIVE t(id, v) USING KEY (id) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM t WHERE v < 3) INSERT INTO items SELECT * FROM t";
        await Assert.That(await db.ExecuteSqlAsync(sql, cancellationToken)).IsEqualTo(1L);
        var rows = await db.Current.QuerySql("SELECT id, v FROM items", cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(Three);
    }
}
