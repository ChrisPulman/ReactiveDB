// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks row-dependent GROUPS distances across peers and partitions.</summary>
public sealed class WindowVariableGroupsTests
{
    /// <summary>Each peer evaluates its own preceding and following distances.</summary>
    /// <returns>The test operation.</returns>
    [Test]
    public async Task BetweenUsesCurrentRowDistances()
    {
        const string frame = "GROUPS BETWEEN l PRECEDING AND r FOLLOWING";
        long[] counts = [2, 3, 3, 5, 3, 2, 2];
        long[] sums = [30, 60, 60, 150, 120, 300, 300];
        await VerifyFrame(frame, counts, sums);
    }

    /// <summary>The abbreviated frame ends at the current peer group's last row.</summary>
    /// <returns>The test operation.</returns>
    [Test]
    public async Task PrecedingUsesCurrentRowDistance()
    {
        const string frame = "GROUPS l PRECEDING";
        long[] counts = [2, 2, 3, 5, 3, 1, 2];
        long[] sums = [30, 30, 60, 150, 120, 100, 300];
        await VerifyFrame(frame, counts, sums);
    }

    /// <summary>Checks aggregate results in deterministic source identity order.</summary>
    /// <param name="frame">The SQL frame clause.</param>
    /// <param name="counts">Expected frame row counts.</param>
    /// <param name="sums">Expected frame value sums.</param>
    /// <returns>The test operation.</returns>
    private static async Task VerifyFrame(string frame, long[] counts, long[] sums)
    {
        const int maximumDistance = int.MaxValue;
        var sql = $"SELECT id, COUNT(*) OVER (PARTITION BY p ORDER BY k {frame}) AS n,"
            + $" SUM(v) OVER (PARTITION BY p ORDER BY k {frame}) AS total FROM (VALUES"
            + " (1, 1, 1, 10, 0, 0), (2, 1, 1, 20, 0, 1), (3, 1, 2, 30, 1, 0),"
            + $" (4, 1, 3, 40, {maximumDistance}, {maximumDistance}), (5, 1, 3, 50, 1, 0),"
            + $" (6, 2, 1, 100, 0, {maximumDistance}), (7, 2, 2, 200, {maximumDistance}, 0)"
            + ") t(id,p,k,v,l,r) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(counts.Length);
        for (var index = 0; index < counts.Length; index++)
        {
            await Assert.That(rows[index]["n"]).IsEqualTo(counts[index]);
            await Assert.That(Convert.ToInt64(rows[index]["total"])).IsEqualTo(sums[index]);
        }
    }
}
