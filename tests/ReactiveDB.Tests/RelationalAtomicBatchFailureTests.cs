// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks atomic database-level batch failures and cleanup.</summary>
public sealed class RelationalAtomicBatchFailureTests
{
    /// <summary>Command used by the recording provider.</summary>
    private const string Insert = "insert";

    /// <summary>Input that triggers the second-row failure.</summary>
    private const int Second = 2;

    /// <summary>Rows used to exercise failures after a successful execution.</summary>
    private static readonly int[] Rows = [1, Second];

    /// <summary>Invalid arguments and pre-cancellation fail before the connection factory is invoked.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InvalidInputsDoNotOpenConnection()
    {
        var calls = 0;
        var database = new RelationalDatabase(() =>
        {
            calls++;
            return new RecordingConnection();
        });
        await Assert.That(() => database.ExecuteBatchAsync(null!, Rows.ToAsyncEnumerable(), static (_, _) => { }, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => database.ExecuteBatchAsync<int>(static command => command.CommandText = Insert, null!, static (_, _) => { }, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => database.ExecuteBatchAsync(static command => command.CommandText = Insert, Rows.ToAsyncEnumerable(), null!, CancellationToken.None)).Throws<ArgumentNullException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => database.ExecuteBatchAsync(
            static command => command.CommandText = Insert,
            Rows.ToAsyncEnumerable(),
            static (_, _) => { },
            cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(calls).IsEqualTo(0);
    }

    /// <summary>Binding the second row fails after one execution and rolls back the transaction.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BindingFailureRollsBackEarlierExecution()
    {
        var failure = new InvalidOperationException("bind failure");
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var error = await Assert.That(() => database.ExecuteBatchAsync(
            static command => command.CommandText = Insert,
            Rows.ToAsyncEnumerable(),
            (_, row) =>
            {
                if (row == Second)
                {
                    throw failure;
                }
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(error).IsSameReferenceAs(failure);
        await AssertRolledBackAsync(connection);
    }

    /// <summary>Cancellation while obtaining a later source row rolls back using an uncanceled token.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SourceCancellationRollsBackEarlierExecution()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        using var cancellation = new CancellationTokenSource();
        await Assert.That(() => database.ExecuteBatchAsync(
            static command => command.CommandText = Insert,
            CancelAfterFirst(cancellation),
            static (_, _) => { },
            cancellation.Token)).Throws<OperationCanceledException>();
        await AssertRolledBackAsync(connection);
    }

    /// <summary>Preserves both the binding failure and rollback failure in the aggregate exception.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RollbackFailurePreservesBothExceptions()
    {
        var failure = new InvalidOperationException("bind failure");
        var rollbackFailure = new DataException("rollback failure");
        var connection = new RecordingConnection { RollbackFailure = rollbackFailure };
        var database = new RelationalDatabase(() => connection);
        var error = await Assert.That(() => database.ExecuteBatchAsync(
            static command => command.CommandText = Insert,
            Rows.ToAsyncEnumerable(),
            (_, row) =>
            {
                if (row == Second)
                {
                    throw failure;
                }
            },
            CancellationToken.None)).Throws<AggregateException>();
        const int failures = 2;
        await Assert.That(error!.InnerExceptions.Count).IsEqualTo(failures);
        await Assert.That(error.InnerExceptions[0]).IsSameReferenceAs(failure);
        await Assert.That(error.InnerExceptions[1]).IsSameReferenceAs(rollbackFailure);
        await Assert.That(connection.Commands[0].ExecutionParameters.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.LastTransaction!.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.RollbackToken.CanBeCanceled).IsFalse();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Yields one row before canceling source enumeration.</summary>
    /// <param name="source">Cancellation source shared with the operation.</param>
    /// <param name="token">Enumerator cancellation token.</param>
    /// <returns>Asynchronous input rows.</returns>
    private static async IAsyncEnumerable<int> CancelAfterFirst(CancellationTokenSource source, [EnumeratorCancellation] CancellationToken token = default)
    {
        yield return 1;
        await source.CancelAsync();
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Checks one command ran, rollback succeeded and owned resources closed.</summary>
    /// <param name="connection">Provider connection.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    private static async Task AssertRolledBackAsync(RecordingConnection connection)
    {
        await Assert.That(connection.Commands[0].ExecutionParameters.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.RollbackToken.CanBeCanceled).IsFalse();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }
}
