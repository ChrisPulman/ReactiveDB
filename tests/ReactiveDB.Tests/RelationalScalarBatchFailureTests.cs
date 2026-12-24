// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks scalar batch failures, rollback and owned resource cleanup.</summary>
public sealed class RelationalScalarBatchFailureTests
{
    /// <summary>Command text used by the recording provider.</summary>
    private const string CommandText = "insert returning";

    /// <summary>Message of the injected rollback failure.</summary>
    private const string RollbackMessage = "rollback failed";

    /// <summary>The second input and failure execution.</summary>
    private const int Second = 2;

    /// <summary>Expected number of exceptions after rollback failure.</summary>
    private const int ExceptionCount = 2;

    /// <summary>Provider value returned for each input.</summary>
    private const int ReturnedValue = 17;

    /// <summary>Inputs include a row that must not run after an execution or callback failure.</summary>
    private static readonly int[] Inputs = [1, Second, 3];

    /// <summary>A provider failure on the second execution closes the first reader and rolls back.</summary>
    /// <param name="rollbackFails">Whether rollback also fails.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ProviderFailureCleansUp(bool rollbackFails)
    {
        var failure = new DataException("provider failed");
        var rollbackFailure = new DataException(RollbackMessage);
        var connection = Connection(rollbackFails ? rollbackFailure : null);
        var database = new RelationalDatabase(() => connection);
        var executions = 0;
        var callbacks = 0;
        var priorClosed = false;
        DbDataReader? firstReader = null;
        connection.ReaderFactory = _ =>
        {
            executions++;
            if (executions == Second)
            {
                priorClosed = firstReader!.IsClosed;
                throw failure;
            }

            firstReader = connection.Results.CreateDataReader();
            return firstReader;
        };
        await AssertFailureAsync(
            () => database.ExecuteScalarBatchAsync(
                static command => command.CommandText = CommandText,
                Inputs.ToAsyncEnumerable(),
                static (_, _) => { },
                (_, _) => callbacks++,
                CancellationToken.None),
            failure,
            rollbackFailure,
            rollbackFails);
        await Assert.That(executions).IsEqualTo(Second);
        await Assert.That(callbacks).IsEqualTo(1);
        await Assert.That(priorClosed).IsTrue();
        await Assert.That(firstReader!.IsClosed).IsTrue();
        await AssertCleanupAsync(connection, rollbackFails);
    }

    /// <summary>A callback failure stops later inputs and retains both exceptions if rollback fails.</summary>
    /// <param name="rollbackFails">Whether rollback also fails.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CallbackFailureCleansUp(bool rollbackFails)
    {
        var failure = new DataException("callback failed");
        var rollbackFailure = new DataException(RollbackMessage);
        var connection = Connection(rollbackFails ? rollbackFailure : null);
        var database = new RelationalDatabase(() => connection);
        var readers = new List<DbDataReader>();
        connection.ReaderFactory = _ =>
        {
            var reader = connection.Results.CreateDataReader();
            readers.Add(reader);
            return reader;
        };
        var callbacks = 0;
        var values = new List<object?>();
        await AssertFailureAsync(
            () => database.ExecuteScalarBatchAsync(
                static command => command.CommandText = CommandText,
                Inputs.ToAsyncEnumerable(),
                static (_, _) => { },
                (input, scalar) =>
                {
                    callbacks++;
                    values.Add(scalar.Value);
                    if (input == Second)
                    {
                        throw failure;
                    }
                },
                CancellationToken.None),
            failure,
            rollbackFailure,
            rollbackFails);
        await Assert.That(callbacks).IsEqualTo(Second);
        await Assert.That(readers.Count).IsEqualTo(Second);
        await Assert.That(values[0]).IsEqualTo(ReturnedValue);
        await Assert.That(values[1]).IsEqualTo(ReturnedValue);
        foreach (var reader in readers)
        {
            await Assert.That(reader.IsClosed).IsTrue();
        }

        await AssertCleanupAsync(connection, rollbackFails);
    }

    /// <summary>A commit failure rolls back after all results and preserves rollback errors.</summary>
    /// <param name="rollbackFails">Whether rollback also fails.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CommitFailureCleansUp(bool rollbackFails)
    {
        var failure = new DataException("commit failed");
        var rollbackFailure = new DataException(RollbackMessage);
        var connection = Connection(rollbackFails ? rollbackFailure : null);
        connection.CommitFailure = failure;
        var database = new RelationalDatabase(() => connection);
        var callbacks = 0;
        await AssertFailureAsync(
            () => database.ExecuteScalarBatchAsync(
                static command => command.CommandText = CommandText,
                Inputs.ToAsyncEnumerable(),
                static (_, _) => { },
                (_, _) => callbacks++,
                CancellationToken.None),
            failure,
            rollbackFailure,
            rollbackFails);
        await Assert.That(callbacks).IsEqualTo(Inputs.Length);
        await Assert.That(connection.Events.IndexOf("Commit")).IsLessThan(connection.Events.IndexOf("Rollback"));
        await AssertCleanupAsync(connection, rollbackFails);
    }

    /// <summary>Creates a provider returning one scalar value for each execution.</summary>
    /// <param name="rollbackFailure">Optional rollback error.</param>
    /// <returns>Recording connection.</returns>
    private static RecordingConnection Connection(Exception? rollbackFailure)
    {
        var connection = new RecordingConnection { RollbackFailure = rollbackFailure };
        _ = connection.Results.Columns.Add("value", typeof(int));
        _ = connection.Results.Rows.Add(ReturnedValue);
        return connection;
    }

    /// <summary>Checks original failure identity and optional rollback failure aggregation.</summary>
    /// <param name="operation">Batch operation.</param>
    /// <param name="failure">Original provider, callback, or commit failure.</param>
    /// <param name="rollbackFailure">Injected rollback failure.</param>
    /// <param name="rollbackFails">Whether rollback fails.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertFailureAsync(Func<Task<long>> operation, Exception failure, Exception rollbackFailure, bool rollbackFails)
    {
        if (rollbackFails)
        {
            var aggregate = await Assert.That(operation).Throws<AggregateException>();
            await Assert.That(aggregate!.InnerExceptions.Count).IsEqualTo(ExceptionCount);
            await Assert.That(aggregate.InnerExceptions[0]).IsSameReferenceAs(failure);
            await Assert.That(aggregate.InnerExceptions[1]).IsSameReferenceAs(rollbackFailure);
        }
        else
        {
            var error = await Assert.That(operation).Throws<DataException>();
            await Assert.That(error).IsSameReferenceAs(failure);
        }
    }

    /// <summary>Checks disposal order and the uncancelled rollback attempt.</summary>
    /// <param name="connection">Owned recording connection.</param>
    /// <param name="rollbackFails">Whether rollback fails.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertCleanupAsync(RecordingConnection connection, bool rollbackFails)
    {
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].PrepareCount).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.LastTransaction!.RolledBack).IsEqualTo(!rollbackFails);
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.RollbackToken.CanBeCanceled).IsFalse();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
        var commandDispose = connection.Events.IndexOf("DisposeCommand");
        var rollback = connection.Events.IndexOf("Rollback");
        var transactionDispose = connection.Events.IndexOf("DisposeTransaction");
        var connectionDispose = connection.Events.IndexOf("DisposeConnection");
        await Assert.That(commandDispose >= 0 && commandDispose < rollback
            && rollback < transactionDispose && transactionDispose < connectionDispose).IsTrue();
    }
}
