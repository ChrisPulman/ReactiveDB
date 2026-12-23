// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks savepoint recovery failures and parent transaction poisoning.</summary>
public sealed class RelationalSavepointRestoreTests
{
    /// <summary>Preserves action and provider failures when restoring or releasing a savepoint fails.</summary>
    /// <param name="restoreFailure">Whether restoration fails instead of the subsequent release.</param>
    /// <param name="caught">Whether the parent catches the aggregate and tries to finish normally.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    [Arguments(false, true)]
    public async Task RecoveryFailureCannotCommitParent(bool restoreFailure, bool caught)
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var original = new IOException("action failed");
        var provider = new DataException("provider recovery failed");
        AggregateException? observed = null;
        var operation = database.TransactionAsync(
            async (session, token) =>
            {
                try
                {
                    await session.SavepointAsync(
                        (_, _) =>
                        {
                            if (restoreFailure)
                            {
                                connection.LastTransaction!.RestoreFailure = provider;
                            }
                            else
                            {
                                connection.LastTransaction!.ReleaseFailure = provider;
                            }

                            return Task.FromException(original);
                        },
                        token);
                }
                catch (AggregateException error)
                {
                    observed = error;
                    if (!caught)
                    {
                        throw;
                    }
                }
            },
            CancellationToken.None);
        if (caught)
        {
            await Assert.That(async () => await operation).Throws<InvalidOperationException>();
        }
        else
        {
            await Assert.That(async () => await operation).Throws<AggregateException>();
        }

        await Assert.That(observed).IsNotNull();
        const int failureCount = 2;
        await Assert.That(observed!.InnerExceptions.Count).IsEqualTo(failureCount);
        await Assert.That(observed.InnerExceptions[0]).IsSameReferenceAs(original);
        await Assert.That(observed.InnerExceptions[1]).IsSameReferenceAs(provider);
        await Assert.That(connection.LastTransaction!.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }
}
