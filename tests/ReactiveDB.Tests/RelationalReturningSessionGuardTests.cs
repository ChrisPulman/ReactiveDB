// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks returning-batch session arguments, cancellation and lifetime.</summary>
public sealed class RelationalReturningSessionGuardTests
{
    /// <summary>Command text used by the guard tests.</summary>
    private const string Statement = "SELECT 1";

    /// <summary>All required session arguments fail on await before creating a command.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullArgumentsAreRejectedOnAwait()
    {
        await using var connection = new RecordingConnection();
        var session = new RelationalSession(connection, null);
        var rows = Array.Empty<int>().ToAsyncEnumerable();
        var missingConfigure = session.ExecuteReturningBatchAsync(null!, rows, static (_, _) => { }, static (_, _) => { }, CancellationToken.None);
        var missingRows = session.ExecuteReturningBatchAsync<int>(static command => command.CommandText = Statement, null!, static (_, _) => { }, static (_, _) => { }, CancellationToken.None);
        var missingBind = session.ExecuteReturningBatchAsync(static command => command.CommandText = Statement, rows, null!, static (_, _) => { }, CancellationToken.None);
        var missingReceive = session.ExecuteReturningBatchAsync(static command => command.CommandText = Statement, rows, static (_, _) => { }, null!, CancellationToken.None);

        await Assert.That(async () => await missingConfigure).Throws<ArgumentNullException>();
        await Assert.That(async () => await missingRows).Throws<ArgumentNullException>();
        await Assert.That(async () => await missingBind).Throws<ArgumentNullException>();
        await Assert.That(async () => await missingReceive).Throws<ArgumentNullException>();
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
    }

    /// <summary>A canceled token stops the operation before the provider command is created.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledSessionDoesNotCreateCommand()
    {
        await using var connection = new RecordingConnection();
        var session = new RelationalSession(connection, null);
        var operation = session.ExecuteReturningBatchAsync(
            static command => command.CommandText = Statement,
            Array.Empty<int>().ToAsyncEnumerable(),
            static (_, _) => { },
            static (_, _) => { },
            new(canceled: true));
        await Assert.That(async () => await operation).Throws<OperationCanceledException>();
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
    }

    /// <summary>A session cannot start a returning batch after its transaction has ended.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpiredSessionRejectsReturningBatch()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        RelationalSession? expired = null;
        await database.TransactionAsync(
            (session, _) =>
            {
                expired = session;
                return Task.CompletedTask;
            }, CancellationToken.None);
        var configured = false;
        var operation = expired!.ExecuteReturningBatchAsync(
            command =>
            {
                configured = true;
                command.CommandText = Statement;
            },
            Array.Empty<int>().ToAsyncEnumerable(),
            static (_, _) => { },
            static (_, _) => { },
            CancellationToken.None);
        await Assert.That(async () => await operation).Throws<InvalidOperationException>();
        await Assert.That(configured).IsFalse();
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
    }
}
