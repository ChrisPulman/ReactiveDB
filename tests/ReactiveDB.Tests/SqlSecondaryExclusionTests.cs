// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests secondary ordering with dynamic offsets and frame exclusions.</summary>
public sealed class SqlSecondaryExclusionTests
{
    /// <summary>Result column alias.</summary>
    private const string ResultColumn = "result";

    /// <summary>Uses the current row offset after partition peers have been excluded.</summary>
    /// <param name="exclusion">The frame exclusion clause.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("TIES")]
    [Arguments("GROUP")]
    [Arguments("CURRENT ROW")]
    public async Task DynamicOffsetsRespectExclusionAndPartitions(string exclusion)
    {
        const int expectedRowCount = 6;
        const int low = 10;
        const int middle = 20;
        const int otherLow = 100;
        const int otherMiddle = 200;
        const int high = 30;
        const int otherHigh = 300;
        var sql = "SELECT id, NTH_VALUE(v, n ORDER BY k) OVER (PARTITION BY p ORDER BY peer"
            + " ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING EXCLUDE " + exclusion + ") AS result"
            + " FROM (VALUES (1, 1, 1, 30, 3, 1), (2, 1, 1, 10, 1, 2), (3, 1, 2, 20, 2, 1),"
            + " (4, 2, 1, 300, 3, 1), (5, 2, 1, 100, 1, 2), (6, 2, 2, 200, 2, 1)) t(id, p, peer, v, k, n) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedRowCount);
        int?[] expected = exclusion switch
        {
            "TIES" => [middle, middle, low, otherMiddle, otherMiddle, otherLow],
            "GROUP" => [middle, null, low, otherMiddle, null, otherLow],
            _ => [low, high, low, otherLow, otherHigh, otherLow],
        };
        for (var index = 0; index < rows.Length; index++)
        {
            if (expected[index] is { } value)
            {
                await Assert.That(rows[index][ResultColumn]).IsEqualTo(value);
            }
            else
            {
                await Assert.That(rows[index][ResultColumn]).IsNull();
            }
        }
    }

    /// <summary>Returns null when exclusion removes the entire physical frame.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SecondaryOrderingPreservesEmptyExcludedFrames()
    {
        const int expectedRowCount = 2;
        const string sql = "SELECT NTH_VALUE(v, n ORDER BY k) OVER (ORDER BY id ROWS BETWEEN CURRENT ROW AND CURRENT ROW EXCLUDE CURRENT ROW) AS result"
            + " FROM (VALUES (1, 30, 3, 1), (2, 10, 1, 2)) t(id, v, k, n)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedRowCount);
        foreach (var row in rows)
        {
            await Assert.That(row[ResultColumn]).IsNull();
        }
    }
}
