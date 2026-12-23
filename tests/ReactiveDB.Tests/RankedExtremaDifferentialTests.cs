// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks ranked extrema against full sorting over shuffled nullable input.</summary>
public sealed class RankedExtremaDifferentialTests
{
    /// <summary>Large input spanning several scan batches.</summary>
    private const int RecordCount = 10_007;

    /// <summary>Requested bounded result size.</summary>
    private const int RankCount = 37;

    /// <summary>Result column name.</summary>
    private const string ResultColumn = "result";

    /// <summary>Ranked extrema match a separately sorted SQL relation including duplicate and null handling.</summary>
    /// <param name="operation">Ranked aggregate.</param>
    /// <param name="direction">Reference sorting direction.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("min", "ASC")]
    [Arguments("max", "DESC")]
    public async Task ShuffledRankedValuesMatchFullSort(string operation, string direction)
    {
        var database = await CreateAsync();
        var ranked = await database.Current.QuerySql(
            $"SELECT {operation}(v, {RankCount}) AS result FROM shuffled",
            CancellationToken.None).SingleAsync();
        var expected = await database.Current.QuerySql(
            $"SELECT v AS result FROM shuffled WHERE v IS NOT NULL ORDER BY v {direction} LIMIT {RankCount}",
            CancellationToken.None).ToArrayAsync();
        var actual = (IList)ranked[ResultColumn]!;
        await Assert.That(actual.Count).IsEqualTo(RankCount);
        await Assert.That(expected.Length).IsEqualTo(RankCount);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index][ResultColumn]);
        }
    }

    /// <summary>Cancellation is observed and a later uncancelled ranked query remains usable.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancelledRankedQueryDoesNotPoisonLaterExecution()
    {
        var database = await CreateAsync();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await database.Current.QuerySql(
            $"SELECT min(v, {RankCount}) AS result FROM shuffled",
            cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        var row = await database.Current.QuerySql(
            $"SELECT max(v, {RankCount}) AS result FROM shuffled",
            CancellationToken.None).SingleAsync();
        await Assert.That(((IList)row[ResultColumn]!).Count).IsEqualTo(RankCount);
    }

    /// <summary>Creates deterministic shuffled values with duplicates, signs and nulls.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE shuffled (v INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            $"INSERT INTO shuffled SELECT CASE WHEN i % 17 = 0 THEN NULL ELSE ((i * 7919) % 997) - 498 END FROM range({RecordCount}) t(i)",
            CancellationToken.None);
        return database;
    }
}
