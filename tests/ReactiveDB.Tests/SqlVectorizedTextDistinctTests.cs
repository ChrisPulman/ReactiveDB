// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks ordinal VARCHAR distinct counts across row and batch execution.</summary>
public sealed class SqlVectorizedTextDistinctTests
{
    /// <summary>Global and grouped sets preserve nulls, ordinal distinctions and duplicates across batches.</summary>
    /// <param name="rows">Generated record count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(5000)]
    public async Task TextDistinctDispatchAndEquivalence(int rows)
    {
        var db = await CreateAsync(rows);
        (string Sql, string Plan)[] queries =
        [
            ("SELECT COUNT(DISTINCT s) AS c FROM t", SqlVectorizedFixture.Aggregate),
            ("SELECT COUNT(DISTINCT s) AS c, COUNT(DISTINCT n) AS n, COUNT(*) AS a, SUM(a) AS total FROM t", SqlVectorizedFixture.Aggregate),
            ("SELECT COUNT(DISTINCT s) AS c FROM t WHERE s >= 'a' AND n < 'z'", SqlVectorizedFixture.FilteredAggregate),
            ("SELECT COUNT(DISTINCT s) AS c FROM t WHERE a > 3", SqlVectorizedFixture.FilteredAggregate),
            ("SELECT k, COUNT(DISTINCT s) AS c, COUNT(DISTINCT n) AS n FROM t GROUP BY k", SqlVectorizedFixture.Grouped),
            ("SELECT g, COUNT(DISTINCT s) AS c, COUNT(DISTINCT a) AS a, SUM(a) AS total FROM t GROUP BY g", SqlVectorizedFixture.Grouped),
            ("SELECT k, COUNT(DISTINCT s) AS c FROM t WHERE a < 7 GROUP BY k", SqlVectorizedFixture.FilteredGrouped),
        ];
        foreach (var (sql, plan) in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }

    /// <summary>Empty and all-null text selections return Int64 zero without conflating empty text and null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndAllNullSelections()
    {
        const int Rows = 5000;
        const string Zero = "c=Int64:0;";
        var db = await CreateAsync(Rows);
        var allNull = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT COUNT(DISTINCT n) AS c FROM t",
            SqlVectorizedFixture.Aggregate);
        await Assert.That(allNull).StartsWith(Zero);
        var empty = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT COUNT(DISTINCT s) AS c FROM t WHERE a > 99",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(empty).StartsWith(Zero);
        var nonempty = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT COUNT(DISTINCT s) AS c FROM t",
            SqlVectorizedFixture.Aggregate);
        await Assert.That(nonempty).StartsWith("c=Int64:5;");
    }

    /// <summary>Explicit collation and computed text arguments retain row execution.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedTextDistinctShapesFallBack()
    {
        const int Rows = 100;
        var db = await CreateAsync(Rows);
        foreach (var sql in new[]
        {
            "SELECT COUNT(DISTINCT s COLLATE nocase) AS c FROM t",
            "SELECT COUNT(DISTINCT upper(s)) AS c FROM t",
        })
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.None);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }

    /// <summary>Creates repeated Unicode, empty, case-distinct and null text with nullable integer and bigint keys.</summary>
    /// <param name="rows">Number of records.</param>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync(int rows)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR, n VARCHAR, a INTEGER, k INTEGER, g BIGINT)", CancellationToken.None);
        var count = rows.ToString(CultureInfo.InvariantCulture);
        var sql = "INSERT INTO t SELECT CASE i % 6 WHEN 0 THEN NULL WHEN 1 THEN '' WHEN 2 THEN 'x' WHEN 3 THEN 'X' WHEN 4 THEN 'é' ELSE 'é' END AS s, "
            + "NULL AS n, i % 11 AS a, CASE WHEN i % 3 = 0 THEN NULL ELSE i % 2 END AS k, CASE WHEN i % 3 = 0 THEN NULL ELSE i % 2 END AS g FROM range("
            + count + ") r(i)";
        _ = await db.ExecuteSqlAsync(sql, CancellationToken.None);
        return db;
    }
}
