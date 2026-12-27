// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks retry deadlines and cancellation without elapsed-time assertions.</summary>
public sealed class WriteRetryDeadlineTests
{
    /// <summary>Checks the overall deadline cancels a cooperatively waiting callback.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeadlineCancelsActiveCallback()
    {
        var database = new Database();
        var entered = false;
        var cancelled = false;
        const int maximumAttempts = 3;
        var options = new DatabaseWriteRetryOptions(maximumAttempts, TimeSpan.Zero, TimeSpan.FromSeconds(1));
        await Assert.That(async () => await database.WriteWithRetryAsync(
            async (_, attempt, token) =>
            {
                entered = attempt.Number == 1;
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                }
                catch (OperationCanceledException)
                {
                    cancelled = token.IsCancellationRequested;
                    throw;
                }
            },
            options,
            CancellationToken.None)).Throws<OperationCanceledException>();
        await Assert.That(entered).IsTrue();
        await Assert.That(cancelled).IsTrue();
        await Assert.That(database.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Checks a pre-cancelled caller never enters the write callback.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCancellationSkipsCallback()
    {
        var database = new Database();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var attempts = 0;
        const int maximumAttempts = 3;
        var options = new DatabaseWriteRetryOptions(maximumAttempts, TimeSpan.Zero, TimeSpan.FromMinutes(1));
        await Assert.That(async () => await database.WriteWithRetryAsync(
            (_, _, _) =>
            {
                attempts++;
                return ValueTask.CompletedTask;
            },
            options,
            cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(attempts).IsEqualTo(0);
    }

    /// <summary>Checks caller cancellation interrupts a long conflict backoff before another attempt.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CallerCancellationInterruptsBackoff()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        var attempts = 0;
        const int maximumAttempts = 3;
        const int timeoutMinutes = 2;
        var options = new DatabaseWriteRetryOptions(maximumAttempts, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(timeoutMinutes));
        var pending = database.WriteWithRetryAsync(
            async (transaction, attempt, token) =>
            {
                attempts = attempt.Number;
                _ = await transaction.ExecuteSqlAsync("INSERT INTO items VALUES (1)", token);
                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (2)", token);
            },
            options,
            cancellation.Token).AsTask();

        // These in-memory statements complete synchronously. The first suspension is the retry backoff.
        await Assert.That(attempts).IsEqualTo(1);
        await Assert.That(pending.IsCompleted).IsFalse();
        await cancellation.CancelAsync();
        await Assert.That(async () => await pending.WaitAsync(TimeSpan.FromMinutes(1))).Throws<OperationCanceledException>();
        await Assert.That(attempts).IsEqualTo(1);
        var row = await database.Current.QuerySql("SELECT COUNT(*) AS n FROM items", CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(1L);
    }
}
