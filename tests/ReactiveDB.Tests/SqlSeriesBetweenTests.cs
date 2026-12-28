// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

using TUnit.Assertions.Enums;

namespace ReactiveDB.Tests;

/// <summary>Compares batch and scalar SQL series filters.</summary>
public sealed class SqlSeriesBetweenTests
{
    /// <summary>Compares complete ordered results, including vector tails and scalar fallback.</summary>
    /// <param name="source">Input series.</param>
    /// <param name="predicate">Filter under test.</param>
    /// <param name="count">Expected number of matches.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("range(515)", "i BETWEEN 259 AND 514", 256)]
    [Arguments("generate_series(1028, 0, -2)", "I between +1 and 521", 260)]
    [Arguments("range(515)", "i BETWEEN 516 AND 900", 0)]
    [Arguments("range(515)", "i BETWEEN 10 AND 9", 0)]
    [Arguments("range(NULL)", "i BETWEEN 1 AND 10", 0)]
    [Arguments("range(4)", "i BETWEEN NULL AND 2", 0)]
    [Arguments("range(4)", "NULL BETWEEN 0 AND 2", 0)]
    [Arguments("range(4)", "i BETWEEN -9223372036854775809 AND 2", 3)]
    [Arguments("range(4)", "i BETWEEN 2 AND 9223372036854775808", 2)]
    [Arguments("generate_series(9223372036854775806, 9223372036854775807)", "i BETWEEN 9223372036854775806 AND 9223372036854775807", 2)]
    [Arguments("generate_series(-9223372036854775807, -9223372036854775808, -1)", "i BETWEEN -9223372036854775808 AND -9223372036854775808", 1)]
    public async Task MatchesScalarFilter(string source, string predicate, int count)
    {
        var snapshot = new Database().Current;
        var query = $"SELECT i FROM {source} t(i) WHERE ";
        var actual = await snapshot.QuerySql(query + predicate, CancellationToken.None).Select(static row => (long)row["i"]!).ToArrayAsync();
        var expected = await snapshot.QuerySql($"{query}({predicate})", CancellationToken.None).Select(static row => (long)row["i"]!).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(count);
        await Assert.That(actual).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>Compares closed-form reductions of a filtered series with the scalar scan, including runtime result types.</summary>
    /// <param name="source">Input series.</param>
    /// <param name="predicate">Filter under test.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("range(515)", "i BETWEEN 259 AND 514")]
    [Arguments("range(1, 1000, 7)", "i BETWEEN 3 AND 500")]
    [Arguments("generate_series(1028, 0, -2)", "i BETWEEN 1 AND 521")]
    [Arguments("generate_series(5, -40, -3)", "i BETWEEN -30 AND 4")]
    [Arguments("range(-20, 20)", "i BETWEEN -5 AND -5")]
    [Arguments("range(10)", "i BETWEEN -5 AND -1")]
    [Arguments("range(10, 0, -1)", "i BETWEEN 11 AND 20")]
    [Arguments("range(10)", "i BETWEEN 10 AND 20")]
    [Arguments("range(10)", "i BETWEEN 7 AND 3")]
    [Arguments("range(0)", "i BETWEEN 0 AND 10")]
    [Arguments("range(NULL)", "i BETWEEN 0 AND 10")]
    [Arguments("generate_series(9223372036854775800, 9223372036854775807, 3)", "i BETWEEN 9223372036854775801 AND 9223372036854775807")]
    [Arguments("generate_series(-9223372036854775801, -9223372036854775808, -2)", "i BETWEEN -9223372036854775808 AND -9223372036854775802")]
    public async Task AggregatesMatchScalarFilter(string source, string predicate)
    {
        var snapshot = new Database().Current;
        var query = $"SELECT COUNT(*) AS n, COUNT(i) AS c, SUM(i) AS s, AVG(i) AS a, MIN(i) AS lo, MAX(i) AS hi FROM {source} t(i) WHERE ";
        var actual = await snapshot.QuerySql(query + predicate, CancellationToken.None).SingleAsync();
        var expected = await snapshot.QuerySql($"{query}({predicate})", CancellationToken.None).SingleAsync();
        await Assert.That(actual.Keys).IsEquivalentTo(expected.Keys, CollectionOrdering.Matching);
        foreach (var column in expected)
        {
            await Assert.That(actual[column.Key]).IsEqualTo(column.Value);
            await Assert.That(actual[column.Key]?.GetType()).IsEqualTo(column.Value?.GetType());
        }
    }

    /// <summary>Keeps grouped, filtered-aggregate and HAVING queries on the row scan.</summary>
    /// <param name="query">Query whose shape requires the scan.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT i % 3 AS k, SUM(i) AS s FROM range(100) t(i) WHERE {0} GROUP BY i % 3 ORDER BY k")]
    [Arguments("SELECT SUM(i) AS s FROM range(100) t(i) WHERE {0} HAVING SUM(i) > 0")]
    [Arguments("SELECT SUM(i) FILTER (WHERE i > 20) AS s FROM range(100) t(i) WHERE {0}")]
    [Arguments("SELECT SUM(i * 2) AS s, COUNT(*) + 1 AS n FROM range(100) t(i) WHERE {0}")]
    public async Task UnsupportedShapesMatchScalarFilter(string query)
    {
        const string predicate = "i BETWEEN 10 AND 40";
        var snapshot = new Database().Current;
        var actual = await snapshot.QuerySql(string.Format(CultureInfo.InvariantCulture, query, predicate), CancellationToken.None).ToArrayAsync();
        var expected = await snapshot.QuerySql(string.Format(CultureInfo.InvariantCulture, query, $"({predicate})"), CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEquivalentTo(expected[index]);
        }
    }

    /// <summary>Reduces more filtered rows than any scan could visit, proving no per-row work.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReducesUnscannableFilteredSeries()
    {
        const string query = "SELECT COUNT(*) AS n, MIN(i) AS lo, MAX(i) AS hi FROM range(9223372036854775807) t(i) WHERE i BETWEEN 1 AND 9223372036854775805";
        const string sum = "SELECT SUM(i) AS s FROM generate_series(9223372036854775807, -9223372036854775808, -1) t(i) WHERE i BETWEEN -4000000000 AND 4000000001";
        const int timeoutSeconds = TestHangGuard.Seconds;
        const long expectedCount = 9_223_372_036_854_775_805L;
        const long expectedMaximum = 9_223_372_036_854_775_805L;
        const decimal expectedSum = 4_000_000_001M;

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        var snapshot = new Database().Current;
        var row = await snapshot.QuerySql(query, timeout.Token).SingleAsync(timeout.Token);
        await Assert.That(row["n"]).IsEqualTo(expectedCount);
        await Assert.That(row["lo"]).IsEqualTo(1L);
        await Assert.That(row["hi"]).IsEqualTo(expectedMaximum);
        var total = await snapshot.QuerySql(sum, timeout.Token).SingleAsync(timeout.Token);
        await Assert.That(total["s"]).IsEqualTo(expectedSum);
    }

    /// <summary>Observes cancellation before reducing a filtered series.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancelledFilteredReduction()
    {
        const string query = "SELECT SUM(i) AS s FROM range(100) t(i) WHERE i BETWEEN 1 AND 50";
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await new Database().Current.QuerySql(query, cancellation.Token).SingleAsync())
            .Throws<OperationCanceledException>();
    }

    /// <summary>Stops a filtered scan as soon as the SQL limit is met.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LimitDisposesActiveBatch()
    {
        const string query = "SELECT i FROM range(9223372036854775807) t(i) WHERE i BETWEEN 100 AND 9223372036854775807 LIMIT 1";
        const long firstMatch = 100L;

        var row = await new Database().Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["i"]).IsEqualTo(firstMatch);
    }

    /// <summary>Cancels a running scan that would otherwise traverse an unbounded number of rejected batches.</summary>
    /// <param name="cancelStatement">Use the statement token instead of the consumer token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task CancellationWhileScanningRejectedBatches(bool cancelStatement)
    {
        const string query = "SELECT i FROM range(9223372036854775807) t(i) WHERE i BETWEEN 0 AND 0";
        const int cancelDelayMilliseconds = 20;
        const int timeoutSeconds = TestHangGuard.Seconds;

        using var cancellation = new CancellationTokenSource();
        var snapshot = new Database().Current;
        var rows = snapshot.QuerySql(query, cancelStatement ? cancellation.Token : CancellationToken.None);
        await using var cursor = rows.GetAsyncEnumerator(cancelStatement ? CancellationToken.None : cancellation.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current["i"]).IsEqualTo(0L);
        await Assert.That(async () => await Task.Run(async () =>
        {
            cancellation.CancelAfter(TimeSpan.FromMilliseconds(cancelDelayMilliseconds));
            return await cursor.MoveNextAsync();
        }).WaitAsync(TimeSpan.FromSeconds(timeoutSeconds))).Throws<OperationCanceledException>();
    }
}
