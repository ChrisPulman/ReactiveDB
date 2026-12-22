// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks dynamic prepared pivot schemas against execution snapshots.</summary>
public sealed class QueryPivotTests
{
    /// <summary>Initial pivot column names.</summary>
    private const string FirstSchema = "region,a";

    /// <summary>Prepared dynamic pivot execution.</summary>
    private const string Execute = "EXECUTE categories";

    /// <summary>The initial aggregate value.</summary>
    private const decimal Two = 2M;

    /// <summary>The added category aggregate value.</summary>
    private const decimal Three = 3M;

    /// <summary>Re-execution discovers added and removed categories instead of retaining a prepared schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreparedSchemaTracksCommittedCategories()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        var initial = await db.Current.QuerySql(Execute, token).SingleAsync();
        await Assert.That(string.Join(',', initial.Keys)).IsEqualTo(FirstSchema);
        await Assert.That(initial["a"]).IsEqualTo(Two);
        _ = await db.ExecuteSqlAsync("INSERT INTO sales VALUES ('east','b',3)", token);
        var added = await db.Current.QuerySql(Execute, token).SingleAsync();
        await Assert.That(string.Join(',', added.Keys)).IsEqualTo("region,a,b");
        await Assert.That(added["a"]).IsEqualTo(Two);
        await Assert.That(added["b"]).IsEqualTo(Three);
        _ = await db.ExecuteSqlAsync("DELETE FROM sales WHERE category = 'a'", token);
        var removed = await db.Current.QuerySql(Execute, token).SingleAsync();
        await Assert.That(string.Join(',', removed.Keys)).IsEqualTo("region,b");
        await Assert.That(removed["b"]).IsEqualTo(Three);
    }

    /// <summary>Lazy schema discovery and aggregate values both use the snapshot captured before later commits.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DiscoveryAndValuesShareCapturedSnapshot()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        var snapshot = db.Current;
        var pending = snapshot.QuerySql(Execute, token);
        _ = await db.ExecuteSqlAsync("UPDATE sales SET n = 9", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO sales VALUES ('east','b',3)", token);
        var retained = await pending.SingleAsync();
        await Assert.That(string.Join(',', retained.Keys)).IsEqualTo(FirstSchema);
        await Assert.That(retained["a"]).IsEqualTo(Two);
        var again = await snapshot.QuerySql(Execute, token).SingleAsync();
        await Assert.That(string.Join(',', again.Keys)).IsEqualTo(FirstSchema);
        await Assert.That(again["a"]).IsEqualTo(Two);
        var current = await db.Current.QuerySql(Execute, token).SingleAsync();
        await Assert.That(string.Join(',', current.Keys)).IsEqualTo("region,a,b");
        const decimal changed = 9M;
        await Assert.That(current["a"]).IsEqualTo(changed);
        await Assert.That(current["b"]).IsEqualTo(Three);
    }

    /// <summary>Creates a physical source and a prepared dynamic pivot relation.</summary>
    /// <returns>The prepared database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE sales (region VARCHAR, category VARCHAR, n INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO sales VALUES ('east','a',2)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("PREPARE categories AS SELECT * FROM (PIVOT sales ON category USING SUM(n) GROUP BY region) p", CancellationToken.None);
        return db;
    }
}
