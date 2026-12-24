// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks first-row retention for unordered integer DISTINCT ON queries.</summary>
public sealed class SqlIntegerLaneOnTests
{
    /// <summary>The lowered operators for an unfiltered query.</summary>
    private const string DistinctProjection = "scan, distinct, projection";

    /// <summary>The lowered operators for a filtered query.</summary>
    private const string FilteredDistinctProjection = "scan, filter, distinct, projection";

    /// <summary>The source table with nullable integer keys and distinct payloads.</summary>
    private const string Schema = "CREATE TABLE lane_on (k INTEGER, payload INTEGER, active INTEGER)";

    /// <summary>Interleaved duplicate keys whose earliest active payload differs from the earliest source payload.</summary>
    private const string Data = "INSERT INTO lane_on VALUES (2,10,0), (2,11,1), (NULL,20,0), (3,30,1), "
        + "(NULL,21,1), (2,12,1), (3,31,1), (4,40,1), (NULL,22,1)";

    /// <summary>Checks that an unprojected key retains the earliest payload for each nullable key.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task HiddenNullableKeyKeepsEarliestPayload()
    {
        const string sql = "SELECT DISTINCT ON (k) payload FROM lane_on";
        const string expected = "payload=Int32:10;\npayload=Int32:20;\npayload=Int32:30;\npayload=Int32:40;\n";
        var database = await CreateDatabaseAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, DistinctProjection);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Checks that paging occurs after hidden-key deduplication and earliest-payload selection.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task HiddenNullableKeyDeduplicatesBeforePaging()
    {
        const string sql = "SELECT DISTINCT ON (k) payload AS winner FROM lane_on LIMIT 2 OFFSET 1";
        const string expected = "winner=Int32:20;\nwinner=Int32:30;\n";
        var database = await CreateDatabaseAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, DistinctProjection);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Checks that filtering selects the earliest surviving payload for an unprojected nullable key.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task FilteredHiddenNullableKeyKeepsEarliestSurvivingPayload()
    {
        const string sql = "SELECT DISTINCT ON (k) payload AS winner FROM lane_on WHERE active = 1";
        const string expected = "winner=Int32:11;\nwinner=Int32:30;\nwinner=Int32:21;\nwinner=Int32:40;\n";
        var database = await CreateDatabaseAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, FilteredDistinctProjection);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Checks that direct aliased projections preserve the earliest surviving row before paging.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task FilteredAliasedNullableKeyKeepsEarliestSurvivingPayload()
    {
        const string sql = "SELECT DISTINCT ON (k) k AS device, payload AS winner FROM lane_on WHERE active = 1 LIMIT 2 OFFSET 1";
        const string expected = "device=Int32:3;winner=Int32:30;\ndevice=:;winner=Int32:21;\n";
        var database = await CreateDatabaseAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, FilteredDistinctProjection);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>WHERE must read the original column when an output alias shadows its name.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task FilterUsesSourceBeforeAliasAndPage()
    {
        const string sql = "SELECT DISTINCT ON (k) payload AS active FROM lane_on WHERE active = 1 LIMIT 2 OFFSET 1";
        const string expected = "active=Int32:30;\nactive=Int32:21;\n";
        var database = await CreateDatabaseAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, FilteredDistinctProjection);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Creates a SQL table with interleaved nullable integer keys.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateDatabaseAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(Data, CancellationToken.None);
        return database;
    }
}
