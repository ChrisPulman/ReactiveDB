// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks HAVING and output ordering for direct multi-column grouping keys.</summary>
public sealed class SqlVectorizedKeyHavingTests
{
    /// <summary>Resolves a projected aggregate alias in HAVING and orders projected aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AggregateAliasFiltersAndOrdersGroups()
    {
        var db = await CreateAsync();
        const string sql = "SELECT s AS label, COUNT(*) AS n FROM t GROUP BY k, s HAVING n > 1 ORDER BY n DESC, label";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.Grouped);
        await Assert.That(result).IsEqualTo("label=String:red;n=Int64:3;\nlabel=String:blue;n=Int64:2;\nlabel=String:red;n=Int64:2;\n");
    }

    /// <summary>Filters using a hidden grouping key and an aggregate absent from the projection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HiddenKeyAndAggregateFilterGroups()
    {
        var db = await CreateAsync();
        const string sql = "SELECT s AS label, COUNT(*) AS n FROM t GROUP BY k, s HAVING k = 1 AND SUM(v) > 3 ORDER BY label";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.Grouped);
        await Assert.That(result).IsEqualTo("label=String:red;n=Int64:2;\n");
    }

    /// <summary>Retains a null hidden key when HAVING selects it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullHiddenKeyPassesHaving()
    {
        var db = await CreateAsync();
        const string sql = "SELECT s AS label, COUNT(*) AS n FROM t GROUP BY k, s HAVING k IS NULL AND COUNT(*) = 2 ORDER BY label";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.Grouped);
        await Assert.That(result).IsEqualTo("label=String:blue;n=Int64:2;\n");
    }

    /// <summary>Creates groups with repeated labels, differing sizes and a null key.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, s VARCHAR, v INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1, 'red', 2), (1, 'red', 3), (1, 'blue', 1), (2, 'red', 1), (2, 'red', 2), (2, 'red', 3), (NULL, 'blue', 1), (NULL, 'blue', 2)",
            CancellationToken.None);
        return db;
    }
}
