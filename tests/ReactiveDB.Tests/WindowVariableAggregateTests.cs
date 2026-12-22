// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks aggregate state when row-specific frame bounds shrink and expand.</summary>
public sealed class WindowVariableAggregateTests
{
    /// <summary>Revisiting rows restores filtered, distinct, and ordered aggregate contributions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VariableBoundsRestoreDuplicatesNullsAndFilteredValues()
    {
        const string sql = "SELECT k, SUM(v) FILTER (WHERE keep = 1) OVER w AS total,"
            + " COUNT(DISTINCT v) OVER w AS distinct_count,"
            + " string_agg(label, ',' ORDER BY k DESC) FILTER (WHERE keep = 1) OVER w AS labels"
            + " FROM (VALUES (1, 2, 'a', 1, 0, 2), (2, 2, 'b', 0, 0, 0),"
            + " (3, NULL, NULL, 1, 2, 2), (4, 3, 'd', 1, 0, 0),"
            + " (5, 2, 'e', 1, 4, 1), (6, 4, 'f', 1, 5, 0)) t(k,v,label,keep,before_count,after_count)"
            + " WINDOW w AS (ORDER BY k ROWS BETWEEN before_count PRECEDING AND after_count FOLLOWING) ORDER BY k";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        decimal?[] totals = [2M, null, 7M, 3M, 11M, 11M];
        long[] distinctCounts = [1L, 1L, 2L, 1L, 3L, 3L];
        string?[] labels = ["a", null, "e,d,a", "d", "f,e,d,a", "f,e,d,a"];
        await Assert.That(rows.Length).IsEqualTo(totals.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["total"]).IsEqualTo(totals[index]);
            await Assert.That(rows[index]["distinct_count"]).IsEqualTo(distinctCounts[index]);
            await Assert.That(rows[index]["labels"]).IsEqualTo(labels[index]);
        }
    }
}
