// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Validates discovery before dependent relational operations.</summary>
public sealed class PivotCompositionTests
{
    /// <summary>Source with a deliberately unsorted category domain.</summary>
    private const string Pivot = "PIVOT (VALUES ('b',1),('a',2)) t(k,n) ON k USING SUM(n)";

    /// <summary>Expected higher value.</summary>
    private const decimal Two = 2;

    /// <summary>Captures the dynamic schema for a table and aligns subsequent inserts by name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TableAndInsert()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE totals AS {Pivot}", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO totals BY NAME {Pivot}", CancellationToken.None);
        var row = await db.Current.QuerySql("SELECT SUM(b) AS total FROM totals", CancellationToken.None).SingleAsync();
        await Assert.That(row["total"]).IsEqualTo((Int128)Two);
        var stored = await db.Current.QuerySql("DESCRIBE totals", CancellationToken.None).ToArrayAsync();
        await Assert.That(stored[0]["column_type"]).IsEqualTo("HUGEINT");
        await Assert.That(stored[1]["column_type"]).IsEqualTo("HUGEINT");
        var fields = await db.Current.QuerySql($"DESCRIBE {Pivot}", CancellationToken.None).ToArrayAsync();
        await Assert.That(fields[0]["column_name"]).IsEqualTo("a");
        await Assert.That(fields[1]["column_name"]).IsEqualTo("b");
    }

    /// <summary>Reuses generated fields in a derived table with explicit labels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DerivedLabels()
    {
        const string sql = $"SELECT y, x FROM ({Pivot}) q(x, y)";
        await GroupingAssertions.CheckAsync(sql, [[1M, Two]]);
    }

    /// <summary>Reverses a dynamic pivot through a second reshape.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RoundTrip()
    {
        const string sql = $"UNPIVOT ({Pivot}) q ON COLUMNS(*)";
        await GroupingAssertions.CheckAsync(sql, [["a", Two], ["b", 1M]]);
    }

    /// <summary>Resolves independent pivots before joining their generated fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Join()
    {
        const string sql = $"WITH p AS ({Pivot}), q AS ({Pivot}) SELECT p.a, q.b FROM p JOIN q ON p.a = q.a";
        await GroupingAssertions.CheckAsync(sql, [[Two, 1M]]);
    }

    /// <summary>Resolves a shared category domain once for both a dependent CTE and the final join.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SharedDefinition()
    {
        const string sql = $"WITH p AS ({Pivot}), q AS (SELECT a FROM p) SELECT q.a, p.b FROM q JOIN p ON q.a = p.a";
        await GroupingAssertions.CheckAsync(sql, [[Two, 1M]]);
    }

    /// <summary>Replays typed and dynamic queries independently of consumer cancellation.</summary>
    /// <param name="axis">Category specification.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("k")]
    [Arguments("k IN ('a','b')")]
    public async Task Replay(string axis)
    {
        using var producer = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var stream = new Database().Current.QuerySql($"PIVOT (VALUES ('b',1),('a',2)) t(k,n) ON {axis} USING SUM(n)", producer.Token);
        var row = await stream.FirstAsync(consumer.Token);
        await Assert.That(row["a"]).IsEqualTo(Two);
        var replay = await stream.ToSignal().CollectArrayAsync();
        await Assert.That(replay[0]["b"]).IsEqualTo(1M);
    }

    /// <summary>Reevaluates stored pivots within the captured snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task View()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE samples (k VARCHAR, n INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO samples VALUES ('a', 2)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE VIEW measured AS PIVOT samples ON k USING SUM(n)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE VIEW renamed (amount) AS PIVOT samples ON k USING SUM(n)", CancellationToken.None);
        var snapshot = db.Current;
        _ = await db.ExecuteSqlAsync("INSERT INTO samples VALUES ('b', 3)", CancellationToken.None);
        using var producer = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var first = await snapshot.QuerySql("SELECT * FROM measured", producer.Token).FirstAsync(consumer.Token);
        await Assert.That(first["a"]).IsEqualTo(Two);
        var named = await snapshot.QuerySql("SELECT * FROM renamed", CancellationToken.None).SingleAsync();
        await Assert.That(named["amount"]).IsEqualTo(Two);
        await Assert.That(async () => await db.Current.QuerySql("SELECT * FROM measured", CancellationToken.None).CountAsync()).Throws<FormatException>();
    }

    /// <summary>A query with a subquery reads the columns that a stored pivot finds at run time.</summary>
    /// <param name="sql">Query of the view.</param>
    /// <param name="expected">Rows with their labels.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM measured WHERE EXISTS (SELECT 1)", "id,a,b:1,5,|id,a,b:2,6,7")]
    [Arguments("SELECT id FROM measured WHERE EXISTS (SELECT 1 FROM samples WHERE n > 6)", "id:1|id:2")]
    [Arguments("SELECT id, (SELECT max(n) FROM samples s WHERE s.id = m.id) AS n FROM measured m", "id,n:1,5|id,n:2,7")]
    [Arguments("SELECT b FROM measured WHERE id IN (SELECT id FROM samples WHERE n > 5)", "b:7")]
    public async Task ViewWithSubqueryKeepsColumns(string sql, string expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE samples (id INTEGER, k VARCHAR, n INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO samples VALUES (1, 'a', 5), (2, 'a', 6), (2, 'b', 7)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE VIEW measured AS PIVOT samples ON k USING SUM(n) GROUP BY id", CancellationToken.None);
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join('|', Array.ConvertAll(rows, static row => $"{string.Join(',', row.Keys)}:{string.Join(',', row.Values)}"))).IsEqualTo(expected);
    }
}
