// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Verifies failures during suspended batch cleanup and transaction rollback.</summary>
public sealed class RelationalCleanupTests
{
    /// <summary>Cleanup failures retain the original error and do not skip outer rollback.</summary>
    /// <param name="savepoint">Run the failing callback inside a savepoint.</param>
    /// <param name="failRollback">Also fail the outer rollback.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    public async Task SuspendedBatchCleanupFailureRollsBack(bool savepoint, bool failRollback)
    {
        const int twoFailures = 2;
        const int threeFailures = 3;
        const int timeoutSeconds = TestHangGuard.Seconds;
        var timeout = TimeSpan.FromSeconds(timeoutSeconds);
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var actionFailure = new InvalidOperationException("callback failed");
        var cleanupFailure = new DataException("command cleanup failed");
        var rollbackFailure = new DataException("rollback failed");
        var connection = new RecordingConnection { RollbackFailure = failRollback ? rollbackFailure : null };
        var database = new RelationalDatabase(() => connection);
        Task<long>? batch = null;

        async Task Fail(RelationalSession session, CancellationToken token)
        {
            batch = session.ExecuteBatchAsync(
                command =>
                {
                    command.CommandText = "insert";
                    ((RecordingCommand)command).DisposeFailure = cleanupFailure;
                },
                SuspendedRows(entered, release),
                static (_, _) => { },
                token);
            await entered.Task.WaitAsync(timeout, token);
            throw actionFailure;
        }

        var transaction = database.TransactionAsync(
            (session, token) => savepoint ? session.SavepointAsync(Fail, token) : Fail(session, token),
            CancellationToken.None);
        try
        {
            var error = await Assert.That(async () => await transaction.WaitAsync(timeout)).Throws<AggregateException>();
            await Assert.That(error!.InnerExceptions.Count).IsEqualTo(failRollback ? threeFailures : twoFailures);
            await Assert.That(error.InnerExceptions[0]).IsSameReferenceAs(actionFailure);
            await Assert.That(error.InnerExceptions[1]).IsSameReferenceAs(cleanupFailure);
            if (failRollback)
            {
                await Assert.That(error.InnerExceptions[2]).IsSameReferenceAs(rollbackFailure);
            }

            await Assert.That(connection.Events.Contains("Rollback")).IsTrue();
            await Assert.That(connection.Events.IndexOf("DisposeCommand")).IsLessThan(connection.Events.IndexOf("Rollback"));
            await Assert.That(connection.LastTransaction!.Committed).IsFalse();
            await Assert.That(connection.LastTransaction.RollbackToken.CanBeCanceled).IsFalse();
            await Assert.That(connection.Disposed).IsTrue();
        }
        finally
        {
            _ = release.TrySetResult(true);
        }

        await Assert.That(async () => await batch!.WaitAsync(timeout)).Throws<InvalidOperationException>();
    }

    /// <summary>Suspends batch enumeration until transaction cleanup is complete.</summary>
    /// <param name="entered">Signals the pending move.</param>
    /// <param name="release">Allows the move to finish.</param>
    /// <returns>A suspended asynchronous row sequence.</returns>
    private static async IAsyncEnumerable<int> SuspendedRows(TaskCompletionSource<bool> entered, TaskCompletionSource<bool> release)
    {
        _ = entered.TrySetResult(true);
        await release.Task;
        yield return 1;
    }
}
