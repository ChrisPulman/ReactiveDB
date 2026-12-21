// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independent and shared aggregate filter scratch selections.</summary>
public sealed class SqlVectorizedFilterScratchTests
{
    /// <summary>Shared local filter with nested boolean and range selections.</summary>
    private const string Shared = "(a > 0 OR k < 3) AND g BETWEEN 0 AND 1";

    /// <summary>Second independent local filter.</summary>
    private const string Other = "(a BETWEEN 2 AND 3 OR k >= 5) AND g = 1";

    /// <summary>Outer selection that itself needs scratch space.</summary>
    private const string Outer = " WHERE (k BETWEEN 1 AND 5 OR a < 0) AND g BETWEEN 0 AND 1";

    /// <summary>Repeated and independent local filters alongside an unfiltered aggregate.</summary>
    private const string Query = $"SELECT COUNT(*) FILTER (WHERE {Shared}) AS matched, "
        + $"SUM(a) FILTER (WHERE {Shared}) AS total, COUNT(DISTINCT a) FILTER (WHERE {Shared}) AS distinct_count, "
        + $"COUNT(*) FILTER (WHERE {Other}) AS other_count, COUNT(*) AS all_rows FROM t";

    /// <summary>Input crosses two full scan batches and a tail.</summary>
    private const int MultiBatchRows = (SqlVectorizedScan.Capacity * 2) + 3;

    /// <summary>Expected number of selected rows and sum in the small fixture.</summary>
    private const long SelectedCount = 4;

    /// <summary>Expected distinct argument values in the small fixture.</summary>
    private const long DistinctCount = 2;

    /// <summary>Each aggregate receives its own local selection without overwriting the outer selection.</summary>
    /// <param name="rows">Input row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(SqlVectorizedScan.Capacity)]
    [Arguments(MultiBatchRows)]
    public async Task SharedAndIndependentFiltersAgreeAcrossBatches(int rows)
    {
        var database = await SqlVectorizedFixture.CreateAsync(rows);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(database, Query, SqlVectorizedFixture.LocalAggregate);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(database, Query + Outer, SqlVectorizedFixture.FilteredLocalAggregate);
    }

    /// <summary>Checks concrete results with null inputs and overlapping but different filters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OuterSelectionRemainsAvailableToEveryAggregate()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, k INTEGER, g INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1,1,0), (2,5,1), (3,2,2), (NULL,1,1), (4,8,0), (1,1,0)", CancellationToken.None);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(database, Query + Outer, SqlVectorizedFixture.FilteredLocalAggregate);
        var row = await database.Current.QuerySql(Query + Outer, CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToInt64(row["matched"])).IsEqualTo(SelectedCount);
        await Assert.That(Convert.ToInt64(row["total"])).IsEqualTo(SelectedCount);
        await Assert.That(Convert.ToInt64(row["distinct_count"])).IsEqualTo(DistinctCount);
        await Assert.That(Convert.ToInt64(row["other_count"])).IsEqualTo(1L);
        await Assert.That(Convert.ToInt64(row["all_rows"])).IsEqualTo(SelectedCount);
    }

    /// <summary>Checks that membership unknowns stay local to the filtered reduction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MembershipPreservesOuterSelection()
    {
        var db = await SqlVectorizedFixture.CreateAsync(MultiBatchRows);
        const string sql = "SELECT COUNT(*) FILTER (WHERE a NOT IN (2, NULL)) AS excluded, "
            + "SUM(b) FILTER (WHERE NOT (a NOT IN (1, 3, NULL))) AS total, "
            + "COUNT(DISTINCT s) FILTER (WHERE d NOT BETWEEN 1 AND 3) AS kinds "
            + "FROM t WHERE k IN (1, 2, 4) OR g IS NULL";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.FilteredLocalAggregate);
        await Assert.That(result).StartsWith("excluded=Int64:0;total=Decimal:");
    }
}
