// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ownership and reuse of computed query batches through the public API.</summary>
public sealed class SqlComputedLifecycleTests
{
    /// <summary>Fixture value column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Row count spanning several reusable batches and a scalar tail.</summary>
    private const int RowCount = (SqlVectorizedScan.Capacity * 3) + 1;

    /// <summary>Computed query with both direct and repeated computed outputs.</summary>
    private const string Query = "SELECT a, d, d + a AS value, d + a AS repeated FROM t";

    /// <summary>Early disposal releases the batch and permits a complete subsequent enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyDisposalPermitsReuse()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RowCount);
        var expected = await db.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        IReadOnlyDictionary<string, object?> retained;
        await using (var iterator = db.Current.QuerySql(Query, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            retained = iterator.Current;
        }

        var actual = await db.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(RowCount);
        await Assert.That(retained[ValueColumn]).IsEqualTo(expected[0][ValueColumn]);
        for (var index = 0; index < actual.Length; index++)
        {
            await Assert.That(actual[index][ValueColumn]).IsEqualTo(expected[index][ValueColumn]);
        }
    }

    /// <summary>Cancellation across a batch boundary does not poison the next public query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MidStreamCancellationPermitsReuse()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RowCount);
        using var cancellation = new CancellationTokenSource();
        await using (var iterator = db.Current.QuerySql(Query, cancellation.Token).GetAsyncEnumerator())
        {
            for (var index = 0; index < SqlVectorizedScan.Capacity; index++)
            {
                await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            }

            await cancellation.CancelAsync();
            await Assert.That(async () => await iterator.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        var rows = await db.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[^1][ValueColumn]).IsEqualTo(rows[^1]["repeated"]);
    }

    /// <summary>Retained row dictionaries own computed values after batches and queries are reused.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RetainedRowsSurviveBatchAndQueryReuse()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RowCount);
        var retained = await db.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        var values = new object?[retained.Length];
        for (var index = 0; index < retained.Length; index++)
        {
            values[index] = retained[index][ValueColumn];
        }

        _ = await db.Current.QuerySql("SELECT d - a AS value FROM t", CancellationToken.None).ToArrayAsync();
        for (var index = 0; index < retained.Length; index++)
        {
            await Assert.That(retained[index][ValueColumn]).IsEqualTo(values[index]);
            await Assert.That(retained[index]["repeated"]).IsEqualTo(values[index]);
        }
    }
}
