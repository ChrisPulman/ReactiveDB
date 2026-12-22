// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks supported computed sort keys and fallback for unsupported terms.</summary>
public sealed class SqlComputedSortFallbackTests
{
    /// <summary>Computed sort keys and unsupported terms preserve row-engine results.</summary>
    /// <param name="sql">Sort query.</param>
    /// <param name="expected">Typed rows in sort order.</param>
    /// <param name="operators">Expected physical operators.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT id FROM t ORDER BY abs(a - 2) NULLS LAST, id", "id=Int32:3;\nid=Int32:4;\nid=Int32:1;\nid=Int32:2;\nid=Int32:5;\n", "none")]
    [Arguments("SELECT id FROM t ORDER BY a % 2 NULLS LAST, id", "id=Int32:3;\nid=Int32:4;\nid=Int32:1;\nid=Int32:2;\nid=Int32:5;\n", "scan, sort, projection")]
    [Arguments("SELECT id FROM t ORDER BY a NULLS LAST, b + 1 DESC, id", "id=Int32:1;\nid=Int32:2;\nid=Int32:4;\nid=Int32:3;\nid=Int32:5;\n", "scan, sort, projection")]
    [Arguments("SELECT id FROM t ORDER BY a NULLS LAST, b + 1 DESC, id LIMIT 2 OFFSET 1", "id=Int32:2;\nid=Int32:4;\n", "scan, top n, projection")]
    [Arguments("SELECT id FROM t ORDER BY d NULLS LAST, b + 1 DESC, id", "id=Int32:1;\nid=Int32:2;\nid=Int32:4;\nid=Int32:3;\nid=Int32:5;\n", "scan, sort, projection")]
    [Arguments("SELECT id FROM t ORDER BY d NULLS LAST, b + 1 DESC, id LIMIT 2 OFFSET 1", "id=Int32:2;\nid=Int32:4;\n", "scan, top n, projection")]
    [Arguments("SELECT id FROM t ORDER BY a + 1 NULLS LAST, b + 1 DESC, id", "id=Int32:1;\nid=Int32:2;\nid=Int32:4;\nid=Int32:3;\nid=Int32:5;\n", "scan, sort, projection")]
    [Arguments("SELECT id FROM t ORDER BY a + 1 NULLS LAST, b + 1 DESC, id LIMIT 2 OFFSET 1", "id=Int32:2;\nid=Int32:4;\n", "scan, top n, projection")]
    [Arguments("SELECT id FROM t ORDER BY a + 1 NULLS LAST, s COLLATE nocase, id", "id=Int32:2;\nid=Int32:1;\nid=Int32:4;\nid=Int32:3;\nid=Int32:5;\n", "none")]
    [Arguments("SELECT id FROM t ORDER BY a + 1 NULLS LAST, s COLLATE nocase, id LIMIT 2 OFFSET 1", "id=Int32:1;\nid=Int32:4;\n", "none")]
    [Arguments("SELECT id FROM t ORDER BY lower(s) COLLATE nocase NULLS LAST, id", "id=Int32:2;\nid=Int32:4;\nid=Int32:1;\nid=Int32:3;\nid=Int32:5;\n", "none")]
    public async Task ComputedKeysMatchRowEngine(string sql, string expected, string operators)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a INTEGER, b INTEGER, s VARCHAR, d DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,1,30,'b',1e0),(2,1,10,'A',1e0),(3,2,20,'c',2e0),(4,2,40,'a',2e0),(5,NULL,5,NULL,NULL)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, operators);
        await Assert.That(result).IsEqualTo(expected);
    }
}
