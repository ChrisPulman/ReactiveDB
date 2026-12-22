// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks fractional numeric RANGE distances and exact decimal boundaries.</summary>
public sealed class WindowFractionalRangeTests
{
    /// <summary>Expected count of 2.</summary>
    private const long Count2 = 2L;

    /// <summary>Expected count of 3.</summary>
    private const long Count3 = 3L;

    /// <summary>Expected count of 4.</summary>
    private const long Count4 = 4L;

    /// <summary>Fractional literal distances include exact boundaries in both directions.</summary>
    /// <param name="direction">Window ordering direction.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ASC")]
    [Arguments("DESC")]
    public async Task LiteralDecimalBoundary(string direction)
    {
        var sql = $"SELECT COUNT(*) OVER (ORDER BY k {direction} RANGE 0.50 PRECEDING) AS n"
            + " FROM (VALUES (1, CAST(1.00 AS DECIMAL(10,2))), (2, CAST(1.49 AS DECIMAL(10,2))),"
            + " (3, CAST(1.50 AS DECIMAL(10,2))), (4, CAST(1.51 AS DECIMAL(10,2))),"
            + " (5, CAST(2.00 AS DECIMAL(10,2)))) t(id,k) ORDER BY id";
        object?[][] ascending = [[1L], [Count2], [Count3], [Count3], [Count3]];
        object?[][] descending = [[Count3], [Count3], [Count3], [Count2], [1L]];
        var expected = direction == "ASC" ? ascending : descending;
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Row-dependent fractional decimal and double distances retain their fractional part.</summary>
    /// <param name="type">Distance column declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DECIMAL(10,2)")]
    [Arguments("DOUBLE")]
    public async Task DynamicFractionalDistance(string type)
    {
        var sql = "SELECT COUNT(*) OVER (ORDER BY k RANGE BETWEEN distance PRECEDING AND 0.25 FOLLOWING) AS n"
            + $" FROM (VALUES (1, 1.00, CAST(0.50 AS {type})), (2, 1.49, CAST(0.25 AS {type})),"
            + $" (3, 1.50, CAST(0.50 AS {type})), (4, 1.51, CAST(0.01 AS {type})),"
            + $" (5, 2.00, CAST(0.50 AS {type}))) t(id,k,distance) ORDER BY id";
        object?[][] expected = [[1L], [Count3], [Count4], [Count2], [Count3]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }
}
