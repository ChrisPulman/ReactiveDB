// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordered DISTINCT ON winners, stable ties, and paging across execution paths.</summary>
public sealed class SqlOrderedDistinctTieTests
{
    /// <summary>The ordered distinct plan.</summary>
    private const string OrderedDistinct = "scan, distinct, sort, projection";

    /// <summary>The filtered ordered distinct plan.</summary>
    private const string FilteredOrderedDistinct = "scan, filter, distinct, top n, projection";

    /// <summary>The source columns for distinct keys, ordering, payloads, and filtering.</summary>
    private const string Schema = "CREATE TABLE tie_rows (k INTEGER, score INTEGER, payload INTEGER, active INTEGER)";

    /// <summary>Interleaved groups include tied winners, null keys, and null ordering values.</summary>
    private const string Data = "INSERT INTO tie_rows VALUES (1,10,100,1), (2,20,200,1), (1,30,300,1), "
        + "(NULL,30,400,1), (1,30,301,1), (2,30,201,1), (NULL,30,401,1), "
        + "(3,NULL,500,1), (3,NULL,501,1), (4,40,600,0), (4,25,601,1)";

    /// <summary>Uses the earliest row for tied winners and preserves the input order of peer winners.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task TiedWinnersAndPeersRetainInputOrder()
    {
        const string sql = "SELECT DISTINCT ON (k) k, payload FROM tie_rows ORDER BY score DESC NULLS LAST";
        const string expected = "k=Int32:4;payload=Int32:600;\nk=Int32:1;payload=Int32:300;\n"
            + "k=:;payload=Int32:400;\nk=Int32:2;payload=Int32:201;\nk=Int32:3;payload=Int32:500;\n";
        var database = await CreateDatabaseAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, OrderedDistinct);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Filters rows before selecting winners and applies offset and limit after deduplication.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task FilterAndPageApplyAroundDistinctWinners()
    {
        const string sql = "SELECT DISTINCT ON (k) k, payload FROM tie_rows WHERE active = 1 ORDER BY score DESC NULLS LAST LIMIT 2 OFFSET 1";
        const string expected = "k=:;payload=Int32:400;\nk=Int32:2;payload=Int32:201;\n";
        var database = await CreateDatabaseAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, FilteredOrderedDistinct);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Includes all distinct peer winners at a fetch boundary without reviving duplicate rows.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task FetchWithTiesIncludesPeerWinners()
    {
        const string sql = "SELECT DISTINCT ON (k) k, payload FROM tie_rows ORDER BY score DESC NULLS LAST FETCH FIRST 2 ROWS WITH TIES";
        const string expected = "k=Int32:4;payload=Int32:600;\nk=Int32:1;payload=Int32:300;\n"
            + "k=:;payload=Int32:400;\nk=Int32:2;payload=Int32:201;\n";
        var database = await CreateDatabaseAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, OrderedDistinct);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Orders null scores first and retains the first null-score representative.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task NullOrderingValuesParticipateInStableTies()
    {
        const string sql = "SELECT DISTINCT ON (k) k, payload FROM tie_rows ORDER BY score DESC NULLS FIRST LIMIT 1";
        const string expected = "k=Int32:3;payload=Int32:500;\n";
        var database = await CreateDatabaseAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, "scan, distinct, top n, projection");
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Creates the ordered distinct fixture.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateDatabaseAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(Data, CancellationToken.None);
        return database;
    }
}
