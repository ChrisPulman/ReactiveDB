// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed integer primary sort keys across execution paths.</summary>
public sealed class SqlIntegerBatchPrimaryOrderTests
{
    /// <summary>Verifies aliases and hidden keys, null placement, and bounded sorting.</summary>
    /// <param name="sql">Ordered query.</param>
    /// <param name="plan">Expected lowered plan.</param>
    /// <param name="expected">Expected row identities.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT id, a + 1 AS score FROM t ORDER BY score NULLS FIRST, id", "scan, sort, computed projection", new[] { 1, 6, 2, 4, 3, 5 })]
    [Arguments("SELECT id, a + 1 AS score FROM t ORDER BY score DESC NULLS LAST, id LIMIT 3 OFFSET 1", "scan, top n, computed projection", new[] { 3, 4, 2 })]
    [Arguments("SELECT id FROM t ORDER BY a + 1 NULLS LAST, id", "scan, sort, projection", new[] { 2, 4, 3, 5, 1, 6 })]
    [Arguments("SELECT id FROM t ORDER BY a + 1 DESC NULLS FIRST, id LIMIT 3 OFFSET 1", "scan, top n, projection", new[] { 6, 5, 3 })]
    [Arguments("SELECT id, b + 1 AS score FROM t ORDER BY score NULLS LAST, id", "scan, sort, computed projection", new[] { 3, 2, 4, 5, 1, 6 })]
    [Arguments("SELECT id, b + 1 AS score FROM t ORDER BY score DESC NULLS FIRST, id LIMIT 3 OFFSET 1", "scan, top n, computed projection", new[] { 6, 5, 2 })]
    [Arguments("SELECT id FROM t ORDER BY b + 1 NULLS LAST, id", "scan, sort, projection", new[] { 3, 2, 4, 5, 1, 6 })]
    [Arguments("SELECT id FROM t ORDER BY b + 1 DESC NULLS FIRST, id LIMIT 3 OFFSET 1", "scan, top n, projection", new[] { 6, 5, 2 })]
    public async Task OrderedKeys(string sql, string plan, int[] expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a INTEGER, b BIGINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,NULL,NULL), (2,-2,9007199254740993), (3,1,9007199254740992), "
            + "(4,0,9007199254740993), (5,2,9007199254740994), (6,NULL,NULL)", CancellationToken.None);

        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(expected[index]);
        }
    }
}
