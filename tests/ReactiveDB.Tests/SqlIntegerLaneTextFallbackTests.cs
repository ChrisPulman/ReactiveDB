// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks row-engine fallback for collations and ordered batch selection for ordinal text keys.</summary>
public sealed class SqlIntegerLaneTextFallbackTests
{
    /// <summary>Preserves case-insensitive projected distinct values and nulls on the row engine.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CollatedDistinctRetainsFirstRepresentative()
    {
        var db = await CreateAsync();
        const string sql = "SELECT DISTINCT k COLLATE NOCASE AS value FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.None);
        await Assert.That(result).IsEqualTo("value=String:A;\nvalue=String:B;\nvalue=:;\n");
    }

    /// <summary>Selects ordered representatives using a case-insensitive distinct key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CollatedDistinctOnUsesOrderedWinners()
    {
        var db = await CreateAsync();
        const string sql = "SELECT DISTINCT ON (k COLLATE NOCASE) k, label FROM t WHERE k IS NOT NULL ORDER BY score DESC";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.None);
        await Assert.That(result).IsEqualTo("k=String:b;label=String:bee-high;\nk=String:a;label=String:ay-high;\n");
    }

    /// <summary>Selects ordinal text winners before applying offset and limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrderedTextWinnersArePagedAfterDistinct()
    {
        var db = await CreateAsync();
        const string sql = "SELECT DISTINCT ON (k) k, label FROM t WHERE k IS NOT NULL ORDER BY score DESC LIMIT 2 OFFSET 1";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, filter, distinct, top n, projection");
        await Assert.That(result).IsEqualTo("k=String:a;label=String:ay-high;\nk=String:B;label=String:bee-low;\n");
    }

    /// <summary>Creates text keys with case variants and ordered representatives.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k VARCHAR, label VARCHAR, score INTEGER)", CancellationToken.None);
        const string data = "INSERT INTO t VALUES ('A', 'ay-low', 10), ('a', 'ay-high', 30), "
            + "('B', 'bee-low', 20), ('b', 'bee-high', 40), ('a', 'ay-older', 25), ('b', 'bee-older', 35), "
            + "(NULL, 'null-low', 1), (NULL, 'null-high', 2)";
        _ = await db.ExecuteSqlAsync(data, CancellationToken.None);
        return db;
    }
}
