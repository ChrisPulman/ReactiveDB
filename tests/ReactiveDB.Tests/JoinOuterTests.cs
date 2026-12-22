// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks outer bare names inside correlated join predicates.</summary>
public sealed class JoinOuterTests
{
    /// <summary>Captures outer values and preserves left-join padding.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BareNames()
    {
        const long two = 2;
        const string sql = "SELECT cutoff, (SELECT COUNT(*) FROM range(1) l(a) JOIN range(3) r(b) ON b < cutoff) AS n "
            + "FROM range(3) t(cutoff) ORDER BY cutoff";
        await GroupingAssertions.CheckAsync(sql, [[0L, 0L], [1L, 1L], [two, two]]);
        await GroupingAssertions.CheckAsync("SELECT (SELECT COUNT(*) FROM range(1) l(a) JOIN range(3) r(b) ON b=cutoff) FROM range(2) t(cutoff)", [[1L], [1L]]);
        const string qualified = "SELECT (SELECT COUNT(*) FROM range(1) l(a) JOIN range(3) r(b) ON t.cutoff=r.b) FROM range(2) t(cutoff)";
        await GroupingAssertions.CheckAsync(qualified, [[1L], [1L]]);
        const string left = "SELECT cutoff, (SELECT COUNT(*) FROM range(1) l(a) LEFT JOIN range(3) r(b) ON b < cutoff) AS n "
            + "FROM range(3) t(cutoff) ORDER BY cutoff";
        await GroupingAssertions.CheckAsync(left, [[0L, 1L], [1L, 1L], [two, two]]);
    }

    /// <summary>Offsets either side of the nearest match using an enclosing row.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Nearest()
    {
        const long two = 2;
        const string sql = "SELECT (SELECT b FROM range(1) l(a) ASOF JOIN range(3) r(b) ON a + cutoff >= b) AS x, "
            + "(SELECT b FROM range(1) l(a) ASOF JOIN range(3) r(b) ON a >= b - t.cutoff) AS y FROM range(3) t(cutoff)";
        await GroupingAssertions.CheckAsync(sql, [[0L, 0L], [1L, 1L], [two, two]]);
    }

    /// <summary>Resolves local names before outer scope and rejects missing names.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Shadowing()
    {
        const string sql = "SELECT (SELECT COUNT(*) FROM range(1) l(cutoff) JOIN range(1) r(b) ON b = cutoff) AS n FROM range(2) t(cutoff)";
        await GroupingAssertions.CheckAsync(sql, [[1L], [1L]]);
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT (SELECT COUNT(*) FROM range(1) l(a) LEFT JOIN range(1) r(b) ON l.missing=b) FROM range(1) t(cutoff)",
            CancellationToken.None).SingleAsync()).Throws<ArgumentException>();
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT (SELECT COUNT(*) FROM range(1) l(a) JOIN range(1) r(b) ON b < missing) FROM range(1) t(cutoff)",
            CancellationToken.None).SingleAsync()).Throws<ArgumentException>();
    }
}
