// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks transaction closure while a batch input is suspended.</summary>
public sealed class RelationalSuspendedBatchTests
{
    /// <summary>A suspended input cannot hold transaction closure or execute after the scope ends.</summary>
    /// <param name="hasRow">Whether the suspended move eventually produces a row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EscapedBatchDoesNotBlockRollback(bool hasRow)
    {
        const int timeoutSeconds = TestHangGuard.Seconds;
        var timeout = TimeSpan.FromSeconds(timeoutSeconds);
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        Task<long>? batch = null;
        var bound = false;
        var transaction = database.TransactionAsync(
            async (session, token) =>
            {
                batch = session.ExecuteBatchAsync(
                    static command => command.CommandText = "insert",
                    SuspendedRows(entered, release, disposed, hasRow),
                    (_, _) => bound = true,
                    token);
                await entered.Task.WaitAsync(timeout, token);
            },
            CancellationToken.None);

        try
        {
            await Assert.That(async () => await transaction.WaitAsync(timeout)).Throws<InvalidOperationException>();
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

        await Assert.That(async () => await batch!.WaitAsync(timeout)).Throws<InvalidOperationException>();
        await disposed.Task.WaitAsync(timeout);
        await Assert.That(bound).IsFalse();
        await Assert.That(connection.Events.Contains("ExecuteNonQuery")).IsFalse();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
    }

    /// <summary>Signals entry to a move and waits until the test releases it.</summary>
    /// <param name="entered">Signals that enumeration is suspended.</param>
    /// <param name="release">Allows enumeration to continue.</param>
    /// <param name="disposed">Signals iterator cleanup.</param>
    /// <param name="hasRow">Whether to produce a row after resuming.</param>
    /// <returns>An asynchronously suspended input.</returns>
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
