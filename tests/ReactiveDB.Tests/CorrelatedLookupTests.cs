// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates parameter lifetimes, indexed lookups and general comparisons.</summary>
public sealed class CorrelatedLookupTests
{
    /// <summary>Checks matching rows across bounds, strides and key types.</summary>
    /// <param name="outer">Outer values.</param>
    /// <param name="inner">Inner relation.</param>
    /// <param name="expected">Matching rows.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("(VALUES (NULL), (1), (1.5), (2), (3), (5), (6))", "generate_series(5, 1, -2)", 3)]
    [Arguments("(VALUES (0), (1))", "range(0)", 0)]
    [Arguments("(VALUES (-9223372036854775809), (9223372036854775808))", "range(3)", 0)]
    [Arguments("(VALUES (NULL), (0), (1), (2), (3))", "(VALUES (NULL), (1), (1), (2))", 2)]
    [Arguments("range(4)", "(VALUES (0.0), (2.0), (NULL))", 2)]
    [Arguments("(VALUES (999999999999))", "range(1000000000000)", 1)]
    public async Task Lookup(string outer, string inner, int expected)
    {
        const int timeoutSeconds = TestHangGuard.Seconds;
        using var query = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        using var reader = new CancellationTokenSource();
        var sql = $"SELECT i FROM {outer} a(i) WHERE EXISTS (SELECT 1 FROM {inner} b(j) WHERE a.i = b.j)";
        var rows = new Database().Current.QuerySql(sql, query.Token);
        await Assert.That(await rows.CountAsync(reader.Token)).IsEqualTo(expected);
    }

    /// <summary>Verifies that duplicate inner rows remain visible to aggregates.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DuplicateCounts()
    {
        const string sql = "SELECT (SELECT COUNT(*) FROM (VALUES (1), (1), (NULL)) b(j) WHERE b.j = a.i) AS n FROM range(2) a(i) ORDER BY i";
        const long matches = 2;
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["n"]).IsEqualTo(0L);
        await Assert.That(rows[1]["n"]).IsEqualTo(matches);
    }

    /// <summary>Combines independent and dependent operands with repeated and joined outer names.</summary>
    /// <param name="sql">Query returning one value.</param>
    /// <param name="expected">Expected output.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT (SELECT 1) + (SELECT a.i + a.i) AS n FROM range(1,2) a(i)", 3)]
    [Arguments("SELECT (SELECT a.i + c.k) AS n FROM range(1,2) a(i) CROSS JOIN range(2,3) c(k)", 3)]
    [Arguments("SELECT (SELECT MAX(j) + a.i FROM range(3) b(j)) AS n FROM range(1,2) a(i)", 3)]
    [Arguments("SELECT (SELECT a.i FROM range(1) b(j) WHERE a.i = a.i) AS n FROM range(1,2) a(i)", 1)]
    [Arguments("SELECT (SELECT a.i FROM range(1) b(j) WHERE a.i = 1) AS n FROM range(1,2) a(i)", 1)]
    [Arguments("SELECT (SELECT a.i FROM range(1) b(j) WHERE 'a.i' = 'a.i') AS n FROM range(1,2) a(i)", 1)]
    public async Task Captures(string sql, long expected)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(expected);
    }

    /// <summary>Skips scalar projections for rejected rows even when the predicate is itself correlated.</summary>
    /// <param name="predicate">Filter that excludes outer rows with multiple matches.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("i = 1")]
    [Arguments("EXISTS (SELECT 1 FROM range(1,2) c(k) WHERE c.k = a.i)")]
    public async Task FilterBeforeProjection(string predicate)
    {
        var sql = $"SELECT (SELECT j FROM range(4) b(j) WHERE j < a.i) AS n FROM range(4) a(i) WHERE {predicate}";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(0L);
    }

    /// <summary>Interleaves readers and verifies that cancelled cursors leave independent lookup state.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IndependentReaders()
    {
        const string sql = "SELECT (SELECT b.j FROM (VALUES (0),(1)) b(j) WHERE b.j = a.i) AS n FROM range(2) a(i)";
        var query = new Database().Current.QuerySql(sql, CancellationToken.None);
        using var stop = new CancellationTokenSource();
        await using var first = query.GetAsyncEnumerator(stop.Token);
        await using var second = query.GetAsyncEnumerator();
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await stop.CancelAsync();
        await Assert.That(async () => await first.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(second.Current["n"]).IsEqualTo(1);
        await Assert.That(await second.MoveNextAsync()).IsFalse();
    }

    /// <summary>Each set operand binds its own aliases and only its own subqueries.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SeparateSetOperands()
    {
        const string sql = """
            SELECT (SELECT a.i) AS n FROM range(1) a(i)
            UNION ALL SELECT (SELECT b.j) AS n FROM range(1,2) b(j)
            UNION ALL SELECT 2 AS n
            """;
        const int expected = 3;
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected);
        await Assert.That(rows[0]["n"]).IsEqualTo(0L);
        await Assert.That(rows[1]["n"]).IsEqualTo(1L);
    }

    /// <summary>Rejects unknown outer names before enumeration.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnknownName()
    {
        const string sql = "SELECT (SELECT missing.i FROM range(1) b(j)) AS n FROM range(1) a(i)";
        await Assert.That(static () => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Rejects incompatible probes on integer series.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IncompatibleSeriesKey()
    {
        const string sql = "SELECT i FROM (VALUES ('text')) a(i) WHERE EXISTS (SELECT 1 FROM range(2) b(j) WHERE b.j = a.i)";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).CountAsync()).Throws<InvalidOperationException>();
    }
}
