// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL integer series table functions against database snapshots.</summary>
public sealed class SqlSeriesTests
{
    /// <summary>The number two.</summary>
    private const int Two = 2;

    /// <summary>The number three.</summary>
    private const int Three = 3;

    /// <summary>The number four.</summary>
    private const int Four = 4;

    /// <summary>The number five.</summary>
    private const int Five = 5;

    /// <summary>Checks default arguments, signed steps, and inclusive or exclusive endpoints.</summary>
    /// <param name="sql">Series query with an aliased output column.</param>
    /// <param name="count">Expected row count.</param>
    /// <param name="first">Expected first value, when present.</param>
    /// <param name="step">Expected difference between values.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT * FROM range(3) AS t(i)", Three, 0L, 1L)]
    [Arguments("SELECT * FROM generate_series(3) AS t(i)", Four, 0L, 1L)]
    [Arguments("SELECT * FROM range(-2, 3) AS t(i)", Five, -2L, 1L)]
    [Arguments("SELECT * FROM generate_series(-2, 2) AS t(i)", Five, -2L, 1L)]
    [Arguments("SELECT * FROM range(1, 6, 2) AS t(i)", Three, 1L, 2L)]
    [Arguments("SELECT * FROM generate_series(1, 5, 2) AS t(i)", Three, 1L, 2L)]
    [Arguments("SELECT * FROM range(5, 0, -2) AS t(i)", Three, 5L, -2L)]
    [Arguments("SELECT * FROM generate_series(5, 1, -2) AS t(i)", Three, 5L, -2L)]
    [Arguments("SELECT * FROM range(2, 2) AS t(i)", 0, 0L, 1L)]
    [Arguments("SELECT * FROM generate_series(2, 2) AS t(i)", 1, 2L, 1L)]
    [Arguments("SELECT * FROM range(3, 0) AS t(i)", 0, 0L, 1L)]
    [Arguments("SELECT * FROM generate_series(0, 3, -1) AS t(i)", 0, 0L, -1L)]
    public async Task SeriesProducesExpectedValues(string sql, int count, long first, long step)
    {
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["i"]).IsEqualTo(first + (index * step));
        }
    }

    /// <summary>Checks the default output column names for both functions.</summary>
    /// <param name="sql">Series query.</param>
    /// <param name="column">Expected output column.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT * FROM range(1)", "range")]
    [Arguments("SELECT * FROM generate_series(0)", "generate_series")]
    public async Task SeriesUsesFunctionNameAsColumn(string sql, string column)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(1);
        await Assert.That(row[column]).IsEqualTo(0L);
    }

    /// <summary>Stops safely when the next step would overflow a signed 64-bit integer.</summary>
    /// <param name="sql">Series query near an integer limit.</param>
    /// <param name="expected">The sole value in the series.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT * FROM generate_series(9223372036854775807, 9223372036854775807, 1) AS t(i)", long.MaxValue)]
    [Arguments("SELECT * FROM generate_series(-9223372036854775808, -9223372036854775808, -1) AS t(i)", long.MinValue)]
    [Arguments("SELECT * FROM range(9223372036854775806, 9223372036854775807, 2) AS t(i)", long.MaxValue - 1)]
    [Arguments("SELECT * FROM range(-9223372036854775807, -9223372036854775808, -2) AS t(i)", long.MinValue + 1)]
    public async Task SeriesStopsAtIntegerLimits(string sql, long expected)
    {
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["i"]).IsEqualTo(expected);
    }

    /// <summary>Limits a large generated series without exhausting it.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LimitRestrictsGeneratedRows()
    {
        var rows = await new Database().Current.QuerySql("SELECT * FROM range(9223372036854775807) AS t(i) LIMIT 3", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Three);
        await Assert.That(rows[0]["i"]).IsEqualTo(0L);
        await Assert.That(rows[Two]["i"]).IsEqualTo((long)Two);
    }

    /// <summary>Uses the aliased column in filtering and aggregation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FilterAndAggregateSeries()
    {
        var row = await new Database().Current.QuerySql("SELECT COUNT(*) AS n FROM generate_series(1, 5) AS t(i) WHERE i >= 3", CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo((long)Three);
    }

    /// <summary>Joins generated sources with other generators and locally bound relations.</summary>
    /// <param name="sql">Query returning a single shared key.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT k FROM range(2) t(k) JOIN generate_series(1, 3) s(k) USING (k)")]
    [Arguments("WITH src AS (SELECT range AS k FROM range(2)) SELECT k FROM src JOIN generate_series(1, 3) s(k) USING (k)")]
    [Arguments("WITH src AS (SELECT range AS k FROM range(2)) SELECT k FROM generate_series(1, 3) s(k) JOIN src USING (k)")]
    public async Task JoinGeneratedSources(string sql)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["k"]).IsEqualTo(1L);
    }

    /// <summary>Checks consumer cancellation independently of query cancellation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SeriesCancellation()
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var rows = new Database().Current.QuerySql("SELECT * FROM range(3)", query.Token);
        await Assert.That(await rows.CountAsync(consumer.Token)).IsEqualTo(Three);
        await using var cursor = rows.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await consumer.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Compares closed-form aggregates with a full scan of identical values.</summary>
    /// <param name="input">Series call.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("range(0)")]
    [Arguments("range(1, 12, 3)")]
    [Arguments("range(5, -8, -2)")]
    [Arguments("generate_series(2, 6, 3)")]
    [Arguments("generate_series(-13, -18, -1)")]
    [Arguments("generate_series(1, 1, 1)")]
    [Arguments("range(-1, -5, 2)")]
    public async Task AggregateEquivalence(string input)
    {
        var snapshot = new Database().Current;
        var query = $"SELECT COUNT(*) AS n, SUM(i) AS s, AVG(i) AS a, MIN(i) AS lo, MAX(i) AS hi, COUNT(DISTINCT i) AS d FROM {input} t(i)";
        var actual = await snapshot.QuerySql(query, CancellationToken.None).SingleAsync();
        var scan = await snapshot.QuerySql($"{query} WHERE i IS NOT NULL", CancellationToken.None).SingleAsync();
        foreach (var column in scan)
        {
            await Assert.That(actual[column.Key]).IsEqualTo(column.Value);
        }
    }

    /// <summary>Checks whole-series shortcuts preserve grouping and post-aggregation filters.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GroupedAndFilteredSeries()
    {
        var snapshot = new Database().Current;
        const string groups = "SELECT i, COUNT(*) AS n FROM range(3) t(i) GROUP BY i";
        await Assert.That(await snapshot.QuerySql(groups, CancellationToken.None).CountAsync()).IsEqualTo(Three);
        const string filtered = "SELECT COUNT(*) AS n FROM range(3) t(i) HAVING n > 4";
        await Assert.That(await snapshot.QuerySql(filtered, CancellationToken.None).CountAsync()).IsEqualTo(0);
    }

    /// <summary>Reduces a range with more elements than fit in a 32-bit row count.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LargeSeries()
    {
        const string sql = "SELECT COUNT(*) AS n FROM range(9223372036854775807)";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(Five));
        var row = await new Database().Current.QuerySql(sql, timeout.Token).SingleAsync(timeout.Token);
        await Assert.That(row["n"]).IsEqualTo(long.MaxValue);
    }

    /// <summary>Rejects invalid series arguments and a zero step.</summary>
    /// <param name="sql">Invalid series query.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT * FROM unknown_generator(1)")]
    [Arguments("SELECT * FROM range()")]
    [Arguments("SELECT * FROM range(1, 2, 0)")]
    [Arguments("SELECT * FROM generate_series(1, 2, 0)")]
    [Arguments("SELECT * FROM range(1, 2, 3, 4)")]
    [Arguments("SELECT * FROM range(1.5)")]
    [Arguments("SELECT * FROM generate_series('1')")]
    [Arguments("SELECT * FROM range(9223372036854775808)")]
    [Arguments("SELECT * FROM range(1,)")]
    public async Task InvalidSeriesArgumentsThrowFormatException(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
