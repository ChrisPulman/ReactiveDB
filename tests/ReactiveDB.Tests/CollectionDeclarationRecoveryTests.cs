// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks collection CTAS declarations and values across durable recovery.</summary>
public sealed class CollectionDeclarationRecoveryTests
{
    /// <summary>Projected collection column.</summary>
    private const string Payload = "payload";

    /// <summary>Schema declaration column.</summary>
    private const string ColumnType = "column_type";

    /// <summary>Expected BIGINT collection declaration.</summary>
    private const string BigintList = "BIGINT[]";

    /// <summary>Expected text collection declaration.</summary>
    private const string TextList = "VARCHAR[]";

    /// <summary>Second sorted element.</summary>
    private const long SecondElement = 2L;

    /// <summary>Schema and values survive journal replay and checkpoint restoration.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CollectionCtas_RetainsDeclarationsAndValues()
    {
        using var root = new TransferRoot();
        var path = root.Combine("collection-declarations.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE sorted AS SELECT list_sort(CAST([2,1] AS BIGINT[])) AS payload", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE empty_sorted AS SELECT list_sort(CAST([] AS BIGINT[])) AS payload WHERE FALSE", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE distinct_values AS SELECT list_distinct(CAST([2,2] AS BIGINT[])) AS payload", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE empty_distinct AS SELECT list_distinct(CAST([] AS BIGINT[])) AS payload WHERE FALSE", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE keys AS SELECT map_keys(CAST(MAP(['key'],[1]) AS MAP(VARCHAR, BIGINT))) AS payload", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE empty_keys AS SELECT map_keys(CAST(MAP([],[]) AS MAP(VARCHAR, BIGINT))) AS payload WHERE FALSE", token);
            await VerifyAsync(database);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored);
    }

    /// <summary>Checks metadata for empty tables and actual collection elements.</summary>
    /// <param name="database">Durable database to inspect.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database)
    {
        await VerifyColumnAsync(database, "sorted", BigintList);
        await VerifyColumnAsync(database, "empty_sorted", BigintList);
        await VerifyColumnAsync(database, "distinct_values", BigintList);
        await VerifyColumnAsync(database, "empty_distinct", BigintList);
        await VerifyColumnAsync(database, "keys", TextList);
        await VerifyColumnAsync(database, "empty_keys", TextList);
        var sorted = await ValuesAsync(database, "sorted");
        const int sortedCount = 2;
        await Assert.That(sorted.Count).IsEqualTo(sortedCount);
        await Assert.That(sorted[0]).IsEqualTo((object)1L);
        await Assert.That(sorted[1]).IsEqualTo((object)SecondElement);
        var distinct = await ValuesAsync(database, "distinct_values");
        await Assert.That(distinct.Count).IsEqualTo(1);
        await Assert.That(distinct[0]).IsEqualTo((object)SecondElement);
        var keys = await ValuesAsync(database, "keys");
        await Assert.That(keys.Count).IsEqualTo(1);
        await Assert.That(keys[0]).IsEqualTo("key");
        var emptySorted = await database.Current.QuerySql("SELECT payload FROM empty_sorted", CancellationToken.None).ToArrayAsync();
        var emptyDistinct = await database.Current.QuerySql("SELECT payload FROM empty_distinct", CancellationToken.None).ToArrayAsync();
        var emptyKeys = await database.Current.QuerySql("SELECT payload FROM empty_keys", CancellationToken.None).ToArrayAsync();
        await Assert.That(emptySorted.Length).IsEqualTo(0);
        await Assert.That(emptyDistinct.Length).IsEqualTo(0);
        await Assert.That(emptyKeys.Length).IsEqualTo(0);
    }

    /// <summary>Checks a recovered column declaration.</summary>
    /// <param name="database">Database to inspect.</param>
    /// <param name="table">Table name.</param>
    /// <param name="expected">Expected SQL declaration.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyColumnAsync(DatabaseFile database, string table, string expected)
    {
        var schema = await database.Current.QuerySql($"DESCRIBE {table}", CancellationToken.None).SingleAsync();
        await Assert.That(schema[ColumnType]).IsEqualTo(expected);
    }

    /// <summary>Reads the sole persisted collection.</summary>
    /// <param name="database">Database to inspect.</param>
    /// <param name="table">Table name.</param>
    /// <returns>Recovered collection elements.</returns>
    private static async Task<IList> ValuesAsync(DatabaseFile database, string table)
    {
        var row = await database.Current.QuerySql($"SELECT payload FROM {table}", CancellationToken.None).SingleAsync();
        return (IList)row[Payload]!;
    }
}
