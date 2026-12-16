// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks streaming behavior, existence filters and name resolution.</summary>
public sealed class LateralStreamTests
{
    /// <summary>Pair count.</summary>
    private const int Two = 2;

    /// <summary>Rejects dependent join kinds without an independent right input.</summary>
    /// <param name="kind">Join modifier.</param>
    /// <param name="on">Join predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("RIGHT", " ON TRUE")]
    [Arguments("FULL", " ON TRUE")]
    [Arguments("POSITIONAL", "")]
    [Arguments("ASOF", " ON a.i >= b.n")]
    public async Task InvalidKinds(string kind, string on)
    {
        var sql = $"SELECT * FROM range(2) a(i) {kind} JOIN LATERAL (SELECT a.i AS n) b{on}";
        await Assert.That(() => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Short-circuits a dependent existence scan.</summary>
    /// <param name="kind">Existence modifier.</param>
    /// <param name="expected">Surviving key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SEMI", 1L)]
    [Arguments("ANTI", 0L)]
    public async Task Existence(string kind, long expected)
    {
        var sql = $"SELECT i FROM range(2) a(i) {kind} JOIN LATERAL (SELECT j FROM range(2) c(j) WHERE j < i) b ON TRUE";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["i"]).IsEqualTo(expected);
    }

    /// <summary>Local names win and otherwise a bare name can refer to the preceding source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Unqualified()
    {
        const string sql = "SELECT b.n FROM range(2) a(_i), LATERAL (SELECT _i + j AS n FROM range(1) c(j)) b ORDER BY n";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[1]["n"]).IsEqualTo(1L);
    }

    /// <summary>Excludes null and unequal keys before yielding a shared column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingKeys()
    {
        const string sql = "SELECT i FROM (VALUES (NULL), (1)) a(i) JOIN LATERAL (SELECT c.i FROM range(3) c(i) WHERE a.i IS NULL OR c.i >= 0) b USING (i)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["i"]).IsEqualTo(1);
    }

    /// <summary>Forwards a bare name from an enclosing lateral frame.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EnclosingFrame()
    {
        const string sql = "SELECT b.n FROM range(1) a(i) CROSS JOIN LATERAL (SELECT c.n FROM range(1) d(j) CROSS JOIN LATERAL (SELECT i + j AS n) c) b";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(0L);
    }

    /// <summary>Both forms of the equality probe return identical keys.</summary>
    /// <param name="predicate">Key comparison.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("i = j")]
    [Arguments("j = i")]
    [Arguments("c.j = a.i")]
    [Arguments("i = a.i AND j = i")]
    public async Task MatchedKey(string predicate)
    {
        var sql = $"SELECT a.i, b.j FROM range(4) a(i) CROSS JOIN LATERAL (SELECT j FROM range(2) c(j) WHERE {predicate}) b";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["j"]).IsEqualTo(0L);
        await Assert.That(rows[1]["j"]).IsEqualTo(1L);
    }

    /// <summary>Does not evaluate a failing row after the requested page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FirstPage()
    {
        const string sql = "SELECT b.n FROM range(2) a(i) CROSS JOIN LATERAL (SELECT a.i + CAST(v AS INT) AS n FROM (VALUES ('1'), ('invalid')) t(v)) b LIMIT 1";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(1L);
    }

    /// <summary>Commas in projections and function calls keep scalar semantics.</summary>
    /// <param name="sql">Statement with a subquery after a comma.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 'FROM' AS label, (SELECT 1) AS n FROM range(1) a(i)")]
    [Arguments("SELECT 1 AS n FROM range(1) a(i) WHERE COALESCE(NULL, (SELECT 1)) = 1")]
    [Arguments("SELECT 1 AS n FROM range(1) a(i) JOIN range(1) b(j) ON COALESCE(NULL, (SELECT 1)) = 1")]
    [Arguments("SELECT b.n FROM range(1) a(i), (SELECT CAST(i + 1 AS INT) AS n) b")]
    public async Task CommaContext(string sql)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(1);
    }

    /// <summary>Checks projection, cancellation, replay and left padding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FluentStream()
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var left = new[] { 1, Two }.ToAsyncEnumerable();
        var rows = left.LateralJoin(
            static (x, _) => Enumerable.Range(0, x).ToAsyncEnumerable(),
            static (_, y) => y > 0,
            (static (x, y) => x + y, static x => -x),
            query.Token);
        int[] expected = [-1, 3];
        await Assert.That(await rows.ToArrayAsync(consumer.Token)).IsEquivalentTo(expected);
        await using var cursor = rows.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await consumer.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }
}
