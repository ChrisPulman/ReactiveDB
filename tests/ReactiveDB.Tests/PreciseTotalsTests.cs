// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compensated numeric totals.</summary>
public sealed class PreciseTotalsTests
{
    /// <summary>Expected two.</summary>
    private const double Two = 2;

    /// <summary>Expected half.</summary>
    private const double Half = 0.5;

    /// <summary>Expected three.</summary>
    private const double Three = 3;

    /// <summary>Expected six.</summary>
    private const double Six = 6;

    /// <summary>Checks aliases, averages and geometric means.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Totals()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT fsum(i), sumkahan(i), favg(i), geomean(i), geometric_mean(i) FROM range(1,2) r(i)",
            [[1D, 1D, 1D, 1D, 1D]]);
        await GroupingAssertions.CheckAsync(
            "SELECT list_fsum([1,2,3]), list_sumkahan([1,2,3]), list_favg([1,2,3]), list_geomean([1]), list_geometric_mean([1])",
            [[Six, Six, Two, 1D, 1D]]);
        await GroupingAssertions.CheckAsync(
            "SELECT fsum(i::HUGEINT), favg(i::HUGEINT) FROM range(1,2) r(i)",
            [[1D, 1D]]);
        await GroupingAssertions.CheckAsync(
            "SELECT list_fsum([1e16,1e0,1e0,-1e16]), list_favg([1e16,1e0,1e0,-1e16])",
            [[Two, Half]]);
        await GroupingAssertions.CheckAsync(
            "SELECT fsum(NULL), favg(NULL), geometric_mean(NULL)",
            [[null, null, null]]);
    }

    /// <summary>Floating overflow must not poison the correction for subsequent finite inputs.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Overflow()
    {
        const string sql = "SELECT list_fsum([1e308,1e308,1e0]), list_favg([-1e308,-1e308,1e0])";
        await GroupingAssertions.CheckAsync(sql, [[double.PositiveInfinity, double.NegativeInfinity]]);
        await GroupingAssertions.CheckAsync("SELECT geometric_mean(v) FROM (VALUES (1),(NULL),(4)) t(v)", [[Two]]);
    }

    /// <summary>Local ordering controls cancellation and the position of zero relative to overflow.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Ordered()
    {
        const string ordered = "SELECT fsum(v ORDER BY k), fsum(v ORDER BY p), favg(v ORDER BY p) "
            + "FROM (VALUES (1e16,1,1),(1e0,2,3),(-1e16,3,2)) t(v,k,p)";
        await GroupingAssertions.CheckAsync(ordered, [[0D, 1D, 1D / Three]]);
        const string product = "SELECT product(v ORDER BY k DESC) FROM (VALUES (1e308,1),(1e308,2),(0e0,3)) t(v,k)";
        await GroupingAssertions.CheckAsync(product, [[0D]]);
        await GroupingAssertions.CheckAsync("SELECT fsum(i ORDER BY i DESC), product(i ORDER BY i DESC) FROM range(1,4) r(i)", [[Six, Six]]);
    }

    /// <summary>Checks bounded and excluded window frames.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Windows() =>
        GroupingAssertions.CheckAsync(
            "SELECT fsum(i) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW), "
            + "favg(i) OVER (ORDER BY i ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING EXCLUDE CURRENT ROW) "
            + "FROM range(1,3) r(i)",
            [[1D, Two], [Three, 1D]]);

    /// <summary>Rejects nonpositive geometric input.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid() =>
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT geometric_mean(0)",
            CancellationToken.None).SingleAsync()).Throws<ArgumentOutOfRangeException>();
}
