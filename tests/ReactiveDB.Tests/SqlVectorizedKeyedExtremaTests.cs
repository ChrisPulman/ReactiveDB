// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks filtered text reductions over composite grouping keys.</summary>
public sealed class SqlVectorizedKeyedExtremaTests
{
    /// <summary>Checks nullable and empty text keys shared with reductions, and independent nullable text values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SparseFilterPreservesCompositeTextExtrema()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, label TEXT, value VARCHAR, keep INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t SELECT i % 3, 'discard', 'outside', 0 FROM range(5000) r(i)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1, 'alpha', 'z', 1), (1, 'alpha', 'a', 1), (1, 'alpha', NULL, 1), "
            + "(2, 'alpha', NULL, 1), (1, NULL, 'b', 1), (1, NULL, 'c', 1), "
            + "(1, '', '', 1), (1, '', 'x', 1), (1, 'alpha', 'ignored', 0)",
            CancellationToken.None);

        const string sql = "SELECT k, label, COUNT(*) AS rows, COUNT(label) AS key_count, MIN(label) AS key_min, MAX(label) AS key_max, "
            + "COUNT(value) AS value_count, MIN(value) AS value_min, MAX(value) AS value_max FROM t WHERE keep = 1 GROUP BY k, label";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(
        [
            "k=Int32:1;label=String:alpha;rows=Int64:3;key_count=Int64:3;key_min=String:alpha;key_max=String:alpha;value_count=Int64:2;value_min=String:a;value_max=String:z;",
            "k=Int32:2;label=String:alpha;rows=Int64:1;key_count=Int64:1;key_min=String:alpha;key_max=String:alpha;value_count=Int64:0;value_min=:;value_max=:;",
            "k=Int32:1;label=:;rows=Int64:2;key_count=Int64:0;key_min=:;key_max=:;value_count=Int64:2;value_min=String:b;value_max=String:c;",
            "k=Int32:1;label=String:;rows=Int64:2;key_count=Int64:2;key_min=String:;key_max=String:;value_count=Int64:2;value_min=String:;value_max=String:x;",
        ]);
    }
}
