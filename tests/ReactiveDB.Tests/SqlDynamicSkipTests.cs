// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests row-dependent window ordinals across partitions and exclusions.</summary>
public sealed class SqlDynamicSkipTests
{
    /// <summary>Counts each row's ordinal after applying null treatment and peer exclusion.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DynamicOrdinalRespectsPartitionsNullsAndExcludedGroups()
    {
        const string sql = "SELECT id, NTH_VALUE(v, n) OVER w AS respect_value,"
            + " NTH_VALUE(v, n IGNORE NULLS) OVER w AS ignore_value,"
            + " NTH_VALUE(v, n IGNORE NULLS) OVER x AS excluded_value"
            + " FROM (VALUES (1, 1, 1, NULL, 1), (2, 1, 1, 20, 2), (3, 1, 2, 30, 1), (4, 1, 2, 30, 3),"
            + " (5, 2, 1, NULL, 2147483647), (6, 2, 1, 60, 1), (7, 2, 2, 70, 2), (8, 2, 2, 70, 3)) t(id, g, k, v, n)"
            + " WINDOW w AS (PARTITION BY g ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING),"
            + " x AS (PARTITION BY g ORDER BY k ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING EXCLUDE GROUP) ORDER BY id";
        int?[] respect = [null, 20, null, 30, null, null, 60, 70];
        int?[] ignore = [20, 30, 20, 30, null, 60, 70, 70];
        int?[] excluded = [30, 30, 20, null, null, 70, null, null];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(respect.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["respect_value"]).IsEqualTo(respect[index]);
            await Assert.That(rows[index]["ignore_value"]).IsEqualTo(ignore[index]);
            await Assert.That(rows[index]["excluded_value"]).IsEqualTo(excluded[index]);
        }
    }

    /// <summary>Counts non-null values in a moving frame after the current row is excluded.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DynamicOrdinalCountsVisibleRowsInMovingFrames()
    {
        const string sql = "SELECT id, NTH_VALUE(v, n IGNORE NULLS) OVER (PARTITION BY g ORDER BY id"
            + " ROWS BETWEEN 1 PRECEDING AND 1 FOLLOWING EXCLUDE CURRENT ROW) AS selected"
            + " FROM (VALUES (1, 1, 10, 1), (2, 1, NULL, 2), (3, 1, 30, 1),"
            + " (4, 2, 40, 1), (5, 2, NULL, 2), (6, 2, 60, 1)) t(id, g, v, n) ORDER BY id";
        int?[] expected = [null, 30, null, null, 60, null];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["selected"]).IsEqualTo(expected[index]);
        }
    }
}
