// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ownership and cancellation of computed quotient batches.</summary>
public sealed class BatchQuotientReplayTests
{
    /// <summary>Two full batches and a partial tail.</summary>
    private const int RowCount = (SqlVectorizedScan.Capacity * 2) + 1;

    /// <summary>Nonzero divisor used by both computed projections.</summary>
    private const int Divisor = 3;

    /// <summary>Computed integer projections and their source value.</summary>
    private const string Query = "SELECT a, a // 3 AS quotient, a % 3 AS remainder FROM t";

    /// <summary>Concurrent enumerations and a replay preserve each row's computed values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConcurrentReadersAndReplay()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RowCount);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {Query}", SqlVectorizedFixture.Vectorized))
            .IsEqualTo("scan, computed projection");
        var query = db.Current.QuerySql(Query, CancellationToken.None);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync()
        {
            await start.Task;
            return await query.ToArrayAsync();
        }

        var first = Task.Run(ReadAsync);
        var second = Task.Run(ReadAsync);
        start.SetResult();
        var readers = await Task.WhenAll(first, second);
        var replay = await query.ToArrayAsync();
        foreach (var rows in new[] { readers[0], readers[1], replay })
        {
            await CheckAsync(rows);
        }

        await Assert.That(ReferenceEquals(readers[0][0], readers[1][0])).IsFalse();
        await Assert.That(ReferenceEquals(readers[0][0], replay[0])).IsFalse();
    }

    /// <summary>Canceling partway through a batch permits another enumeration of the same query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationDuringBatchPermitsReuse()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RowCount);
        var query = db.Current.QuerySql(Query, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await using (var iterator = query.GetAsyncEnumerator(cancellation.Token))
        {
            for (var index = 0; index <= SqlVectorizedScan.Capacity; index++)
            {
                await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            }

            await cancellation.CancelAsync();
            await Assert.That(async () => await iterator.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await CheckAsync(await query.ToArrayAsync());
    }

    /// <summary>Checks null propagation and signed quotient and remainder for every source row.</summary>
    /// <param name="rows">Computed results in scan order.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(IReadOnlyDictionary<string, object?>[] rows)
    {
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        foreach (var row in rows)
        {
            if (row["a"] is int value)
            {
                await Assert.That(row["quotient"]).IsEqualTo(value / Divisor);
                await Assert.That(row["remainder"]).IsEqualTo(value % Divisor);
            }
            else
            {
                await Assert.That(row["a"]).IsNull();
                await Assert.That(row["quotient"]).IsNull();
                await Assert.That(row["remainder"]).IsNull();
            }
        }
    }
}
