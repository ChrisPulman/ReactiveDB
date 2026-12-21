// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks local aggregate filters through HAVING, projection and pagination.</summary>
public sealed class SqlVectorizedFilterHavingTests
{
    /// <summary>Filtered reductions in HAVING and the select list agree across execution paths.</summary>
    /// <param name="sql">Grouped query.</param>
    /// <param name="operators">Expected vectorized plan.</param>
    /// <param name="expected">Expected ordered rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(
        "SELECT k, SUM(v) FILTER (WHERE keep = 1) AS total FROM t GROUP BY k HAVING SUM(v) FILTER (WHERE keep = 1) >= 4 ORDER BY total DESC, k LIMIT 2 OFFSET 1",
        SqlVectorizedFixture.LocalGrouped,
        "k=Int32:4;total=Decimal:8;\nk=Int32:1;total=Decimal:4;\n")]
    [Arguments(
        "SELECT k, COUNT(v) FILTER (WHERE keep = 1) AS n FROM t WHERE v < 9 GROUP BY k HAVING COUNT(v) FILTER (WHERE keep = 1) > 1 ORDER BY n DESC, k LIMIT 2 OFFSET 1",
        SqlVectorizedFixture.FilteredLocalGrouped,
        "k=Int32:4;n=Int64:3;\nk=Int32:1;n=Int64:2;\n")]
    [Arguments(
        "SELECT k, SUM(v) FILTER (WHERE keep = 1) + 1 AS score FROM t GROUP BY k HAVING SUM(v) FILTER (WHERE keep = 1) > 3 ORDER BY score DESC, k",
        SqlVectorizedFixture.LocalGrouped,
        "k=Int32:2;score=Decimal:9;\nk=Int32:4;score=Decimal:9;\nk=Int32:1;score=Decimal:5;\n")]
    [Arguments(
        "SELECT k, COUNT(*) AS n FROM t GROUP BY k HAVING SUM(v) FILTER (WHERE keep = 1) > 3 ORDER BY k",
        SqlVectorizedFixture.LocalGrouped,
        "k=Int32:1;n=Int64:4;\nk=Int32:2;n=Int64:4;\nk=Int32:4;n=Int64:3;\n")]
    [Arguments(
        "SELECT k, COUNT(*) AS n FROM t GROUP BY k HAVING SUM(v) FILTER (WHERE keep = 1) IS NULL ORDER BY k",
        SqlVectorizedFixture.LocalGrouped,
        "k=Int32:3;n=Int64:2;\n")]
    [Arguments(
        "SELECT k, COUNT(DISTINCT v) FILTER (WHERE keep = 1) AS n FROM t GROUP BY k HAVING COUNT(DISTINCT v) FILTER (WHERE keep = 1) > 1 ORDER BY n DESC, k LIMIT 2",
        SqlVectorizedFixture.LocalGrouped,
        "k=Int32:1;n=Int64:2;\nk=Int32:2;n=Int64:2;\n")]
    public async Task FilteredHavingMatchesRowEngine(string sql, string operators, string expected)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Creates groups with repeated values, empty local filters and an independent source filter.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, v INTEGER, keep INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,1,1), (1,3,1), (1,9,0), (1,NULL,1), "
            + "(2,5,1), (2,5,1), (2,-2,1), (2,100,0), "
            + "(3,NULL,1), (3,7,0), (4,2,1), (4,2,1), (4,4,1)",
            CancellationToken.None);
        return db;
    }
}
