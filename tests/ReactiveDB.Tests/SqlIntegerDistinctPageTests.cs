// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded SQL pages against full retention and independently specified winners.</summary>
public sealed class SqlIntegerDistinctPageTests
{
    /// <summary>Bounded ordered winner plan.</summary>
    private const string TopPlan = "scan, distinct, top n, projection";

    /// <summary>Late improvements can re-enter the page without displacing an earlier equal peer.</summary>
    /// <param name="page">Paging and peer policy.</param>
    /// <param name="expected">Expected winners in stable order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LIMIT 2", "v=Int32:12;\nv=Int32:30;\n")]
    [Arguments("LIMIT 1 OFFSET 1", "v=Int32:30;\n")]
    [Arguments("LIMIT 1", "v=Int32:12;\n")]
    [Arguments("LIMIT 2 OFFSET 2147483646", "")]
    [Arguments("FETCH FIRST 2 ROWS WITH TIES", "v=Int32:12;\nv=Int32:30;\nv=Int32:40;\n")]
    public async Task EvictedNullKeyReentersWithItsBestRow(string page, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (k INTEGER, v INTEGER, priority INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO items VALUES (NULL,10,10),(2,20,20),(3,30,30),(NULL,11,40),(NULL,12,50),(NULL,13,45),(4,40,30),(3,31,30)",
            CancellationToken.None);
        var sql = $"SELECT DISTINCT ON (k) v FROM items ORDER BY priority DESC {page}";
        var plan = page is "FETCH FIRST 2 ROWS WITH TIES" or "LIMIT 2 OFFSET 2147483646" ? "scan, distinct, sort, projection" : TopPlan;
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Filling, wrapping and leaving the circular run preserve all key handles.</summary>
    /// <param name="rows">Rows ordered by arrival.</param>
    /// <param name="expected">Final top three scores.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("(1,1),(2,2),(1,5),(3,3),(4,4)", "v=Int32:5;\nv=Int32:4;\nv=Int32:3;\n")]
    [Arguments("(1,1),(2,2),(3,3),(4,4),(5,5),(6,6),(7,7),(8,8),(9,9)", "v=Int32:9;\nv=Int32:8;\nv=Int32:7;\n")]
    [Arguments("(1,1),(2,2),(3,4),(4,8),(5,5),(4,9),(3,10)", "v=Int32:10;\nv=Int32:9;\nv=Int32:5;\n")]
    [Arguments("(1,1),(2,2),(3,3),(4,4),(5,5),(4,6),(3,7)", "v=Int32:7;\nv=Int32:6;\nv=Int32:5;\n")]
    public async Task OrderedRunTransitions(string rows, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, v INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"INSERT INTO t VALUES {rows}", CancellationToken.None);
        const string sql = "SELECT DISTINCT ON (k) v FROM t ORDER BY v DESC LIMIT 3";
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, TopPlan);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Collated keys remain peers as the page fills and the best spelling changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CollatedKeyKeepsOneWinner()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (k VARCHAR, v INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES ('a',3),('b',2),('A',4),('c',1)", CancellationToken.None);
        const string sql = "SELECT DISTINCT ON (k COLLATE NOCASE) v FROM t ORDER BY v DESC LIMIT 2";
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.None);
        await Assert.That(actual).IsEqualTo("v=Int32:4;\nv=Int32:2;\n");
    }

    /// <summary>Repeated replacements, nullable components and multi-term order agree with full retention.</summary>
    /// <param name="sql">Ordered query with a finite page.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT DISTINCT ON (a, k) a, k, d FROM t ORDER BY d DESC NULLS LAST, g ASC LIMIT 17 OFFSET 4")]
    [Arguments("SELECT DISTINCT ON (g) a, k, d FROM t ORDER BY a NULLS FIRST, d DESC LIMIT 12")]
    [Arguments("SELECT DISTINCT ON (k) a, d FROM t WHERE a > 0 ORDER BY a DESC, d ASC LIMIT 4 OFFSET 1")]
    [Arguments("SELECT DISTINCT a, k FROM t ORDER BY a ASC, k DESC NULLS FIRST LIMIT 31 OFFSET 8")]
    [Arguments("SELECT DISTINCT ON (a, k, g) d FROM t ORDER BY d NULLS FIRST LIMIT 8")]
    [Arguments("SELECT DISTINCT ON (a) b FROM t ORDER BY b DESC LIMIT 20")]
    [Arguments("SELECT DISTINCT ON (a) b FROM t ORDER BY b ASC LIMIT 20")]
    public async Task OrderedPageMatchesFullRetention(string sql)
    {
        const int rows = 4097;
        var database = await SqlVectorizedFixture.CreateAsync(rows);
        var plan = sql.Contains(" WHERE ", StringComparison.Ordinal) ? "scan, filter, distinct, top n, projection" : TopPlan;
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
        await Assert.That(actual.Length > 0 && !actual.StartsWith('!')).IsTrue();
    }
}
