// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks wide sums across aggregate paths.</summary>
public sealed class WideSumsTests
{
    /// <summary>Expected fractional average.</summary>
    private const double OneAndHalf = 1.5;

    /// <summary>Expected fractional average.</summary>
    private const double TwoAndHalf = 2.5;

    /// <summary>Expected three.</summary>
    private static readonly Int128 Three = 3;

    /// <summary>Expected four.</summary>
    private static readonly Int128 Four = 4;

    /// <summary>Expected five.</summary>
    private static readonly Int128 Five = 5;

    /// <summary>Checks grouped and list totals and nonintegral averages.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Totals()
    {
        const string sql = "SELECT SUM(v), AVG(v) FROM (SELECT CASE WHEN i=0 THEN CAST('100000000000000000000000000000000000000' AS HUGEINT) "
            + "WHEN i=1 THEN 1::HUGEINT ELSE NULL END AS v FROM range(3) r(i)) t";
        var total = Int128.Parse("100000000000000000000000000000000000001");
        await GroupingAssertions.CheckAsync(sql, [[total, (double)total / (1 + 1)]]);
        await GroupingAssertions.CheckAsync(
            "SELECT list_sum([1::HUGEINT,2::HUGEINT]), list_avg([1::HUGEINT,2::HUGEINT])",
            [[Three, OneAndHalf]]);
    }

    /// <summary>Checks sliding removal and excluded frame merging.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Windows()
    {
        const string sql = "SELECT SUM(i::HUGEINT) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW), "
            + "AVG(i::HUGEINT) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW), "
            + "SUM(i::HUGEINT) OVER (ORDER BY i ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING EXCLUDE CURRENT ROW) "
            + "FROM range(1,4) r(i)";
        await GroupingAssertions.CheckAsync(sql, [[(Int128)1, 1D, Five], [Three, OneAndHalf, Four], [Five, TwoAndHalf, Three]]);
    }

    /// <summary>Rejects overflowing totals.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Overflow()
    {
        var inputs = new[] { Int128.MaxValue, (Int128)1 };
        var columns = new Dictionary<string, Func<Int128, object?>> { ["v"] = static value => value };
        await Assert.That(async () => await inputs.ToAsyncEnumerable().QuerySql("SELECT SUM(v) AS s FROM inputs", columns).SingleAsync()).Throws<OverflowException>();
    }

    /// <summary>Checks mixed numeric accumulator storage.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Mixed()
    {
        object[] inputs = [(Int128)1, 0.5M, 1];
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static value => value };
        var row = await inputs.ToAsyncEnumerable().QuerySql("SELECT SUM(v) AS s, AVG(v) AS a FROM inputs", columns).SingleAsync();
        const decimal total = 2.5M;
        await Assert.That(row["s"]).IsEqualTo(total);
        var windows = await inputs.ToAsyncEnumerable().QuerySql(
            "SELECT SUM(v) OVER (ROWS BETWEEN CURRENT ROW AND CURRENT ROW) AS s FROM inputs",
            columns).ToArrayAsync();
        await Assert.That(windows[0]["s"]).IsEqualTo((Int128)1);
        const decimal half = 0.5M;
        await Assert.That(windows[1]["s"]).IsEqualTo(half);
    }
}
