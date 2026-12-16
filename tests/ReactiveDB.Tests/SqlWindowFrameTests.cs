// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Window boundaries, distribution functions and post-window filtering.</summary>
public sealed class SqlWindowFrameTests
{
    /// <summary>Checks peer ends and an independent unordered window on the same rows.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task ValueFunctionsUseDefaultPeerFrame()
    {
        const string sql = "SELECT *, FIRST_VALUE(v) OVER (ORDER BY k) AS head, LAST_VALUE(v) OVER (ORDER BY k) AS tail,"
            + " NTH_VALUE(v, 2) OVER (ORDER BY k) AS second_value, LAST_VALUE(v) OVER () AS final_value"
            + " FROM (VALUES (1, 'a'), (2, 'b'), (2, 'c')) t(k, v) ORDER BY v";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["second_value"]).IsNull();
        await Assert.That(rows[1]["second_value"]).IsEqualTo("b");
        await Assert.That(rows[1]["head"]).IsEqualTo("a");
        await Assert.That(rows[1]["tail"]).IsEqualTo("c");
        await Assert.That(rows[0]["final_value"]).IsEqualTo("c");
        await Assert.That(rows[0]["k"]).IsEqualTo(1);
    }

    /// <summary>Checks tied rows, singleton partitions and qualification before pagination.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task DistributionUsesAllRowsBeforeQualification()
    {
        const string sql = "SELECT v AS item, PERCENT_RANK() OVER (PARTITION BY g ORDER BY v) AS p,"
            + " CUME_DIST() OVER (PARTITION BY g ORDER BY v) AS c FROM (VALUES (1, 1), (1, 2), (1, 2), (2, 4)) t(g, v)"
            + " QUALIFY c = 1 ORDER BY item LIMIT 2 OFFSET 1";
        const double half = 0.5;
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["p"]).IsEqualTo(half);
        await Assert.That(rows[1]["p"]).IsEqualTo(0D);
        await Assert.That(rows[1]["c"]).IsEqualTo(1D);
    }

    /// <summary>Checks remainders, exact division and sparse buckets.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task TileDistributesLargerBucketsFirst()
    {
        const string sql = "SELECT NTILE(3) OVER (ORDER BY i) AS bucket, NTILE(8) OVER (ORDER BY i) AS sparse,"
            + " NTILE(1) OVER () AS single_bucket FROM range(5) t(i) ORDER BY sparse";
        long[] expected = [1, 1, 2, 2, 3];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["bucket"]).IsEqualTo(expected[index]);
            await Assert.That(rows[index]["sparse"]).IsEqualTo(index + 1L);
            await Assert.That(rows[index]["single_bucket"]).IsEqualTo(1L);
        }
    }

    /// <summary>Rejects invalid calls before reading the source.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("SELECT i FROM range(1) t(i) QUALIFY i > 0")]
    [Arguments("SELECT ROW_NUMBER() OVER () FROM range(1) t(i) GROUP BY i")]
    [Arguments("SELECT ROW_NUMBER() OVER (i) FROM range(1) t(i)")]
    [Arguments("SELECT ROW_NUMBER() OVER () AS i, i FROM range(1) t(i)")]
    [Arguments("SELECT ROW_NUMBER() OVER () FROM range(1) t(i) ORDER BY missing")]
    [Arguments("SELECT FIRST_VALUE(i, i) OVER () FROM range(1) t(i)")]
    [Arguments("SELECT LAST_VALUE(i, i) OVER () FROM range(1) t(i)")]
    [Arguments("SELECT LAG() OVER () FROM range(1) t(i)")]
    [Arguments("SELECT RANK(i) OVER () FROM range(1) t(i)")]
    [Arguments("SELECT NTILE(0) OVER () FROM range(1) t(i)")]
    [Arguments("SELECT NTILE(1, 2) OVER () FROM range(1) t(i)")]
    [Arguments("SELECT LEAD(i, 1, 2, 3) OVER () FROM range(1) t(i)")]
    [Arguments("SELECT NTH_VALUE(i) OVER () FROM range(1) t(i)")]
    [Arguments("SELECT NTH_VALUE(i, 'bad') OVER () FROM range(1) t(i)")]
    public async Task RejectsInvalidWindow(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
