// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks returning batches suspended when their transaction scope closes.</summary>
public sealed class RelationalReturningSuspendedTests
{
    /// <summary>Closing a transaction rolls back and disposes its command before suspended input resumes.</summary>
    /// <param name="hasRow">Whether resuming the producer yields a row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SuspendedInputCannotOutliveTransaction(bool hasRow)
    {
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        Task<long>? batch = null;
        var bound = false;
        var received = false;
        var transaction = database.TransactionAsync(
            async (session, token) =>
            {
                batch = session.ExecuteReturningBatchAsync(
                    static command => command.CommandText = "insert returning",
                    SuspendedRows(entered, release, disposed, hasRow),
                    (_, _) => bound = true,
                    (_, _) => received = true,
                    token);
                await entered.Task;
            },
            CancellationToken.None);
        try
        {
            await Assert.That(async () => await transaction).Throws<InvalidOperationException>();
            await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
            await Assert.That(connection.LastTransaction.Committed).IsFalse();
            await Assert.That(connection.Disposed).IsTrue();
            await Assert.That(connection.Commands[0].Disposed).IsTrue();
            await Assert.That(connection.Events.IndexOf("DisposeCommand")).IsLessThan(connection.Events.IndexOf("Rollback"));
            await Assert.That(batch!.IsCompleted).IsFalse();
        }
        finally
        {
            _ = release.TrySetResult(true);
        }

        await Assert.That(async () => await batch!).Throws<InvalidOperationException>();
        await disposed.Task;
        await Assert.That(bound).IsFalse();
        await Assert.That(received).IsFalse();
        await Assert.That(connection.Events.Contains("ExecuteReader")).IsFalse();
    }

    /// <summary>Signals entry and suspends until the test releases the producer.</summary>
    /// <param name="entered">Signals that enumeration is suspended.</param>
    /// <param name="release">Allows the producer to resume.</param>
    /// <param name="disposed">Signals iterator cleanup.</param>
    /// <param name="hasRow">Whether to yield after resuming.</param>
    /// <returns>Suspended asynchronous input.</returns>
    private static async IAsyncEnumerable<int> SuspendedRows(
        TaskCompletionSource<bool> entered,
        TaskCompletionSource<bool> release,
        TaskCompletionSource<bool> disposed,
        bool hasRow)
    {
        try
        {
            _ = entered.TrySetResult(true);
            await release.Task;
            if (hasRow)
            {
                yield return 1;
            }
        }
        finally
        {
            _ = disposed.TrySetResult(true);
        }
    }
}
