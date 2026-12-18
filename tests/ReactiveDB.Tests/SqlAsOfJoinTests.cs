// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nearest-match semantics for SQL ASOF joins.</summary>
public sealed class SqlAsOfJoinTests
{
    /// <summary>Matched time.</summary>
    private const string RightTick = "right_tick";

    /// <summary>Second tick.</summary>
    private const int Two = 2;

    /// <summary>Third tick.</summary>
    private const int Three = 3;

    /// <summary>Fourth tick.</summary>
    private const int Four = 4;

    /// <summary>Fifth tick.</summary>
    private const int Five = 5;

    /// <summary>Ascending right rows with two ties at each time.</summary>
    private const string Sorted = "(3, 'x'), (3, 'y'), (7, 'p'), (7, 'q')";

    /// <summary>Descending right rows with reversed tie labels.</summary>
    private const string Descending = "(7, 'q'), (7, 'p'), (3, 'y'), (3, 'x')";

    /// <summary>Unsorted right rows that require a stable sort.</summary>
    private const string Interleaved = "(7, 'q'), (3, 'y'), (7, 'p'), (3, 'x')";

    /// <summary>Finds the nearest eligible right row for each inequality on unsorted inputs.</summary>
    /// <param name="condition">Join inequality.</param>
    /// <param name="first">Match for tick three.</param>
    /// <param name="second">Match for tick four.</param>
    /// <param name="third">Match for tick five.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("a.tick >= b.tick", 3, 3, 5)]
    [Arguments("a.tick > b.tick", 1, 3, 3)]
    [Arguments("a.tick <= b.tick", 3, 5, 5)]
    [Arguments("a.tick < b.tick", 5, 5, 7)]
    [Arguments("b.tick <= a.tick", 3, 3, 5)]
    [Arguments("b.tick < a.tick", 1, 3, 3)]
    [Arguments("b.tick >= a.tick", 3, 5, 5)]
    [Arguments("b.tick > a.tick", 5, 5, 7)]
    public async Task InequalitiesSelectNearestRightRow(string condition, int first, int second, int third)
    {
        var sql = $"""
            SELECT a.tick AS left_tick, b.tick AS right_tick FROM (VALUES (5), (3), (4)) a(tick)
            ASOF JOIN (VALUES (5), (1), (7), (3)) b(tick) ON {condition} ORDER BY left_tick
            """;
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        int[] leftTicks = [3, 4, 5];
        int[] expected = [first, second, third];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["left_tick"]).IsEqualTo(leftTicks[index]);
            await Assert.That(rows[index][RightTick]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Preserves left rows with no eligible right row.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task LeftJoinPreservesUnmatchedRows()
    {
        const string sql = "SELECT a.tick AS left_tick, b.tick AS right_tick FROM (VALUES (8), (0), (4)) a(tick)"
            + " ASOF LEFT JOIN (VALUES (5), (1), (3)) b(tick) ON a.tick >= b.tick ORDER BY left_tick";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        int?[] expected = [null, 3, 5];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index][RightTick]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Restricts the nearest candidate to the equality partition.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task EqualityPartitionsNearestMatches()
    {
        const string sql = "SELECT a.symbol, b.tick AS right_tick FROM (VALUES ('B', 6), ('A', 6)) a(symbol,tick)"
            + " ASOF JOIN (VALUES ('B', 2), ('A', 5), ('B', 4), ('A', 1)) b(symbol,tick)"
            + " ON a.symbol = b.symbol AND a.tick >= b.tick ORDER BY a.symbol";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int count = 2;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0][RightTick]).IsEqualTo(Five);
        await Assert.That(rows[1][RightTick]).IsEqualTo(Four);
    }

    /// <summary>Uses equality on preceding USING columns and the final column for the time inequality.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task UsingPartitionsAndMatchesEarlierTicks()
    {
        const string sql = "SELECT a.symbol, b.tick AS right_tick FROM (VALUES ('B', 6), ('A', 4)) a(symbol,tick)"
            + " ASOF JOIN (VALUES ('A', 5), ('B', 3), ('A', 2), ('B', 7)) b(symbol,tick)"
            + " USING (symbol, tick) ORDER BY a.symbol";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int count = 2;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0][RightTick]).IsEqualTo(Two);
        await Assert.That(rows[1][RightTick]).IsEqualTo(Three);
    }

    /// <summary>Matches null partition keys only when equality is null-safe.</summary>
    /// <param name="comparison">Partition predicate.</param>
    /// <param name="first">Expected match in the null partition.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("a.symbol IS NOT DISTINCT FROM b.symbol", 4)]
    [Arguments("a.symbol = b.symbol", null)]
    public async Task NullPartitionsRespectEqualitySemantics(string comparison, int? first)
    {
        var sql = "SELECT a.id, b.tick AS right_tick FROM (VALUES (2, 'A', 6), (1, NULL, 6)) a(id,symbol,tick)"
            + " ASOF LEFT JOIN (VALUES ('A', 3), (NULL, 2), (NULL, 4), ('A', 5)) b(symbol,tick)"
            + $" ON {comparison} AND a.tick >= b.tick ORDER BY a.id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int count = 2;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0][RightTick]).IsEqualTo(first);
        await Assert.That(rows[1][RightTick]).IsEqualTo(Five);
    }

    /// <summary>Equal right times resolve to the first eligible row in right encounter order, in both directions and on both index paths.</summary>
    /// <param name="right">Right rows in encounter order.</param>
    /// <param name="condition">Join inequality.</param>
    /// <param name="first">Label matched by tick three.</param>
    /// <param name="second">Label matched by tick five.</param>
    /// <param name="third">Label matched by tick seven.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments(Sorted, "a.tick >= b.tick", "x", "x", "p")]
    [Arguments(Sorted, "a.tick > b.tick", null, "x", "x")]
    [Arguments(Sorted, "a.tick <= b.tick", "x", "p", "p")]
    [Arguments(Sorted, "a.tick < b.tick", "p", "p", null)]
    [Arguments(Descending, "b.tick <= a.tick", "y", "y", "q")]
    [Arguments(Descending, "b.tick >= a.tick", "y", "q", "q")]
    [Arguments(Interleaved, "a.tick >= b.tick", "y", "y", "q")]
    [Arguments(Interleaved, "a.tick < b.tick", "q", "q", null)]
    public async Task EqualTimesSelectFirstEncounteredRightRow(string right, string condition, string? first, string? second, string? third)
    {
        var sql = $"SELECT a.tick, b.v FROM (VALUES (7), (3), (5)) a(tick) ASOF LEFT JOIN (VALUES {right}) b(tick,v) ON {condition} ORDER BY a.tick";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        string?[] expected = [first, second, third];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["v"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>An ordered derived table makes ties over an unordered table deterministic within each partition and through USING.</summary>
    /// <param name="direction">Tie breaker direction.</param>
    /// <param name="join">Join condition.</param>
    /// <param name="expected">Label for each symbol.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("ASC", "ON a.symbol = b.symbol AND a.tick >= b.tick", "a1,b1")]
    [Arguments("DESC", "ON a.symbol = b.symbol AND a.tick >= b.tick", "a2,b2")]
    [Arguments("DESC", "USING (symbol, tick)", "a2,b2")]
    public async Task OrderedRightInputBreaksTies(string direction, string join, string expected)
    {
        var database = new Database();
        const string insert = "INSERT INTO quotes VALUES ('B', 2, 'b2'), ('A', 2, 'a1'), ('B', 2, 'b1'), ('A', 2, 'a2'), ('A', 9, 'late')";
        _ = await database.ExecuteSqlAsync("CREATE TABLE quotes (symbol VARCHAR, tick INTEGER, v VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(insert, CancellationToken.None);
        const string probe = "SELECT a.symbol, b.v FROM (VALUES ('B', 4), ('A', 4)) a(symbol,tick) ASOF JOIN";
        var sql = $"{probe} (SELECT symbol, tick, v FROM quotes ORDER BY v {direction}) b {join} ORDER BY a.symbol";
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var labels = expected.Split(',');
        await Assert.That(rows.Length).IsEqualTo(labels.Length);
        for (var index = 0; index < labels.Length; index++)
        {
            await Assert.That(rows[index]["v"]).IsEqualTo(labels[index]);
        }
    }
}
