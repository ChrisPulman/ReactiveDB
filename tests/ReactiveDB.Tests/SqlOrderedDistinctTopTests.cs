// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded ordered DISTINCT ON across vector batches.</summary>
public sealed class SqlOrderedDistinctTopTests
{
    /// <summary>Plan for an unfiltered ordered distinct page.</summary>
    private const string TopPlan = "scan, distinct, top n, projection";

    /// <summary>Plan for a filtered ordered distinct page.</summary>
    private const string FilteredTopPlan = "scan, filter, distinct, top n, projection";

    /// <summary>Checks improving duplicates, eviction and re-entry across batches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImprovingDuplicatesReenterBoundedPage()
    {
        var db = await CreateDatabaseAsync();
        const string sql = "SELECT DISTINCT ON (k) k, id, score FROM t ORDER BY score DESC, id ASC LIMIT 2";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, TopPlan);
        await Assert.That(result).IsEqualTo("k=Int32:4;id=Int32:41;score=Int32:80;\nk=Int32:1;id=Int32:11;score=Int32:70;\n");
    }

    /// <summary>Checks a filtered page with an offset and a distinct key absent from the projection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HiddenKeyAndOffsetPreserveRepresentatives()
    {
        var db = await CreateDatabaseAsync();
        const string sql = "SELECT DISTINCT ON (k) id, score FROM t WHERE id < 100 ORDER BY score DESC LIMIT 2 OFFSET 1";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, FilteredTopPlan);
        await Assert.That(result).IsEqualTo("id=Int32:11;score=Int32:70;\nid=Int32:21;score=Int32:60;\n");

        const string first = "SELECT DISTINCT ON (k) id, score FROM t WHERE id < 100 ORDER BY score DESC LIMIT 1";
        var winner = await SqlVectorizedFixture.AssertEquivalentAsync(db, first, FilteredTopPlan);
        await Assert.That(winner).IsEqualTo("id=Int32:41;score=Int32:80;\n");
    }

    /// <summary>Creates duplicates whose best rows arrive in successive scan batches.</summary>
    /// <returns>A populated database.</returns>
    private static async Task<Database> CreateDatabaseAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, id INTEGER, score INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1, 10, 40), (2, 20, 30), (3, 30, 20), (4, 41, 80)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t SELECT 3, 999, -100 FROM range(2048) r(i)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (3, 31, 50), (4, 42, 80)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t SELECT 3, 999, -100 FROM range(2048) r(i)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (2, 21, 60), (1, 11, 70)", CancellationToken.None);
        return db;
    }
}
