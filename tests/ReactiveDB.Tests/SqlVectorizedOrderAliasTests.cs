// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks direct projected aliases, ordinal keys, and ORDER BY ALL on vectorized ordered plans.</summary>
public sealed class SqlVectorizedOrderAliasTests
{
    /// <summary>Input spans more than one scan batch.</summary>
    private const int Records = SqlVectorizedScan.Capacity + 1;

    /// <summary>Bounded ordered projection plan.</summary>
    private const string TopPlan = "scan, top n, projection";

    /// <summary>Full ordered projection plan.</summary>
    private const string SortPlan = "scan, sort, projection";

    /// <summary>Direct projected keys resolve consistently in all three execution paths.</summary>
    /// <param name="sql">Ordered projection query.</param>
    /// <param name="operators">Expected physical operators.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a AS first_key, b AS second_key, k AS third_key FROM t ORDER BY first_key DESC NULLS LAST LIMIT 19 OFFSET 7", TopPlan)]
    [Arguments("SELECT a AS first_key, b AS second_key, k AS third_key FROM t ORDER BY 2 DESC NULLS FIRST, 1 ASC LIMIT 19 OFFSET 7", TopPlan)]
    [Arguments("SELECT a AS first_key, b AS second_key, k AS third_key FROM t ORDER BY first_key ASC, 2 DESC, k ASC LIMIT 19 OFFSET 7", TopPlan)]
    [Arguments("SELECT k AS first_key, a AS second_key FROM t ORDER BY ALL LIMIT 19 OFFSET 7", TopPlan)]
    [Arguments("SELECT k AS first_key, a AS second_key FROM t ORDER BY ALL DESC LIMIT 19", TopPlan)]
    [Arguments("SELECT a AS first_key, b AS second_key, k AS third_key FROM t ORDER BY first_key DESC NULLS LAST", SortPlan)]
    [Arguments("SELECT a AS first_key, b AS second_key, k AS third_key FROM t ORDER BY 2 DESC NULLS FIRST, 1 ASC", SortPlan)]
    [Arguments("SELECT a AS first_key, b AS second_key, k AS third_key FROM t ORDER BY first_key ASC, 2 DESC, k ASC", SortPlan)]
    [Arguments("SELECT k AS first_key, a AS second_key FROM t ORDER BY ALL", SortPlan)]
    [Arguments("SELECT k AS first_key, a AS second_key FROM t ORDER BY ALL DESC", SortPlan)]
    [Arguments("SELECT k AS first_key, a AS second_key FROM t ORDER BY first_key FETCH FIRST 3 ROWS WITH TIES", SortPlan)]
    [Arguments("SELECT k AS first_key, a AS second_key FROM t ORDER BY 1, second_key OFFSET 1 ROW FETCH NEXT 3 ROWS WITH TIES", SortPlan)]
    [Arguments("SELECT k AS first_key, a AS second_key FROM t ORDER BY ALL FETCH FIRST 3 ROWS WITH TIES", SortPlan)]
    public async Task OrderedProjectedKeysMatchRowEngine(string sql, string operators)
    {
        var db = await SqlVectorizedFixture.CreateAsync(Records);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
        await Assert.That((sql, result.StartsWith('!'))).IsEqualTo((sql, false));
        await Assert.That((sql, result.Length > 0)).IsEqualTo((sql, true));
    }
}
