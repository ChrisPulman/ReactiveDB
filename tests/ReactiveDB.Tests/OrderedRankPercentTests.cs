// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks percent ranks with a function-specific ordering.</summary>
public sealed class OrderedRankPercentTests
{
    /// <summary>Rank for the first peer group.</summary>
    private const double FirstRank = 0D;

    /// <summary>Rank for the second peer group in a three-row frame.</summary>
    private const double HalfRank = 0.5D;

    /// <summary>Rank for the last value in a four-row frame.</summary>
    private const double LastRank = 1D;

    /// <summary>Rank for the second peer group in a five-row frame.</summary>
    private const double QuarterRank = 0.25D;

    /// <summary>Uses the current frame size and the first rank of each tied value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PercentRank_FunctionOrdering_UsesFrameAndTies()
    {
        const string sql = "SELECT PERCENT_RANK(ORDER BY v) OVER (ORDER BY id ROWS UNBOUNDED PRECEDING) AS p "
            + "FROM (VALUES (1, 20), (2, 10), (3, 20), (4, 30), (5, 20)) t(id, v) ORDER BY id";
        double[] expected = [FirstRank, FirstRank, HalfRank, LastRank, QuarterRank];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["p"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Returns zero when the frame contains only one row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PercentRank_SingletonFrame_ReturnsZero()
    {
        const string sql = "SELECT PERCENT_RANK(ORDER BY v) OVER (ORDER BY id ROWS UNBOUNDED PRECEDING) AS p "
            + "FROM (VALUES (1, 20)) t(id, v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["p"]).IsEqualTo(FirstRank);
    }
}
