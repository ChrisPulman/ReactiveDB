// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks arithmetic WHERE execution owns independent scratch state and honors cancellation.</summary>
public sealed class SqlArithmeticCancellationTests
{
    /// <summary>The selected identifier column.</summary>
    private const string IdColumn = "id";

    /// <summary>Input size spanning several scratch-buffer batches.</summary>
    private const int RowCount = (SqlVectorizedScan.Capacity * 4) + 1;

    /// <summary>Arithmetic predicate combining a remainder and a second arithmetic comparison.</summary>
    private const string Query = "SELECT id FROM inputs WHERE (id + 1) % 3 = 0 OR id * 2 < 6";

    /// <summary>The unchanged lowered plan label.</summary>
    private const string Plan = "scan, filter, projection";

    /// <summary>Canceling one partially consumed scan leaves another cursor and later enumerations usable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationIsLocalToEnumeration()
    {
        var db = await CreateAsync();
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, Query, Plan);
        var expected = await db.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        using var cancellation = new CancellationTokenSource();
        await using var canceled = db.Current.QuerySql(Query, cancellation.Token).GetAsyncEnumerator();
        var query = db.Current.QuerySql(Query, CancellationToken.None);
        await using var surviving = query.GetAsyncEnumerator();
        await Assert.That(await canceled.MoveNextAsync()).IsTrue();
        await Assert.That(await surviving.MoveNextAsync()).IsTrue();
        var retained = surviving.Current;
        await cancellation.CancelAsync();
        await Assert.That(async () => await canceled.MoveNextAsync()).Throws<OperationCanceledException>();
        var count = 1;
        while (await surviving.MoveNextAsync())
        {
            await Assert.That(surviving.Current[IdColumn]).IsEqualTo(expected[count][IdColumn]);
            count++;
        }

        await Assert.That(count).IsEqualTo(expected.Length);
        await Assert.That(retained[IdColumn]).IsEqualTo(expected[0][IdColumn]);
        var again = await query.ToArrayAsync();
        await Assert.That(again.Length).IsEqualTo(expected.Length);
    }

    /// <summary>Concurrent repeated enumeration of the same lazy query produces complete independent selections.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConcurrentEnumerationsHaveIndependentScratch()
    {
        var db = await CreateAsync();
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, Query, Plan);
        var query = db.Current.QuerySql(Query, CancellationToken.None);
        var expected = await query.ToArrayAsync();
        var results = await Task.WhenAll(ReadAsync(query), ReadAsync(query), ReadAsync(query));
        foreach (var rows in results)
        {
            await Assert.That(rows.Length).IsEqualTo(expected.Length);
            for (var index = 0; index < expected.Length; index++)
            {
                await Assert.That(rows[index][IdColumn]).IsEqualTo(expected[index][IdColumn]);
            }
        }
    }

    /// <summary>Yields between rows to deterministically overlap independent query lifetimes.</summary>
    /// <param name="query">Shared lazy query.</param>
    /// <returns>Owned output rows.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> query)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in query)
        {
            rows.Add(row);
            await Task.Yield();
        }

        return [.. rows];
    }

    /// <summary>Creates the physical numeric source.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE inputs (id BIGINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO inputs SELECT i FROM range({RowCount}) r(i)", CancellationToken.None);
        return db;
    }
}
