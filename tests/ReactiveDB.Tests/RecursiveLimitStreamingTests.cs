// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises recursive row limits with streaming consumers.</summary>
public sealed class RecursiveLimitStreamingTests
{
    /// <summary>Row limit.</summary>
    private const int RowLimit = 2;

    /// <summary>Applies the exact row budget.</summary>
    private const string Configure = "SET recursive_max_rows = 2";

    /// <summary>A sequence longer than the configured row budget.</summary>
    private const string Sequence = "WITH RECURSIVE t(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM t WHERE n < 50) SELECT n FROM t";

    /// <summary>A consumer may stop at the budget without evaluating another row.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task ConsumerStopsAtBudget(CancellationToken cancellationToken)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Configure, cancellationToken);
        var query = database.Current.QuerySql(Sequence, cancellationToken);
        await using var cursor = query.GetAsyncEnumerator(cancellationToken);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current["n"]).IsEqualTo(1);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current["n"]).IsEqualTo(RowLimit);
    }

    /// <summary>An outer limit stops recursion at the budget boundary.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task OuterLimitStopsAtBudget(CancellationToken cancellationToken)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Configure, cancellationToken);
        var rows = await database.Current.QuerySql($"{Sequence} LIMIT 2", cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(RowLimit);
        await Assert.That(rows[0]["n"]).IsEqualTo(1);
        await Assert.That(rows[1]["n"]).IsEqualTo(RowLimit);
    }

    /// <summary>Cancellation after consuming the budget interrupts the next move.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task CancellationStopsBeforeNextRow(CancellationToken cancellationToken)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Configure, cancellationToken);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var query = database.Current.QuerySql(Sequence, cancellationToken);
        await using var cursor = query.GetAsyncEnumerator(cancellation.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current["n"]).IsEqualTo(1);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current["n"]).IsEqualTo(RowLimit);
        await cancellation.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }
}
