// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks savepoint argument, session lifetime and provider capability guards.</summary>
public sealed class RelationalSavepointGuardTests
{
    /// <summary>Rejects a missing callback in an active transaction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullCallbackIsRejected()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                await Assert.That(async () => await session.SavepointAsync(null!, token)).Throws<ArgumentNullException>();
            },
            CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }

    /// <summary>Rejects a savepoint after its transaction callback has returned.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpiredSessionIsRejected()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        RelationalSession? escaped = null;
        await database.TransactionAsync(
            (session, _) =>
            {
                escaped = session;
                return Task.CompletedTask;
            },
            CancellationToken.None);
        var invoked = false;
        await Assert.That(async () => await escaped!.SavepointAsync(
            (_, _) =>
            {
                invoked = true;
                return Task.CompletedTask;
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(invoked).IsFalse();
    }

    /// <summary>Rejects a session that does not own a transaction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TransactionIsRequired()
    {
        await using var connection = new RecordingConnection();
        var session = new RelationalSession(connection, null);
        var invoked = false;
        await Assert.That(async () => await session.SavepointAsync(
            (_, _) =>
            {
                invoked = true;
                return Task.CompletedTask;
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(invoked).IsFalse();
    }

    /// <summary>Rejects providers without savepoint support before invoking the callback.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProviderMustSupportSavepoints()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var invoked = false;
        await database.TransactionAsync(
            async (session, token) =>
            {
                connection.LastTransaction!.SavepointsEnabled = false;
                await Assert.That(async () => await session.SavepointAsync(
                    (_, _) =>
                    {
                        invoked = true;
                        return Task.CompletedTask;
                    },
                    token)).Throws<NotSupportedException>();
            },
            CancellationToken.None);
        await Assert.That(invoked).IsFalse();
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }
}
