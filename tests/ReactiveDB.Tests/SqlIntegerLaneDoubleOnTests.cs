// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unordered DISTINCT ON with hidden nullable double keys.</summary>
public sealed class SqlIntegerLaneDoubleOnTests
{
    /// <summary>The lowered operators for a filtered distinct projection.</summary>
    private const string FilteredDistinctProjection = "scan, filter, distinct, projection";

    /// <summary>The source table with nullable double keys and integer payloads.</summary>
    private const string Schema = "CREATE TABLE double_lane_on (k DOUBLE, payload INTEGER, active INTEGER)";

    /// <summary>Interleaved duplicate keys with different first surviving payloads.</summary>
    private const string Data = "INSERT INTO double_lane_on VALUES (1.25,10,0), (1.25,11,1), (NULL,20,0), (-2.5,30,1), "
        + "(NULL,NULL,1), (1.25,12,1), (-2.5,31,1), (0.0,40,1), (NULL,22,1), (0.0,41,1), (3.75,50,1)";

    /// <summary>Checks that filtering retains the first surviving payload for each hidden double key.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task FilteredHiddenDoubleKeyKeepsFirstPayloadIncludingNull()
    {
        const string sql = "SELECT DISTINCT ON (k) payload AS winner FROM double_lane_on WHERE active = 1";
        const string expected = "winner=Int32:11;\nwinner=Int32:30;\nwinner=:;\nwinner=Int32:40;\nwinner=Int32:50;\n";
        var database = await CreateDatabaseAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, FilteredDistinctProjection);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Checks that paging follows filtering and hidden-key deduplication.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task FilteredHiddenDoubleKeyDeduplicatesBeforePaging()
    {
        const string sql = "SELECT DISTINCT ON (k) payload AS winner FROM double_lane_on WHERE active = 1 LIMIT 3 OFFSET 1";
        const string expected = "winner=Int32:30;\nwinner=:;\nwinner=Int32:40;\n";
        var database = await CreateDatabaseAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, FilteredDistinctProjection);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Creates a SQL table with interleaved nullable double keys.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateDatabaseAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(Data, CancellationToken.None);
        return database;
    }
}
