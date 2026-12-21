// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks retry behavior when concurrent in-memory writes conflict.</summary>
public sealed class WriteRetryConcurrencyTests
{
    /// <summary>First writer's key.</summary>
    private const int FirstKey = 1;

    /// <summary>Second writer's key.</summary>
    private const int SecondKey = 2;

    /// <summary>Maximum attempts for the conflicting writer.</summary>
    private const int MaximumAttempts = 3;

    /// <summary>Bounds coordination if a writer fails before reaching a gate.</summary>
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    /// <summary>Table shared by both writers.</summary>
    private static readonly TableDefinition<int, int> Items = new("items", static id => id);

    /// <summary>A stale first attempt is replayed on the committed snapshot and both writes survive.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConflictingWritersRetryAndCommit()
    {
        var database = new Database();
        using var cancellation = new CancellationTokenSource(WaitLimit);
        await CreateTableAsync(database, cancellation.Token);
        var initialVersion = database.Current.Version;
        var options = new DatabaseWriteRetryOptions(MaximumAttempts, TimeSpan.Zero, WaitLimit);
        var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSecond = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstAttempts = new List<int>();
        var secondAttempts = new List<int>();

        var first = database.WriteWithRetryAsync(
            async (transaction, attempt, token) =>
            {
                firstAttempts.Add(attempt.Number);
                _ = await transaction.Open(Items).InsertAsync([FirstKey], token);
                _ = firstEntered.TrySetResult();
                await releaseFirst.Task.WaitAsync(token);
            },
            options,
            cancellation.Token).AsTask();
        var second = database.WriteWithRetryAsync(
            async (transaction, attempt, token) =>
            {
                secondAttempts.Add(attempt.Number);
                _ = await transaction.Open(Items).InsertAsync([SecondKey], token);
                if (attempt.Number == 1)
                {
                    _ = secondEntered.TrySetResult();
                    await releaseSecond.Task.WaitAsync(token);
                }
            },
            options,
            cancellation.Token).AsTask();

        try
        {
            await firstEntered.Task.WaitAsync(cancellation.Token);
            await secondEntered.Task.WaitAsync(cancellation.Token);
            _ = releaseFirst.TrySetResult();
            var firstVersion = await first.WaitAsync(cancellation.Token);
            _ = releaseSecond.TrySetResult();
            var secondVersion = await second.WaitAsync(cancellation.Token);

            await Assert.That(firstAttempts).IsEquivalentTo([1]);
            await Assert.That(secondAttempts).IsEquivalentTo([1, SecondKey]);
            await Assert.That(firstVersion).IsEqualTo(initialVersion + 1);
            await Assert.That(secondVersion).IsEqualTo(firstVersion + 1);
            await Assert.That(database.Current.Version).IsEqualTo(secondVersion);
            await Assert.That(database.Current.Open(Items).Current.Rows.ContainsKey(FirstKey)).IsTrue();
            await Assert.That(database.Current.Open(Items).Current.Rows.ContainsKey(SecondKey)).IsTrue();
        }
        finally
        {
            _ = releaseFirst.TrySetResult();
            _ = releaseSecond.TrySetResult();
        }
    }

    /// <summary>Creates the table before the conflicting snapshots are acquired.</summary>
    /// <param name="database">Database to initialize.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Test setup completion.</returns>
    private static async Task CreateTableAsync(Database database, CancellationToken token) =>
        _ = await database.WriteAsync(
            static (transaction, cancellationToken) =>
            {
                _ = transaction.Create(Items);
                return ValueTask.CompletedTask;
            },
            token);
}
