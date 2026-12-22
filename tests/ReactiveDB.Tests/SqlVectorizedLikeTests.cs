// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordinal LIKE selection against row execution.</summary>
public sealed class SqlVectorizedLikeTests
{
    /// <summary>Checks literal and wildcard patterns over nullable text across multiple batches.</summary>
    /// <param name="predicate">LIKE selection predicate.</param>
    /// <param name="count">Expected matching row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s LIKE ''", 500L)]
    [Arguments("s LIKE '%'", 4500L)]
    [Arguments("s LIKE 'x'", 500L)]
    [Arguments("s LIKE 'x%'", 1000L)]
    [Arguments("s LIKE '%x'", 1000L)]
    [Arguments("s LIKE '%x%'", 2000L)]
    [Arguments("s LIKE '%%x%%'", 2000L)]
    [Arguments("s LIKE 'a_c%'", 500L)]
    [Arguments("s LIKE 'can''t'", 500L)]
    [Arguments("s LIKE '%é%'", 500L)]
    [Arguments("s LIKE '😀'", 500L)]
    [Arguments("s NOT LIKE 'x'", 4000L)]
    public async Task OrdinalLikeAcrossBatches(string predicate, long count)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR, id INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 10 = 0 THEN NULL WHEN i % 10 = 1 THEN '' "
            + "WHEN i % 10 = 2 THEN 'x' WHEN i % 10 = 3 THEN 'X' WHEN i % 10 = 4 THEN 'xyz' "
            + "WHEN i % 10 = 5 THEN 'abcx' WHEN i % 10 = 6 THEN 'axbc' WHEN i % 10 = 7 THEN 'can''t' "
            + "WHEN i % 10 = 8 THEN 'é' ELSE '😀' END, i FROM range(5000) r(i)",
            CancellationToken.None);

        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS c FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result).IsEqualTo($"c=Int64:{count};\n");
    }
}
