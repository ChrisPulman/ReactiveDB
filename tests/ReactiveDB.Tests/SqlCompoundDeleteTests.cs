// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises compound predicates in joined deletes.</summary>
public sealed class SqlCompoundDeleteTests
{
    /// <summary>Matches the whole key, including null-safe and ordinary equality components.</summary>
    /// <param name="predicate">The compound condition in either operand order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("t.a = s.a AND t.b IS NOT DISTINCT FROM s.b AND t.c = s.c")]
    [Arguments("s.c = t.c AND s.b IS NOT DISTINCT FROM t.b AND s.a = t.a")]
    public async Task ReturningMatchesCompleteCompoundKey(string predicate)
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        var rows = await db.ExecuteReturningAsync($"DELETE FROM items t USING selection s WHERE {predicate} RETURNING t.id AS id", token);
        var deleted = new List<int>();
        foreach (var row in rows)
        {
            deleted.Add((int)row["id"]!);
        }

        deleted.Sort();
        await Assert.That(string.Join(",", deleted)).IsEqualTo("1,4");
        var remaining = await db.Current.QuerySql("SELECT id FROM items ORDER BY id", token).ToArrayAsync(token);
        var ids = new List<int>();
        foreach (var row in remaining)
        {
            ids.Add((int)row["id"]!);
        }

        await Assert.That(string.Join(",", ids)).IsEqualTo("2,3,5,6");
    }

    /// <summary>General predicates still apply all conditions for each source and target pair.</summary>
    /// <param name="predicate">A condition requiring general evaluation.</param>
    /// <param name="expected">The number of target rows deleted.</param>
    /// <param name="expectedIds">The remaining identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("t.a = s.a AND t.b IS NOT DISTINCT FROM s.b AND t.c >= s.c", 3L, "3,5,6")]
    [Arguments("t.a = s.a AND t.b IS NOT DISTINCT FROM s.b AND t.c = s.c AND t.a = t.a", 2L, "2,3,5,6")]
    public async Task GeneralPredicateMatchesPairs(string predicate, long expected, string expectedIds)
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        var count = await db.ExecuteSqlAsync($"DELETE FROM items t USING selection s WHERE {predicate}", token);
        await Assert.That(count).IsEqualTo(expected);
        var remaining = await db.Current.QuerySql("SELECT id FROM items ORDER BY id", token).ToArrayAsync(token);
        var ids = new List<int>();
        foreach (var row in remaining)
        {
            ids.Add((int)row["id"]!);
        }

        await Assert.That(string.Join(",", ids)).IsEqualTo(expectedIds);
    }

    /// <summary>Creates matching, crossed, and null key components with a duplicate source row.</summary>
    /// <returns>Prepared database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, a INT, b INT, c INT)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE selection (a INT, b INT, c INT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 1, NULL, 10), (2, 1, NULL, 20), (3, 2, 3, 10), (4, 2, 3, 20), (5, NULL, NULL, 10), (6, 1, NULL, NULL)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO selection VALUES (1, NULL, 10), (1, NULL, 10), (2, 3, 20), (NULL, NULL, 10), (1, NULL, NULL)", token);
        return db;
    }
}
