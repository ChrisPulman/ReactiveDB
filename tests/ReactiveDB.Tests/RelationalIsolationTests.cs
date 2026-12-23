// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks transaction isolation forwarding and argument validation.</summary>
public sealed class RelationalIsolationTests
{
    /// <summary>Undefined isolation enum value.</summary>
    private const int InvalidIsolation = int.MaxValue;

    /// <summary>Passes explicit isolation unchanged to the provider transaction.</summary>
    /// <param name="isolation">Requested provider isolation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(IsolationLevel.Unspecified)]
    [Arguments(IsolationLevel.Chaos)]
    [Arguments(IsolationLevel.ReadUncommitted)]
    [Arguments(IsolationLevel.ReadCommitted)]
    [Arguments(IsolationLevel.RepeatableRead)]
    [Arguments(IsolationLevel.Serializable)]
    [Arguments(IsolationLevel.Snapshot)]
    public async Task ExplicitIsolation(IsolationLevel isolation)
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            isolation,
            static async (session, token) =>
            {
                _ = await session.ExecuteAsync(static command => command.CommandText = "isolation", null, token);
            },
            CancellationToken.None);
        await Assert.That(connection.LastTransaction!.IsolationLevel).IsEqualTo(isolation);
        await Assert.That(connection.LastTransaction.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Transaction).IsSameReferenceAs(connection.LastTransaction);
    }

    /// <summary>Retains provider-default isolation for the original overload.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DefaultIsolation()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(static (_, _) => Task.CompletedTask, CancellationToken.None);
        await Assert.That(connection.LastTransaction!.IsolationLevel).IsEqualTo(IsolationLevel.Unspecified);
        await Assert.That(connection.LastTransaction.Committed).IsTrue();
    }

    /// <summary>Rejects invalid isolation and null callbacks before obtaining a connection.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InvalidArgumentsDoNotOpenConnection()
    {
        var created = false;
        var database = new RelationalDatabase(() =>
        {
            created = true;
            return new RecordingConnection();
        });
        await Assert.That(() => database.TransactionAsync((IsolationLevel)InvalidIsolation, static (_, _) => Task.CompletedTask, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => database.TransactionAsync(IsolationLevel.Serializable, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => database.TransactionAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(created).IsFalse();
    }

    /// <summary>Honors pre-cancellation without opening a provider connection or invoking the action.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PreCanceledTransaction()
    {
        var created = false;
        var invoked = false;
        var database = new RelationalDatabase(() =>
        {
            created = true;
            return new RecordingConnection();
        });
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => database.TransactionAsync(
            IsolationLevel.ReadCommitted,
            (_, _) =>
            {
                invoked = true;
                return Task.CompletedTask;
            },
            cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(created).IsFalse();
        await Assert.That(invoked).IsFalse();
    }
}
