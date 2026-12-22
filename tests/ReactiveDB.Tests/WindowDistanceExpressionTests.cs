// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks scalar expressions evaluated for each current row's frame distance.</summary>
public sealed class WindowDistanceExpressionTests
{
    /// <summary>Expected row identifier of 2.</summary>
    private const int Id2 = 2;

    /// <summary>Expected count of 2.</summary>
    private const long Count2 = 2L;

    /// <summary>Expected row identifier of 3.</summary>
    private const int Id3 = 3;

    /// <summary>Expected row identifier of 4.</summary>
    private const int Id4 = 4;

    /// <summary>Evaluates arithmetic, conditional, function, qualified and cast distances for each frame unit.</summary>
    /// <param name="unit">The frame distance unit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ROWS")]
    [Arguments("GROUPS")]
    [Arguments("RANGE")]
    public async Task ScalarDistances(string unit)
    {
        string[] expressions =
        [
            "(id % 3)",
            "CASE WHEN id = 3 THEN 0 ELSE 1 END",
            "COALESCE(nullable_distance, 0)",
            "t.distance",
            "CAST(distance AS INTEGER)",
        ];
        foreach (var expression in expressions)
        {
            var sql = $"SELECT id, count(*) OVER (ORDER BY id {unit} BETWEEN {expression} PRECEDING AND CURRENT ROW) AS n "
                + "FROM (VALUES (1,1,1),(2,2,2),(3,0,NULL),(4,1,1)) t(id,distance,nullable_distance) ORDER BY id";
            object?[][] expected = [[1, 1L], [Id2, Count2], [Id3, 1L], [Id4, Count2]];
            await GroupingAssertions.CheckAsync(sql, expected);
        }
    }
}
