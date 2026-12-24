// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation around scalar provider execution and callback delivery.</summary>
public sealed class RelationalScalarCancellationTests
{
    /// <summary>Second batch input.</summary>
    private const int SecondInput = 2;

    /// <summary>Returned data column name.</summary>
    private const string ValueColumn = "value";

    /// <summary>Command text for the recording provider.</summary>
    private const string ScalarCommand = "scalar";

    /// <summary>Inputs for cancellation checks.</summary>
    private static readonly int[] Inputs = [1, SecondInput];

    /// <summary>Pre-cancellation avoids connection creation and all callbacks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledOperationsDoNotOpenConnections()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var connections = 0;
        var callbacks = 0;
        var database = new RelationalDatabase(() =>
        {
            connections++;
            return new RecordingConnection();
        });
        await Assert.That(() => database.ExecuteScalarAsync(
            _ => callbacks++,
            null,
            cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => database.ExecuteScalarBatchAsync(
            _ => callbacks++,
            Inputs.ToAsyncEnumerable(),
            (_, _) => callbacks++,
            (_, _) => callbacks++,
            cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(connections).IsEqualTo(0);
        await Assert.That(callbacks).IsEqualTo(0);
    }

    /// <summary>Cancellation during an individual scalar execution is observed after the provider returns.</summary>
    /// <param name="sessionApi">Whether to use an explicit transaction session.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SingleScalarProviderCancellation(bool sessionApi)
    {
        using var cancellation = new CancellationTokenSource();
        using var table = new DataTable();
        _ = table.Columns.Add(ValueColumn, typeof(int));
        _ = table.Rows.Add(1);
        var executions = 0;
        DbDataReader OpenReader(RecordingCommand _)
        {
            executions++;
            cancellation.Cancel();
            return table.CreateDataReader();
        }

        var connection = new RecordingConnection { ReaderFactory = OpenReader };
        var database = new RelationalDatabase(() => connection);
        if (sessionApi)
        {
            await Assert.That(() => database.TransactionAsync(
                static (session, token) => session.ExecuteScalarAsync(static command => command.CommandText = ScalarCommand, null, token),
                cancellation.Token)).Throws<OperationCanceledException>();
            await AssertRollbackAsync(connection);
        }
        else
        {
            await Assert.That(() => database.ExecuteScalarAsync(
                static command => command.CommandText = ScalarCommand,
                null,
                cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(connection.Commands[0].Disposed).IsTrue();
            await Assert.That(connection.Disposed).IsTrue();
        }

        await Assert.That(executions).IsEqualTo(1);
    }

    /// <summary>Cancellation during provider execution prevents result delivery and rolls back.</summary>
    /// <param name="sessionApi">Whether to use an explicit transaction session.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ProviderCancellationStopsBeforeReceive(bool sessionApi)
    {
        using var cancellation = new CancellationTokenSource();
        using var table = new DataTable();
        _ = table.Columns.Add(ValueColumn, typeof(int));
        _ = table.Rows.Add(1);
        var executions = 0;
        var bound = 0;
        var received = 0;
        DbDataReader OpenReader(RecordingCommand _)
        {
            executions++;
            cancellation.Cancel();
            return table.CreateDataReader();
        }

        var connection = new RecordingConnection { ReaderFactory = OpenReader };
        var database = new RelationalDatabase(() => connection);
        if (sessionApi)
        {
            await Assert.That(() => database.TransactionAsync(
                (session, token) => session.ExecuteScalarBatchAsync(
                    static command => command.CommandText = ScalarCommand,
                    Inputs.ToAsyncEnumerable(),
                    (_, _) => bound++,
                    (_, _) => received++,
                    token),
                cancellation.Token)).Throws<OperationCanceledException>();
        }
        else
        {
            await Assert.That(() => database.ExecuteScalarBatchAsync(
                static command => command.CommandText = ScalarCommand,
                Inputs.ToAsyncEnumerable(),
                (_, _) => bound++,
                (_, _) => received++,
                cancellation.Token)).Throws<OperationCanceledException>();
        }

        await Assert.That(executions).IsEqualTo(1);
        await Assert.That(bound).IsEqualTo(1);
        await Assert.That(received).IsEqualTo(0);
        await AssertRollbackAsync(connection);
    }

    /// <summary>Cancellation from a receiver prevents the next input and rolls back.</summary>
    /// <param name="sessionApi">Whether to use an explicit transaction session.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReceiveCancellationStopsBeforeNextInput(bool sessionApi)
    {
        using var cancellation = new CancellationTokenSource();
        using var table = new DataTable();
        _ = table.Columns.Add(ValueColumn, typeof(int));
        _ = table.Rows.Add(1);
        var connection = new RecordingConnection { Results = table };
        var database = new RelationalDatabase(() => connection);
        var bound = 0;
        var received = 0;
        Action<int, RelationalScalar> receive = (_, _) =>
        {
            received++;
            cancellation.Cancel();
        };

        if (sessionApi)
        {
            await Assert.That(() => database.TransactionAsync(
                (session, token) => session.ExecuteScalarBatchAsync(
                    static command => command.CommandText = ScalarCommand,
                    Inputs.ToAsyncEnumerable(),
                    (_, _) => bound++,
                    receive,
                    token),
                cancellation.Token)).Throws<OperationCanceledException>();
        }
        else
        {
            await Assert.That(() => database.ExecuteScalarBatchAsync(
                static command => command.CommandText = ScalarCommand,
                Inputs.ToAsyncEnumerable(),
                (_, _) => bound++,
                receive,
                cancellation.Token)).Throws<OperationCanceledException>();
        }

        await Assert.That(bound).IsEqualTo(1);
        await Assert.That(received).IsEqualTo(1);
        var executions = 0;
        foreach (var item in connection.Events)
        {
            if (item == "ExecuteReader")
            {
                executions++;
            }
        }

        await Assert.That(executions).IsEqualTo(1);
        await AssertRollbackAsync(connection);
    }

    /// <summary>Checks cleanup after a canceled transactional batch.</summary>
    /// <param name="connection">Recording provider connection.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertRollbackAsync(RecordingConnection connection)
    {
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.RollbackToken.CanBeCanceled).IsFalse();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }
}
