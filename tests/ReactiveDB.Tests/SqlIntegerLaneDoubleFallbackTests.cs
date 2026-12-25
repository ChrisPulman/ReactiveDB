// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks plan selection for ordered and computed DOUBLE distinct queries.</summary>
public sealed class SqlIntegerLaneDoubleFallbackTests
{
    /// <summary>The source table with duplicate DOUBLE keys and ordered DOUBLE payloads.</summary>
    private const string Schema = "CREATE TABLE double_fallback (k DOUBLE, payload DOUBLE, score INTEGER)";

    /// <summary>Interleaved keys with different first and highest-scored payloads, including null.</summary>
    private const string Data = "INSERT INTO double_fallback VALUES (1.5, 10.25, 10), (2.5, 20.25, 20), "
        + "(1.5, 30.25, 30), (2.5, 40.25, 40), (NULL, 1.25, 1), (NULL, 2.25, 2)";

    /// <summary>Checks that ordered DISTINCT ON chooses the highest-scored DOUBLE payload for each key.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task OrderedDoubleKeysSelectWinningPayloads()
    {
        const string sql = "SELECT DISTINCT ON (k) payload AS winner FROM double_fallback ORDER BY score DESC";
        const string expected = "winner=Double:40.25;\nwinner=Double:30.25;\nwinner=Double:2.25;\n";
        var database = await CreateDatabaseAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, "scan, distinct, sort, projection");
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Checks that a computed DOUBLE distinct key uses the batch engine and deduplicates nulls.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task ComputedDoubleDistinctKeyUsesBatchEngine()
    {
        const string sql = "SELECT DISTINCT k + k AS value FROM double_fallback";
        const string expected = "value=Double:3;\nvalue=Double:5;\nvalue=:;\n";
        var database = await CreateDatabaseAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, "scan, distinct, computed projection");
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Creates a table of duplicate DOUBLE keys with distinguishable winners.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateDatabaseAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(Data, CancellationToken.None);
        return database;
    }
}
