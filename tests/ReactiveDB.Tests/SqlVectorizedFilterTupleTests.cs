// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks local aggregate filters retain mixed nullable tuple groups and their encounter order.</summary>
public sealed class SqlVectorizedFilterTupleTests
{
    /// <summary>Checks independent filters retain groups even when no rows match an aggregate.</summary>
    /// <param name="outerFilter">Optional scan predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NullableCompositeGroups(bool outerFilter)
    {
        const int rows = 4099;
        var database = await SqlVectorizedFixture.CreateAsync(rows);
        _ = await database.ExecuteSqlAsync("UPDATE t SET s = CASE WHEN a IS NULL THEN NULL WHEN k < 4 THEN 'early' ELSE 'late' END", CancellationToken.None);
        var where = outerFilter ? " WHERE b > 0 OR b IS NULL" : string.Empty;
        var operators = outerFilter ? SqlVectorizedFixture.FilteredLocalGrouped : SqlVectorizedFixture.LocalGrouped;
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT k, g, s, COUNT(*) FILTER (WHERE a > 0) AS positive_rows, "
            + "COUNT(a) FILTER (WHERE g = 99) AS absent_count, SUM(a) FILTER (WHERE g = 99) AS absent_sum, "
            + "SUM(a) FILTER (WHERE d > 0.5) AS total, MIN(b) FILTER (WHERE a < 0) AS low "
            + $"FROM t{where} GROUP BY k, g, s",
            operators);
    }

    /// <summary>Checks first encountered tuple order survives scan pages and output pagination.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FirstSeenOrderAcrossPages()
    {
        const int rows = 4099;
        var database = await SqlVectorizedFixture.CreateAsync(rows);
        _ = await database.ExecuteSqlAsync("UPDATE t SET s = CASE WHEN a IS NULL THEN NULL ELSE 'key' END", CancellationToken.None);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT s, k, g, COUNT(*) FILTER (WHERE g = 1) AS matching, SUM(a) FILTER (WHERE g = 1) AS total "
            + "FROM t GROUP BY s, k, g LIMIT 19 OFFSET 5",
            SqlVectorizedFixture.LocalGrouped);
    }
}
