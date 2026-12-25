// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks retained-row limits for ordered distinct queries on stored vectorized input.</summary>
public sealed class SqlOrderedDistinctLimitTests
{
    /// <summary>The session setting reported by a capacity failure.</summary>
    private const string Setting = "buffer_max_rows";

    /// <summary>The capacity used by these tests.</summary>
    private const string Configure = "SET buffer_max_rows TO 2";

    /// <summary>Creates the source table used by the ordered queries.</summary>
    private const string Schema = "CREATE TABLE items (k INTEGER)";

    /// <summary>Repeated rows spanning scan batches consume capacity only for distinct keys.</summary>
    /// <param name="distinct">Distinct projection syntax.</param>
    /// <returns>The test completion task.</returns>
    [Test]
    [Arguments("DISTINCT")]
    [Arguments("DISTINCT ON (k)")]
    public async Task DuplicateRowsFitWithinCapacity(string distinct)
    {
        const int count = 2;
        const int first = 1;
        const int second = 0;
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items SELECT i % 2 FROM range(4097) t(i)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(Configure, CancellationToken.None);
        var rows = await db.Current.QuerySql($"SELECT {distinct} k FROM items ORDER BY k DESC", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0]["k"]).IsEqualTo(first);
        await Assert.That(rows[1]["k"]).IsEqualTo(second);
    }

    /// <summary>A third distinct key fails before an ordered result can be emitted.</summary>
    /// <param name="distinct">Distinct projection syntax.</param>
    /// <returns>The test completion task.</returns>
    [Test]
    [Arguments("DISTINCT")]
    [Arguments("DISTINCT ON (k)")]
    public async Task UniqueRowsExceedCapacity(string distinct)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (0),(1),(0),(2)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(Configure, CancellationToken.None);
        var query = db.Current.QuerySql($"SELECT {distinct} k FROM items ORDER BY k DESC", CancellationToken.None);
        var error = await Assert.That(async () => await query.AnyAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(Setting);
    }

    /// <summary>A finite ordered prefix replaces retained keys without exceeding capacity.</summary>
    /// <param name="distinct">Distinct projection syntax.</param>
    /// <returns>The test completion task.</returns>
    [Test]
    [Arguments("DISTINCT")]
    [Arguments("DISTINCT ON (k)")]
    public async Task BoundedPrefixFitsWithinCapacity(string distinct)
    {
        const int count = 2;
        const int first = 6;
        const int second = 5;
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items SELECT i % 7 FROM range(4097) t(i)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(Configure, CancellationToken.None);
        var rows = await db.Current.QuerySql($"SELECT {distinct} k FROM items ORDER BY k DESC LIMIT 2", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0]["k"]).IsEqualTo(first);
        await Assert.That(rows[1]["k"]).IsEqualTo(second);
    }

    /// <summary>A zero limit produces no rows even when the input has more distinct keys than the capacity.</summary>
    /// <param name="distinct">Distinct projection syntax.</param>
    /// <returns>The test completion task.</returns>
    [Test]
    [Arguments("DISTINCT")]
    [Arguments("DISTINCT ON (k)")]
    public async Task ZeroLimitReturnsNoRows(string distinct)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (0),(1),(2)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(Configure, CancellationToken.None);
        var rows = await db.Current.QuerySql($"SELECT {distinct} k FROM items ORDER BY k DESC LIMIT 0", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }
}
