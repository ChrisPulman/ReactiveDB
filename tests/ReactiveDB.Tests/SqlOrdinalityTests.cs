// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies source ordinality survives filtering and sorting.</summary>
public sealed class SqlOrdinalityTests
{
    /// <summary>Two source rows.</summary>
    private const int Two = 2;

    /// <summary>Second source position.</summary>
    private const long Second = 2;

    /// <summary>Third source position.</summary>
    private const long Third = 3;

    /// <summary>Checks position assignment before filtering.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PositionsPrecedeFilters()
    {
        var rows = await new Database().Current.QuerySql("SELECT i, n FROM range(3) WITH ORDINALITY AS t(i,n) WHERE i > 0 ORDER BY n DESC", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["n"]).IsEqualTo(Third);
        await Assert.That(rows[1]["n"]).IsEqualTo(Second);
    }

    /// <summary>Checks default and partial aliases, empty sources and joins.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="count">Expected count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM range(2) WITH ORDINALITY", 2)]
    [Arguments("SELECT * FROM range(3) WITH ORDINALITY LIMIT 1", 1)]
    [Arguments("SELECT * FROM generate_series(2,0,-1) WITH ORDINALITY AS t(i)", 3)]
    [Arguments("SELECT * FROM range(NULL) WITH ORDINALITY", 0)]
    [Arguments("SELECT * FROM range(0) WITH ORDINALITY", 0)]
    [Arguments("SELECT * FROM range(DATE '2026-01-01', DATE '2026-01-03', INTERVAL '1 day') WITH ORDINALITY", 2)]
    [Arguments("SELECT * FROM range(2) WITH ORDINALITY AS a(i,n) CROSS JOIN range(2) WITH ORDINALITY AS b(j,m)", 4)]
    public async Task SourcesExposePositions(string sql, int count)
    {
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
    }

    /// <summary>Rejects unsupported source forms.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM range(2) AS t(i,n)")]
    [Arguments("SELECT * FROM range(2) WITH ORDINALITY AS t(i,i)")]
    [Arguments("SELECT * FROM range(2) WITH ORDINALITY AS t(ordinality)")]
    [Arguments("SELECT * FROM range(2) WITH ORDINALITY AS t(ORDINALITY)")]
    [Arguments("SELECT * FROM range(2) WITH ORDINALITY AS t(i,I)")]
    [Arguments("SELECT * FROM range(2) WITH ORDINALITY AS t(i,n,x)")]
    [Arguments("SELECT * FROM range(2) WITH ORDINALITY WITH ORDINALITY")]
    public async Task RejectsUnsupportedForms(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Checks join numbering belongs to each original source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JoinPositionsAreIndependent()
    {
        var rows = await new Database().Current.QuerySql(
            "SELECT a.n AS left_position, b.m AS right_position FROM range(2) WITH ORDINALITY AS a(i,n) "
            + "CROSS JOIN range(2) WITH ORDINALITY AS b(j,m) WHERE a.i = 1 ORDER BY right_position DESC",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["left_position"]).IsEqualTo(Second);
        await Assert.That(rows[0]["right_position"]).IsEqualTo(Second);
        await Assert.That(rows[1]["right_position"]).IsEqualTo(1L);
    }

    /// <summary>Stops source numbering on independent consumer cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConsumerCancellation()
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var rows = new Database().Current.QuerySql("SELECT * FROM range(3) WITH ORDINALITY", query.Token);
        await using var cursor = rows.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await consumer.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Propagates asynchronous source failures while disposing the iterator.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SourceFailurePropagates()
    {
        var projection = SqlGrammar.Parse("SELECT * FROM range(1)");
        var result = SqlOrdinality.Bind(FailingSource(), "range", string.Empty, projection, null, "BIGINT", CancellationToken.None);
        await Assert.That(async () => await result.Rows.ToArrayAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Combines independent source and consumer cancellation tokens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SourceAndConsumerTokensAreCombined()
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await using var cursor = SqlOrdinality.Enumerate(FailingSource(), query.Token).GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current.Position).IsEqualTo(1L);
    }

    /// <summary>Supplies an asynchronous producer that fails after its first row.</summary>
    /// <returns>Partial source.</returns>
    /// <exception cref="InvalidOperationException">The producer fails after its first row.</exception>
    private static async IAsyncEnumerable<long> FailingSource()
    {
        await Task.Yield();
        yield return 1;
        throw new InvalidOperationException("Source failed.");
    }
}
