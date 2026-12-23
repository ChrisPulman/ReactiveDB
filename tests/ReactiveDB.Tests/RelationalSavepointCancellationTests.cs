// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks savepoint cancellation boundaries and uncancellable cleanup.</summary>
public sealed class RelationalSavepointCancellationTests
{
    /// <summary>Pre-canceled savepoint work never invokes its callback and leaves the parent usable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledTokenDoesNotInvokeAction()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var called = false;
        await database.TransactionAsync(
            async (session, token) =>
            {
                await Assert.That(() => session.SavepointAsync(
                    (_, _) =>
                    {
                        called = true;
                        return Task.CompletedTask;
                    },
                    cancellation.Token)).Throws<OperationCanceledException>();
                _ = await session.ExecuteAsync(static command => command.CommandText = "after precancellation", null, token);
            },
            CancellationToken.None);
        await Assert.That(called).IsFalse();
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
    }

    /// <summary>Cancellation inside the callback restores and releases with independent uncancellable tokens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ActionCancellationCleansUpAndParentCommits()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        using var cancellation = new CancellationTokenSource();
        var called = false;
        await database.TransactionAsync(
            async (session, parentToken) =>
            {
                await Assert.That(() => session.SavepointAsync(
                    async (nested, token) =>
                    {
                        called = true;
                        await Assert.That(token).IsEqualTo(cancellation.Token);
                        _ = await nested.ExecuteAsync(static command => command.CommandText = "inside savepoint", null, token);
                        await cancellation.CancelAsync();
                        token.ThrowIfCancellationRequested();
                    },
                    cancellation.Token)).Throws<OperationCanceledException>();
                var transaction = connection.LastTransaction!;
                await Assert.That(transaction.SaveToken).IsEqualTo(cancellation.Token);
                await Assert.That(transaction.RestoreToken).IsEqualTo(CancellationToken.None);
                await Assert.That(transaction.ReleaseToken).IsEqualTo(CancellationToken.None);
                _ = await session.ExecuteAsync(static command => command.CommandText = "after restoration", null, parentToken);
            },
            CancellationToken.None);
        await Assert.That(called).IsTrue();
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
    }
}
