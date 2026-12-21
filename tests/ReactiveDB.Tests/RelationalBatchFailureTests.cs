// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks batch failures and transaction-scoped session lifetime.</summary>
public sealed class RelationalBatchFailureTests
{
    /// <summary>SQL command used for the batch.</summary>
    private const string Insert = "insert";

    /// <summary>Second input, used to trigger failures after one command.</summary>
    private const int SecondRow = 2;

    /// <summary>Batch inputs.</summary>
    private static readonly int[] Rows = [1, SecondRow];

    /// <summary>Binding failure rolls back after an earlier row was executed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BindFailureRollsBack()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        await Assert.That(() => database.TransactionAsync(
            static (session, token) => session.ExecuteBatchAsync(
                static command => command.CommandText = Insert,
                Rows.ToAsyncEnumerable(),
                static (_, row) =>
                {
                    if (row == SecondRow)
                    {
                        throw new InvalidOperationException("bind failed");
                    }
                },
                token),
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(CountExecutions(connection)).IsEqualTo(1);
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.RollbackToken.CanBeCanceled).IsFalse();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
    }

    /// <summary>Cancellation during binding rolls back completed work using an uncanceled token.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationRollsBack()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        using var source = new CancellationTokenSource();
        await Assert.That(() => database.TransactionAsync(
            (session, token) => session.ExecuteBatchAsync(
                static command => command.CommandText = Insert,
                Rows.ToAsyncEnumerable(),
                (_, row) =>
                {
                    if (row == SecondRow)
                    {
                        source.Cancel();
                        token.ThrowIfCancellationRequested();
                    }
                },
                token),
            source.Token)).Throws<OperationCanceledException>();
        await Assert.That(CountExecutions(connection)).IsEqualTo(1);
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.RollbackToken.CanBeCanceled).IsFalse();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
    }

    /// <summary>Batch operations reject overlap and sessions reject use after scope exit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SessionRejectsOverlapAndExpiredBatch()
    {
        var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new RecordingConnection { PendingCommand = completion.Task };
        var database = new RelationalDatabase(() => connection);
        RelationalSession? escaped = null;
        await database.TransactionAsync(
            async (session, token) =>
            {
                escaped = session;
                var pending = session.ExecuteAsync(static command => command.CommandText = "pending", null, token);
                try
                {
                    await Assert.That(() => session.ExecuteBatchAsync(
                        static command => command.CommandText = Insert,
                        Rows.ToAsyncEnumerable(),
                        static (_, _) => { },
                        token))
                        .Throws<InvalidOperationException>();
                }
                finally
                {
                    _ = completion.TrySetResult(1);
                }

                _ = await pending;
            },
            CancellationToken.None);
        await Assert.That(() => escaped!.ExecuteBatchAsync(
            static command => command.CommandText = Insert,
            Rows.ToAsyncEnumerable(),
            static (_, _) => { },
            CancellationToken.None))
            .Throws<InvalidOperationException>();
    }

    /// <summary>Each required batch argument is validated.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullArgumentsAreRejected()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                await Assert.That(() => session.ExecuteBatchAsync(null!, Rows.ToAsyncEnumerable(), static (_, _) => { }, token)).Throws<ArgumentNullException>();
                await Assert.That(() => session.ExecuteBatchAsync<int>(static command => command.CommandText = Insert, null!, static (_, _) => { }, token)).Throws<ArgumentNullException>();
                await Assert.That(() => session.ExecuteBatchAsync(static command => command.CommandText = Insert, Rows.ToAsyncEnumerable(), null!, token)).Throws<ArgumentNullException>();
            },
            CancellationToken.None);
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
    }

    /// <summary>Counts executions recorded by the provider.</summary>
    /// <param name="connection">Recording connection.</param>
    /// <returns>Number of executions.</returns>
    private static int CountExecutions(RecordingConnection connection)
    {
        var count = 0;
        foreach (var entry in connection.Events)
        {
            if (entry == "ExecuteNonQuery")
            {
                count++;
            }
        }

        return count;
    }
}
