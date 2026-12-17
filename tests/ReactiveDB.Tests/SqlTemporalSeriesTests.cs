// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises calendar table source bounds, stepping and validation.</summary>
public sealed class SqlTemporalSeriesTests
{
    /// <summary>Expected two-row count.</summary>
    private const int Two = 2;

    /// <summary>Expected three-row count.</summary>
    private const int Three = 3;

    /// <summary>Half a second in milliseconds.</summary>
    private const int HalfSecond = 500;

    /// <summary>Checks inclusive and exclusive bounds in both directions.</summary>
    /// <param name="function">Source function.</param>
    /// <param name="arguments">SQL bounds and step.</param>
    /// <param name="expected">Expected ISO timestamps.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("range", "DATE '2024-01-01', DATE '2024-01-03', INTERVAL 1 DAY", "2024-01-01,2024-01-02")]
    [Arguments("generate_series", "DATE '2024-01-01', DATE '2024-01-03', INTERVAL 1 DAY", "2024-01-01,2024-01-02,2024-01-03")]
    [Arguments("range", "DATE '2024-01-03', DATE '2024-01-01', INTERVAL '-1 day'", "2024-01-03,2024-01-02")]
    [Arguments("generate_series", "DATE '2024-01-03', DATE '2024-01-01', INTERVAL '-1 day'", "2024-01-03,2024-01-02,2024-01-01")]
    [Arguments("generate_series", "DATE '2024-01-31', DATE '2024-03-31', INTERVAL 1 MONTH", "2024-01-31,2024-02-29,2024-03-29")]
    [Arguments("generate_series", "DATE '2024-03-31', DATE '2024-01-01', INTERVAL '-1 month'", "2024-03-31,2024-02-29,2024-01-29")]
    [Arguments("generate_series", "DATE '2024-01-01', DATE '2024-01-01', INTERVAL 1 HOUR", "2024-01-01")]
    [Arguments("generate_series", "DATE '2024-01-01', DATE '2024-01-01', INTERVAL '-1 hour'", "2024-01-01")]
    [Arguments("range", "DATE '2024-01-01', DATE '2024-01-01', INTERVAL 1 DAY", "")]
    [Arguments("range", "DATE '2024-01-01', DATE '2024-01-01', INTERVAL '-1 day'", "")]
    [Arguments("range", "DATE '2024-01-03', DATE '2024-01-01', INTERVAL 1 DAY", "")]
    [Arguments("range", "DATE '2024-01-01', DATE '2024-01-03', INTERVAL '-1 day'", "")]
    [Arguments("range", "NULL, DATE '2024-01-03', INTERVAL 1 DAY", "")]
    [Arguments("range", "DATE '2024-01-01', NULL, INTERVAL 1 DAY", "")]
    [Arguments("range", "DATE '2024-01-01', DATE '2024-01-03', NULL", "")]
    [Arguments("range", "DATE '9999-12-30', DATE '9999-12-31', INTERVAL 2 DAY", "9999-12-30")]
    [Arguments("range", "DATE '0001-01-02', DATE '0001-01-01', INTERVAL '-2 day'", "0001-01-02")]
    [Arguments("range", "DATE '2024-01-01', DATE '2024-01-02', INTERVAL 9223372036854775807 MICROSECOND", "2024-01-01")]
    [Arguments("range", "DATE '9999-12-01', DATE '9999-12-31', INTERVAL 1 MONTH", "9999-12-01")]
    [Arguments("range", "DATE '0001-01-02', DATE '0001-01-01', INTERVAL '-1 month'", "0001-01-02")]
    public async Task CalendarBounds(string function, string arguments, string expected)
    {
        var rows = await new Database().Current.QuerySql($"SELECT * FROM {function}({arguments}) t(i)", CancellationToken.None).ToArrayAsync();
        var dates = expected.Length == 0 ? [] : expected.Split(',');
        await Assert.That(rows.Length).IsEqualTo(dates.Length);
        for (var index = 0; index < dates.Length; index++)
        {
            await Assert.That(rows[index]["i"]).IsEqualTo(DateTime.Parse(dates[index], System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>Checks elapsed subsecond steps, expressions, column names and aggregation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TimestampProjection()
    {
        var database = new Database().Current;
        var rows = await database.QuerySql(
            "SELECT * FROM generate_series(TIMESTAMP '2024-01-01 12:00:00', TIMESTAMP '2024-01-01 12:00:01', INTERVAL 500 MILLISECOND)",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Three);
        await Assert.That(rows[1]["generate_series"]).IsEqualTo(DateTime.Parse("2024-01-01T12:00:00", System.Globalization.CultureInfo.InvariantCulture).AddMilliseconds(HalfSecond));
        var descending = await database.QuerySql(
            "SELECT * FROM range(TIMESTAMP '2024-01-01 12:00:01', TIMESTAMP '2024-01-01 12:00:00', INTERVAL '-500 milliseconds')",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(descending.Length).IsEqualTo(Two);
        await Assert.That(descending[1]["range"]).IsEqualTo(rows[1]["generate_series"]);
        var count = await database.QuerySql(
            "SELECT COUNT(*) AS n FROM range(CAST('2024-01-01' AS DATE), DATE '2024-01-04', INTERVAL 1 DAY) t(i) WHERE i > TIMESTAMP '2024-01-01'",
            CancellationToken.None).SingleAsync();
        await Assert.That(count["n"]).IsEqualTo((long)Two);
    }

    /// <summary>Checks temporal sources bind on either side of joins.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task JoinedSources()
    {
        var rows = await new Database().Current.QuerySql(
            "SELECT a.i AS i FROM range(DATE '2024-01-01', DATE '2024-01-03', INTERVAL 1 DAY) a(i) "
            + "JOIN generate_series(DATE '2024-01-02', DATE '2024-01-03', INTERVAL 1 DAY) b(j) ON a.i = b.j",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["i"]).IsEqualTo(DateTime.Parse("2024-01-02", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Stops long ranges lazily and observes cancellation during enumeration.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LimitsAndCancellation()
    {
        const string query = "SELECT * FROM range(DATE '0001-01-01', DATE '9999-12-31', INTERVAL 1 MICROSECOND)";
        var snapshot = new Database().Current;
        var rows = await snapshot.QuerySql($"{query} LIMIT 2", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        using var cancellation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var source = snapshot.QuerySql("SELECT * FROM range(DATE '2024-01-01', DATE '2024-01-02', INTERVAL 1 DAY)", cancellation.Token);
        await Assert.That(await source.CountAsync(consumer.Token)).IsEqualTo(1);
        await using var cursor = snapshot.QuerySql(query, cancellation.Token).GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects incompatible endpoints and zero or mixed direction intervals.</summary>
    /// <param name="arguments">Invalid bounds.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("DATE '2024-01-01', DATE '2024-01-02'")]
    [Arguments("DATE '2024-01-01', DATE '2024-01-02', INTERVAL 0 DAY")]
    [Arguments("DATE '2024-01-01', DATE '2024-01-02', INTERVAL '1 month -1 day'")]
    [Arguments("DATE '2024-01-01', DATE '2024-01-02', INTERVAL '-1 month 1 day'")]
    [Arguments("DATE '2024-01-01', DATE '2024-01-02', 1")]
    [Arguments("1, DATE '2024-01-02', INTERVAL 1 DAY")]
    [Arguments("DATE '2024-01-01', 1, INTERVAL 1 DAY")]
    public async Task InvalidBounds(string arguments) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT * FROM range({arguments})", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
