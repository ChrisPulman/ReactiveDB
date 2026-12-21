// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks reusable computed projections sorted by unprojected source columns.</summary>
public sealed class SqlComputedOrderEnumerationTests
{
    /// <summary>Calculated output label.</summary>
    private const string Label = "computed";

    /// <summary>Repeated and partially consumed paged readers preserve source-key ordering.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PartialPageDoesNotChangeRepeatedEnumeration()
    {
        var database = await CreateAsync();
        const string sql = "SELECT id / 1 * 10 AS computed FROM samples ORDER BY sort_key DESC, id ASC LIMIT 2 OFFSET 1";
        var query = database.Current.QuerySql(sql, CancellationToken.None);
        const double firstValue = 30;
        const double secondValue = 10;
        await using (var partial = query.GetAsyncEnumerator())
        {
            await Assert.That(await partial.MoveNextAsync()).IsTrue();
            await Assert.That(partial.Current[Label]).IsEqualTo(firstValue);
        }

        var first = await query.ToArrayAsync();
        var second = await query.ToArrayAsync();
        const int pageRows = 2;
        await Assert.That(first.Length).IsEqualTo(pageRows);
        await Assert.That(second.Length).IsEqualTo(pageRows);
        await Assert.That(first[0][Label]).IsEqualTo(firstValue);
        await Assert.That(first[1][Label]).IsEqualTo(secondValue);
        await Assert.That(second[0][Label]).IsEqualTo(firstValue);
        await Assert.That(second[1][Label]).IsEqualTo(secondValue);
    }

    /// <summary>Cancellation of an active reader leaves independent enumeration usable.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancellationDoesNotPoisonReusableQuery()
    {
        var database = await CreateAsync();
        const string sql = "SELECT id / 1 * 10 AS computed FROM samples ORDER BY sort_key DESC, id ASC LIMIT 3 OFFSET 1";
        var query = database.Current.QuerySql(sql, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await using (var reader = query.GetAsyncEnumerator(cancellation.Token))
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            await cancellation.CancelAsync();
            await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        const int expectedRows = 3;
        await Assert.That((await query.ToArrayAsync()).Length).IsEqualTo(expectedRows);
        await Assert.That(await TransferRoot.RowsAsync(database.Current, sql))
            .IsEquivalentTo(["computed=Double:30;", "computed=Double:10;", "computed=Double:40;"]);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await query.ToArrayAsync(canceled.Token)).Throws<OperationCanceledException>();
        await Assert.That((await query.ToArrayAsync()).Length).IsEqualTo(expectedRows);
    }

    /// <summary>Creates source rows whose insertion and key orders differ.</summary>
    /// <returns>Database containing the source relation.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE samples (id INTEGER, sort_key INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO samples VALUES (1, 2), (2, 3), (3, 3), (4, 1)", CancellationToken.None);
        return database;
    }
}
