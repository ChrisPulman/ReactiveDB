// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks provider savepoint failures poison the enclosing transaction and retain exception identity.</summary>
public sealed class RelationalSavepointFailureTests
{
    /// <summary>Uncaught provider failures propagate unchanged while the transaction rolls back.</summary>
    /// <param name="release">Whether the provider fails release instead of creation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ProviderFailuresPropagateUnchanged(bool release)
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var failure = new InvalidOperationException("provider savepoint failure");
        var called = false;
        var error = await Assert.That(() => database.TransactionAsync(
            async (session, token) =>
            {
                if (release)
                {
                    connection.LastTransaction!.ReleaseFailure = failure;
                }
                else
                {
                    connection.LastTransaction!.SaveFailure = failure;
                }

                await session.SavepointAsync(
                    (_, _) =>
                    {
                        called = true;
                        return Task.CompletedTask;
                    },
                    token);
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(ReferenceEquals(error, failure)).IsTrue();
        await Assert.That(called).IsEqualTo(release);
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
    }

    /// <summary>Catching a provider failure inside the callback cannot turn an uncertain transaction into a commit.</summary>
    /// <param name="release">Whether release fails after a successful callback.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CaughtProviderFailureStillForcesOuterRollback(bool release)
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var failure = new InvalidOperationException("provider savepoint failure");
        Exception? observed = null;
        var error = await Assert.That(() => database.TransactionAsync(
            async (session, token) =>
            {
                if (release)
                {
                    connection.LastTransaction!.ReleaseFailure = failure;
                }
                else
                {
                    connection.LastTransaction!.SaveFailure = failure;
                }

                try
                {
                    await session.SavepointAsync(static (_, _) => Task.CompletedTask, token);
                }
                catch (InvalidOperationException caught)
                {
                    observed = caught;
                }
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(ReferenceEquals(observed, failure)).IsTrue();
        await Assert.That(ReferenceEquals(error, failure)).IsFalse();
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
    }
}
