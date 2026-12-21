// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordering by a computed DOUBLE projection and its aliases.</summary>
public sealed class SqlComputedDoubleOrderAliasTests
{
    /// <summary>Full ordered computed projection.</summary>
    private const string SortPlan = "scan, sort, computed projection";

    /// <summary>Bounded ordered computed projection.</summary>
    private const string TopPlan = "scan, top n, computed projection";

    /// <summary>Third row identity.</summary>
    private const int Third = 3;

    /// <summary>Fourth row identity.</summary>
    private const int Fourth = 4;

    /// <summary>Fifth row identity.</summary>
    private const int Fifth = 5;

    /// <summary>Ordinal, ALL and alias ordering match row execution, including a shadowed source name.</summary>
    /// <param name="sql">Ordered query.</param>
    /// <param name="operators">Expected vectorized plan.</param>
    /// <param name="expected">Row identities in order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT d * -1e0 AS d, id FROM t ORDER BY 1 ASC NULLS LAST, 2", SortPlan, new[] { 1, Fourth, 2, Fifth, Third })]
    [Arguments("SELECT d * -1e0 AS d, id FROM t ORDER BY ALL", SortPlan, new[] { 1, Fourth, 2, Fifth, Third })]
    [Arguments("SELECT d * -1e0 AS d, id FROM t ORDER BY ALL DESC", SortPlan, new[] { Fifth, 2, Fourth, 1, Third })]
    [Arguments("SELECT d * -1e0 AS d, id FROM t ORDER BY 1, 2 LIMIT 3 OFFSET 1", TopPlan, new[] { Fourth, 2, Fifth })]
    [Arguments("SELECT d * -1e0 AS d, id FROM t ORDER BY d, id", SortPlan, new[] { 1, Fourth, 2, Fifth, Third })]
    [Arguments("SELECT d * -1e0 AS d, id FROM t ORDER BY t.d, id", SortPlan, new[] { 2, Fifth, Fourth, 1, Third })]
    public async Task ComputedOrderMatchesRowEngine(string sql, string operators, int[] expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1, 3e0), (2, 1e0), (3, NULL), (4, 2e0), (5, 1e0)", CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
        await Assert.That(result.StartsWith('!')).IsFalse();
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(expected[index]);
        }
    }
}
