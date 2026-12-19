// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies dependent series and derived inputs from specification §09.3.</summary>
public sealed class SqlLateralSeriesTests
{
    /// <summary>Uses the preceding row to open the right input, preserving duplicate left occurrences.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DependentSeries()
    {
        const int two = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT t.n, g.i FROM (VALUES (0),(2),(2)) t(n) LEFT JOIN LATERAL range(t.n) g(i) ON TRUE ORDER BY t.n,g.i",
            [[0, null], [two, 0L], [two, 0L], [two, 1L], [two, 1L]]);
        await GroupingAssertions.CheckAsync(
            "SELECT t.n,g.i FROM (VALUES (0),(2)) t(n), range(n) g(i) ORDER BY t.n,g.i",
            [[two, 0L], [two, 1L]]);
        await GroupingAssertions.CheckAsync(
            "SELECT t.n,g.i,g.p FROM (VALUES (1),(2),(NULL)) t(n) LEFT JOIN generate_series(t.n+1,t.n) WITH ORDINALITY g(i,p) ON false ORDER BY t.n NULLS LAST",
            [[1, null, null], [two, null, null], [null, null, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT t.n,g.i,g.p FROM (VALUES (2)) t(n) CROSS JOIN generate_series(t.n,1,-1) WITH ORDINALITY g(i,p) ORDER BY g.p",
            [[two, (long)two, 1L], [two, 1L, (long)two]]);
        await GroupingAssertions.CheckAsync(
            "SELECT g.i,g.ordinality FROM (VALUES (1)) t(n), range(1) WITH ORDINALITY g(i)",
            [[0L, 1L]]);
        await GroupingAssertions.CheckAsync(
            "SELECT t.n,g.i FROM (VALUES (0),(2)) t(n) LEFT JOIN LATERAL (SELECT i FROM range(t.n) s(i) WHERE i > 0) g ON TRUE ORDER BY t.n",
            [[0, null], [two, 1L]]);
    }

    /// <summary>Rejects forward references, disallowed join kinds and invalid integral bounds.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidSeries()
    {
        var db = new Database();
        await Assert.That(async () => await db.Current.QuerySql(
            "SELECT * FROM (VALUES (2)) t(n) CROSS JOIN range(later.n) g(i) CROSS JOIN (VALUES (1)) later(n)",
            CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        foreach (var sql in new[]
        {
            "SELECT * FROM (VALUES (2)) t(n) RIGHT JOIN range(t.n) g(i) ON TRUE",
            "SELECT * FROM (VALUES (0)) t(n) CROSS JOIN range(0,5,t.n) g(i)",
            "SELECT * FROM (VALUES ('2')) t(n) CROSS JOIN range(t.n) g(i)",
            "SELECT * FROM (VALUES (2)) t(n) CROSS JOIN range(t.n,2,3,4) g(i)",
        })
        {
            await Assert.That(async () => await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Accepts losslessly representable integral declarations in a dependent scan.</summary>
    /// <param name="type">Integral declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT")]
    [Arguments("UTINYINT")]
    [Arguments("SMALLINT")]
    [Arguments("USMALLINT")]
    [Arguments("INTEGER")]
    [Arguments("UINTEGER")]
    [Arguments("BIGINT")]
    [Arguments("UBIGINT")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task IntegralBounds(string type) =>
        GroupingAssertions.CheckAsync(
            $"SELECT g.i FROM (VALUES (CAST(2 AS {type}))) t(n) CROSS JOIN range(t.n) g(i) ORDER BY g.i",
            [[0L], [1L]]);

    /// <summary>Rejects an unsigned endpoint exceeding the signed series domain.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OversizedBound() =>
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT g.i FROM (VALUES (CAST('18446744073709551615' AS UBIGINT))) t(n) CROSS JOIN range(t.n) g(i)",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
