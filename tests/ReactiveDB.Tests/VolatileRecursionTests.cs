// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks demand and shared evaluation of volatile recursive definitions.</summary>
public sealed class VolatileRecursionTests
{
    /// <summary>Creates the observable counter.</summary>
    private const string CreateIds = "CREATE SEQUENCE ids";

    /// <summary>Probes the counter after the statement.</summary>
    private const string NextId = "SELECT nextval('ids') AS n";

    /// <summary>Reads a prefix twice, extending it on the second read only.</summary>
    /// <param name="mode">Materialization directive.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("NOT MATERIALIZED")]
    [Arguments("MATERIALIZED")]
    public async Task PrefixResumesOnce(string mode)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateIds, token);
        _ = await db.ExecuteSqlAsync("SET recursive_max_rows = 3", token);
        var sql = $"WITH RECURSIVE t(n) AS {mode} (SELECT nextval('ids') UNION ALL SELECT nextval('ids') FROM t) "
            + "SELECT n FROM (SELECT n FROM t LIMIT 1) p UNION ALL SELECT n FROM (SELECT n FROM t LIMIT 3) q";
        var rows = await db.ExecuteReturningAsync(sql, token);
        await Assert.That(Values(rows, "n")).IsEqualTo("1,1,2,3");
        var next = await db.ExecuteReturningAsync(NextId, token);
        const long expected = 4;
        await Assert.That(next[0]["n"]).IsEqualTo(expected);
    }

    /// <summary>A failed producer rolls sequence effects back with its statement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedProducerRollsBack()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateIds, token);
        _ = await db.ExecuteSqlAsync("SET recursive_max_rows = 1", token);
        const string sql = "WITH RECURSIVE t(n) AS (SELECT nextval('ids') UNION ALL SELECT nextval('ids') FROM t) SELECT n FROM t";
        await Assert.That(async () => await db.ExecuteReturningAsync(sql, token)).Throws<InvalidOperationException>();
        var next = await db.ExecuteReturningAsync(NextId, token);
        await Assert.That(next[0]["n"]).IsEqualTo(1L);
    }

    /// <summary>Keyed and unkeyed members see the same generated values in one execution.</summary>
    /// <param name="key">Optional key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("USING KEY (n)")]
    public async Task SharedCycle(string key)
    {
        var calls = 0;
        var callback = ApplicationScalarFunction.Create<int, int>("app_tick", _ => ++calls);
        var db = new Database([new("ticks", "1.0.0", [callback])]);
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("LOAD ticks", token);
        var sql = $"WITH RECURSIVE a(n,v) {key} AS NOT MATERIALIZED (SELECT 0, app_tick(1) UNION ALL SELECT n+1, app_tick(v) FROM b WHERE n<1), "
            + "b(n,v) AS (SELECT 0, 0 UNION ALL SELECT n+1, v FROM a WHERE n<1) "
            + "SELECT v FROM a UNION ALL SELECT v FROM b UNION ALL SELECT v FROM a";
        var query = db.Current.QuerySql(sql, token);
        await Assert.That(calls).IsEqualTo(0);
        var rows = await query.ToArrayAsync(token);
        await Assert.That(Values(rows, "v")).IsEqualTo("1,2,0,1,1,2");
        rows = await query.ToArrayAsync(token);
        await Assert.That(Values(rows, "v")).IsEqualTo("3,4,0,3,3,4");
    }

    /// <summary>An unused volatile recursion stays unopened during dynamic schema discovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnusedProducerWithPivot()
    {
        const string sql = "WITH RECURSIVE t(n) AS (SELECT random() UNION ALL SELECT random() FROM t) "
            + "PIVOT (VALUES ('a',1)) p(k,n) ON k USING SUM(n)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
    }

    /// <summary>Stops a cycle before evaluating the other member's next candidate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LimitStopsCycle()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateIds, token);
        _ = await db.ExecuteSqlAsync("SET recursive_max_rows = 3", token);
        const string sql = "WITH RECURSIVE a(n) AS (SELECT nextval('ids') UNION ALL SELECT nextval('ids') FROM b), "
            + "b(n) AS (SELECT nextval('ids') UNION ALL SELECT nextval('ids') FROM a) SELECT n FROM b LIMIT 2";
        var rows = await db.ExecuteReturningAsync(sql, token);
        await Assert.That(Values(rows, "n")).IsEqualTo("1,3");
        var next = await db.ExecuteReturningAsync(NextId, token);
        const long expected = 4;
        await Assert.That(next[0]["n"]).IsEqualTo(expected);
    }

    /// <summary>Linked reader cancellation releases a suspended producer without cancelling the query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentReaders()
    {
        using var statement = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        const string sql = "WITH RECURSIVE t(n,v) AS (SELECT 1, random() UNION ALL SELECT n+1, random() FROM t WHERE n<2) SELECT v FROM t";
        var query = new Database().Current.QuerySql(sql, statement.Token);
        await using var first = query.GetAsyncEnumerator(reader.Token);
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        using var other = new CancellationTokenSource();
        var rows = await query.ToArrayAsync(other.Token);
        const int count = 2;
        await Assert.That(rows.Length).IsEqualTo(count);
        await reader.CancelAsync();
        await Assert.That(async () => await first.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(statement.IsCancellationRequested).IsFalse();
    }

    /// <summary>Reads one column in encounter order.</summary>
    /// <param name="rows">Result rows.</param>
    /// <param name="name">Column name.</param>
    /// <returns>Comma-separated values.</returns>
    private static string Values(IEnumerable<IReadOnlyDictionary<string, object?>> rows, string name)
    {
        var values = new List<object?>();
        foreach (var row in rows)
        {
            values.Add(row[name]);
        }

        return string.Join(",", values);
    }
}
