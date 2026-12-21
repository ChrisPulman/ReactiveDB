// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks bounded ordering by a computed DOUBLE alias and direct secondary keys.</summary>
public sealed class SqlComputedMixedOrderTests
{
    /// <summary>Physical plan for a bounded ordering.</summary>
    private const string TopPlan = "scan, top n, computed projection";

    /// <summary>Physical plan for filtered bounded ordering.</summary>
    private const string FilteredTopPlan = "scan, filter, top n, computed projection";

    /// <summary>Compares nullable mixed-key pages across row, scalar and vector execution.</summary>
    /// <param name="clause">Filter and ordering clause.</param>
    /// <param name="operators">Expected physical plan.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ORDER BY score ASC NULLS FIRST, s DESC NULLS FIRST, k ASC NULLS LAST, id ASC", TopPlan)]
    [Arguments("ORDER BY score DESC NULLS LAST, s ASC NULLS LAST, k DESC NULLS FIRST, id DESC", TopPlan)]
    [Arguments("ORDER BY score ASC NULLS LAST, k DESC NULLS LAST, s ASC NULLS FIRST, id ASC", TopPlan)]
    [Arguments("WHERE id >= 500 ORDER BY score DESC NULLS FIRST, s DESC NULLS LAST, k ASC NULLS FIRST, id ASC", FilteredTopPlan)]
    [Arguments("WHERE id >= 500 ORDER BY score ASC NULLS LAST, k ASC NULLS FIRST, s DESC NULLS FIRST, id DESC", FilteredTopPlan)]
    public async Task ComputedPrimaryPagesMatchRowEngine(string clause, string operators)
    {
        const int rowCount = 3001;
        const int pageSize = 19;
        const int offset = 7;
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, d DOUBLE, s VARCHAR, k INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 19 = 0 THEN NULL ELSE (i % 5) * 0.5 END, "
            + "CASE WHEN i % 23 = 0 THEN NULL WHEN i % 3 = 0 THEN '' WHEN i % 3 = 1 THEN 'alpha' ELSE 'beta' END, "
            + "CASE WHEN i % 13 = 0 THEN NULL ELSE i % 7 END "
            + string.Create(System.Globalization.CultureInfo.InvariantCulture, $"FROM range({rowCount}) r(i)"),
            CancellationToken.None);
        var sql = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"SELECT id, d + 1 AS score, s, k FROM t {clause} LIMIT {pageSize} OFFSET {offset}");
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, operators);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(pageSize);
    }

    /// <summary>Checks the exact page when computed keys tie and secondary text and integer values contain nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TiedComputedKeysUseSecondaryDirections()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, d DOUBLE, s VARCHAR, k INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,1,'a',2), (2,1,NULL,1), (3,1,'b',NULL), (4,1,'b',3), "
            + "(5,1,'b',1), (6,NULL,'a',0), (7,0,'a',0), (8,1,'a',NULL)",
            CancellationToken.None);
        const string sql = "SELECT id, d + 1 AS score, s, k FROM t ORDER BY score ASC NULLS LAST, s DESC NULLS FIRST, k ASC NULLS LAST, id ASC LIMIT 4 OFFSET 1";
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, TopPlan);
        await Assert.That(await ReadAsync(database.Current, sql)).IsEqualTo("2,5,4,3");
    }
}
