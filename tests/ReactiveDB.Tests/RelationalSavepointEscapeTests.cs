// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks transaction closure while an escaped savepoint callback is suspended.</summary>
public sealed class RelationalSavepointEscapeTests
{
    /// <summary>Maximum wait for each explicitly synchronized test phase.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>An unfinished savepoint cannot hold rollback open or issue commands after expiry.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SuspendedSavepointDoesNotBlockRollbackOrReuseProvider()
    {
        var timeout = TimeSpan.FromSeconds(TimeoutSeconds);
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        Task? savepoint = null;
        var resumedCommandRan = false;
        var transaction = database.TransactionAsync(
            async (session, token) =>
            {
                savepoint = session.SavepointAsync(
                    async (child, childToken) =>
                    {
                        _ = await child.ExecuteAsync(static command => command.CommandText = "before_suspend", null, childToken);
                        _ = entered.TrySetResult(true);
                        await release.Task.WaitAsync(timeout, childToken);
                        _ = await child.ExecuteAsync(
                            command =>
                            {
                                resumedCommandRan = true;
                                command.CommandText = "after_expiry";
                            },
                            null,
                            CancellationToken.None);
                    },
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
            await Assert.That(savepoint!.IsCompleted).IsFalse();
        }
        finally
        {
            _ = release.TrySetResult(true);
        }

        await Assert.That(async () => await savepoint!.WaitAsync(timeout)).Throws<InvalidOperationException>();
        await Assert.That(resumedCommandRan).IsFalse();
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
    }
}
