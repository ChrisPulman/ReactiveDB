// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks extreme floating point reductions across row and batch execution.</summary>
public sealed class VectorMetricReductionTests
{
    /// <summary>Global filtered aggregates retain extreme and tiny values as DOUBLE.</summary>
    /// <param name="group">Input group.</param>
    /// <param name="sum">Expected sum.</param>
    /// <param name="average">Expected average.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, 2e300, 1e300)]
    [Arguments(2, 2e-300, 1e-300)]
    [Arguments(3, 9D, 3D)]
    public async Task FilteredGlobal(int group, double sum, double average)
    {
        var db = await Fixture();
        var sql = $"SELECT SUM(d) AS s, AVG(d) AS a FROM t WHERE k = {group} AND selected = 1";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
        var row = await db.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That((double)row["s"]!).IsEqualTo(sum);
        await Assert.That((double)row["a"]!).IsEqualTo(average);
    }

    /// <summary>Grouped and aggregate-local filtering agree across all execution paths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupedAndLocalFilter()
    {
        var db = await Fixture();
        const string grouped = "SELECT k, SUM(d) AS s, AVG(d) AS a FROM t WHERE selected = 1 GROUP BY k";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, grouped, SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(result.StartsWith('!')).IsFalse();
        const string local = "SELECT SUM(d) FILTER (WHERE selected = 1) AS s, AVG(d) FILTER (WHERE selected = 1) AS a FROM t WHERE k = 1";
        var localResult = await SqlVectorizedFixture.AssertEquivalentAsync(db, local, SqlVectorizedFixture.FilteredLocalAggregate);
        await Assert.That(localResult.StartsWith('!')).IsFalse();
        var row = await db.Current.QuerySql(local, CancellationToken.None).SingleAsync();
        const double expectedSum = 2e300;
        const double expectedAverage = 1e300;
        await Assert.That((double)row["s"]!).IsEqualTo(expectedSum);
        await Assert.That((double)row["a"]!).IsEqualTo(expectedAverage);
    }

    /// <summary>Creates huge, tiny, mixed-sign and excluded values.</summary>
    /// <returns>Database with integer grouping and DOUBLE inputs.</returns>
    private static async Task<Database> Fixture()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t(k INTEGER, d DOUBLE, selected INTEGER)", CancellationToken.None);
        const string insert = "INSERT INTO t VALUES (1,1e300,1),(1,1e300,1),(1,1e300,0),"
            + "(2,1e-300,1),(2,1e-300,1),(3,1e300,1),(3,-1e300,1),(3,9,1),(3,NULL,1)";
        _ = await db.ExecuteSqlAsync(insert, CancellationToken.None);
        return db;
    }
}
