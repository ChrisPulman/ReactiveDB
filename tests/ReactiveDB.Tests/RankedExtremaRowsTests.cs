// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ranked extrema in sliding ROWS windows.</summary>
public sealed class RankedExtremaRowsTests
{
    /// <summary>The number of input rows.</summary>
    private const int ExpectedRows = 8;

    /// <summary>A value in the first partition.</summary>
    private const int Three = 3;

    /// <summary>A value in the second partition.</summary>
    private const int Four = 4;

    /// <summary>A value in the second partition.</summary>
    private const int Nine = 9;

    /// <summary>Recomputes ascending and descending ranked lists within each partition and frame.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SlidingFilteredAndEmptyFrames()
    {
        const string sql = "SELECT min(v,2) OVER (PARTITION BY g ORDER BY i ROWS BETWEEN 2 PRECEDING AND CURRENT ROW) AS lo, "
            + "max(v,2) OVER (PARTITION BY g ORDER BY i ROWS BETWEEN 2 PRECEDING AND CURRENT ROW) AS hi, "
            + "min(v,2) FILTER (WHERE v > 1) OVER (PARTITION BY g ORDER BY i ROWS BETWEEN 2 PRECEDING AND CURRENT ROW) AS filtered, "
            + "max(v,2) OVER (PARTITION BY g ORDER BY i ROWS BETWEEN 1 PRECEDING AND 1 PRECEDING) AS previous "
            + "FROM (VALUES ('a',1,3),('a',2,1),('a',3,2),('a',4,NULL),('a',5,3),('b',1,9),('b',2,4),('c',1,1)) t(g,i,v) ORDER BY g,i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExpectedRows);

        const int two = 2;
        int[][] minima = [[Three], [1, Three], [1, two], [1, two], [two, Three], [Nine], [Four, Nine], [1]];
        int[][] maxima = [[Three], [Three, 1], [Three, two], [two, 1], [Three, two], [Nine], [Nine, Four], [1]];
        int[]?[] filtered = [[Three], [Three], [two, Three], [two], [two, Three], [Nine], [Four, Nine], null];
        int[]?[] previous = [null, [Three], [1], [two], null, null, [Nine], null];
        for (var index = 0; index < rows.Length; index++)
        {
            await CheckListAsync(rows[index]["lo"], minima[index]);
            await CheckListAsync(rows[index]["hi"], maxima[index]);
            await CheckListAsync(rows[index]["filtered"], filtered[index]);
            await CheckListAsync(rows[index]["previous"], previous[index]);
        }
    }

    /// <summary>Checks a ranked list in order, or a null result for an empty frame.</summary>
    /// <param name="value">Window result.</param>
    /// <param name="expected">Expected elements, or null.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckListAsync(object? value, int[]? expected)
    {
        if (expected is null)
        {
            await Assert.That(value).IsNull();
            return;
        }

        var actual = (IReadOnlyList<object>)value!;
        await Assert.That(actual.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index]);
        }
    }
}
