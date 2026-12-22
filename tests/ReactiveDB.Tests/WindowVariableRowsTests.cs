// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests row-dependent physical window frame boundaries.</summary>
public sealed class WindowVariableRowsTests
{
    /// <summary>Both frame edges can move backwards or forwards independently within each partition.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task VariableBetweenBoundsFollowCurrentRow()
    {
        const string frame = " OVER (PARTITION BY g ORDER BY k ROWS BETWEEN back_count PRECEDING AND forward_count FOLLOWING)";
        const string sql = "SELECT g, k, COUNT(*)" + frame + " AS n, SUM(v)" + frame + " AS total, MIN(v)" + frame + " AS low, MAX(v)" + frame
            + " AS high FROM (VALUES ('a', 4, 50, 0, 0), ('b', 3, 9, 0, 0), ('a', 1, 10, 4, 2),"
            + " ('b', 1, 7, 4, 0), ('a', 5, 30, 3, 9), ('a', 2, 40, 0, 0), ('b', 2, 2, 1, 9),"
            + " ('a', 3, 20, 2, 2)) t(g, k, v, back_count, forward_count) ORDER BY g, k";
        string[] groups = ["a", "a", "a", "a", "a", "b", "b", "b"];
        int[] keys = [1, 2, 3, 4, 5, 1, 2, 3];
        long[] counts = [3, 1, 5, 1, 4, 1, 3, 1];
        decimal[] totals = [70, 40, 150, 50, 140, 7, 18, 9];
        int[] minima = [10, 40, 10, 50, 20, 7, 2, 9];
        int[] maxima = [40, 40, 50, 50, 50, 7, 9, 9];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(groups.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["g"]).IsEqualTo(groups[index]);
            await Assert.That(rows[index]["k"]).IsEqualTo(keys[index]);
            await Assert.That(rows[index]["n"]).IsEqualTo(counts[index]);
            await Assert.That(rows[index]["total"]).IsEqualTo(totals[index]);
            await Assert.That(rows[index]["low"]).IsEqualTo(minima[index]);
            await Assert.That(rows[index]["high"]).IsEqualTo(maxima[index]);
        }
    }

    /// <summary>The short form ends at the current row and clips its variable start at each partition boundary.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task VariablePrecedingShortFormEndsAtCurrentRow()
    {
        const string frame = " OVER (PARTITION BY g ORDER BY k ROWS back_count PRECEDING)";
        const string sql = "SELECT g, k, COUNT(*)" + frame + " AS n, SUM(v)" + frame + " AS total, MIN(v)" + frame + " AS low, MAX(v)" + frame
            + " AS high FROM (VALUES ('a', 4, 50, 0), ('b', 3, 9, 0), ('a', 1, 10, 4),"
            + " ('b', 1, 7, 4), ('a', 5, 30, 3), ('a', 2, 40, 0), ('b', 2, 2, 1),"
            + " ('a', 3, 20, 2)) t(g, k, v, back_count) ORDER BY g, k";
        string[] groups = ["a", "a", "a", "a", "a", "b", "b", "b"];
        int[] keys = [1, 2, 3, 4, 5, 1, 2, 3];
        long[] counts = [1, 1, 3, 1, 4, 1, 2, 1];
        decimal[] totals = [10, 40, 70, 50, 140, 7, 9, 9];
        int[] minima = [10, 40, 10, 50, 20, 7, 2, 9];
        int[] maxima = [10, 40, 40, 50, 50, 7, 7, 9];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(groups.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["g"]).IsEqualTo(groups[index]);
            await Assert.That(rows[index]["k"]).IsEqualTo(keys[index]);
            await Assert.That(rows[index]["n"]).IsEqualTo(counts[index]);
            await Assert.That(rows[index]["total"]).IsEqualTo(totals[index]);
            await Assert.That(rows[index]["low"]).IsEqualTo(minima[index]);
            await Assert.That(rows[index]["high"]).IsEqualTo(maxima[index]);
        }
    }
}
