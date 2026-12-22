// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed projection aliases used after a stored primary sort key.</summary>
public sealed class SqlSecondaryAliasTests
{
    /// <summary>Third row identity.</summary>
    private const int Third = 3;

    /// <summary>Fourth row identity.</summary>
    private const int Fourth = 4;

    /// <summary>Fifth row identity.</summary>
    private const int Fifth = 5;

    /// <summary>Sixth row identity.</summary>
    private const int Sixth = 6;

    /// <summary>Sorts tied stored keys by two computed projections using aliases or ordinals.</summary>
    /// <param name="order">Ordering and optional paging clause.</param>
    /// <param name="expected">Expected row identities.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ORDER BY g, score ASC NULLS LAST, reverse_score ASC, id", new[] { Fourth, 2, 1, Sixth, Third, Fifth })]
    [Arguments("ORDER BY g, 3 ASC NULLS LAST, 4 ASC, id", new[] { Fourth, 2, 1, Sixth, Third, Fifth })]
    [Arguments("ORDER BY g, score DESC NULLS LAST, reverse_score ASC, id", new[] { Fourth, Sixth, Third, 2, 1, Fifth })]
    [Arguments("ORDER BY g, score ASC NULLS LAST, reverse_score ASC, id LIMIT 3 OFFSET 1", new[] { 2, 1, Sixth })]
    public async Task ComputedSecondaryAliasesMatchRowEngine(string order, int[] expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, g INTEGER, a DOUBLE, b DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,1,1,1),(2,1,1,3),(3,1,2,2),(4,0,9,1),(5,1,NULL,4),(6,1,2,5)",
            CancellationToken.None);
        var sql = $"SELECT id, g, a + 1 AS score, 0 - b AS reverse_score FROM t {order}";
        var plan = order.Contains("LIMIT", StringComparison.Ordinal) ? "scan, top n, computed projection" : "scan, sort, computed projection";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(expected[index]);
        }
    }
}
