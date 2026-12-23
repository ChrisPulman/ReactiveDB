// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks prepared batches inside transaction savepoints.</summary>
public sealed class RelationalSavepointBatchTests
{
    /// <summary>Batch command text.</summary>
    private const string Insert = "insert";

    /// <summary>Bound parameter name.</summary>
    private const string Parameter = "@id";

    /// <summary>Recorded savepoint creation prefix.</summary>
    private const string SavePrefix = "Save:";

    /// <summary>Second value triggers the binding failure.</summary>
    private const int Second = 2;

    /// <summary>Expected number of commands in each scenario.</summary>
    private const int CommandCount = 2;

    /// <summary>Rows to execute inside a child session.</summary>
    private static readonly int[] Rows = [1, Second];

    /// <summary>A successful child batch releases the savepoint and leaves the parent usable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SuccessfulBatchReleasesSavepoint()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        RelationalSession? escaped = null;
        await database.TransactionAsync(
            async (session, token) =>
            {
                await session.SavepointAsync(
                    async (child, innerToken) =>
                    {
                        escaped = child;
                        var count = await RunBatchAsync(child, Rows, innerToken);
                        await Assert.That(count).IsEqualTo((long)Rows.Length);
                    },
                    token);
                await AssertExpiredAsync(escaped!, token);
                await Assert.That(await RunBatchAsync(session, [Second], token)).IsEqualTo(1L);
            },
            CancellationToken.None);

        await Assert.That(connection.Commands.Count).IsEqualTo(CommandCount);
        await CheckCommandAsync(connection, 0, Rows.Length);
        await CheckCommandAsync(connection, 1, 1);
        await Assert.That(connection.Commands[0].ExecutionParameters[0][0]).IsEqualTo(1);
        await Assert.That(connection.Commands[0].ExecutionParameters[1][0]).IsEqualTo(Second);
        await Assert.That(connection.Commands[1].ExecutionParameters[0][0]).IsEqualTo(Second);
        var saved = connection.Events.FindIndex(static item => item.StartsWith(SavePrefix, StringComparison.Ordinal));
        var released = connection.Events.FindIndex(static item => item.StartsWith("Release:", StringComparison.Ordinal));
        await Assert.That(saved >= 0 && released > saved).IsTrue();
        await Assert.That(connection.Events[released]["Release:".Length..]).IsEqualTo(connection.Events[saved][SavePrefix.Length..]);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
    }

    /// <summary>A later binding failure restores the savepoint and permits another parent batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BindFailureRestoresSavepoint()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        RelationalSession? escaped = null;
        await database.TransactionAsync(
            async (session, token) =>
            {
                await Assert.That(() => session.SavepointAsync(
                    async (child, innerToken) =>
                    {
                        escaped = child;
                        _ = await child.ExecuteBatchAsync(Configure, Rows.ToAsyncEnumerable(), BindOrFail, innerToken);
                    },
                    token)).Throws<InvalidOperationException>().WithMessage("bind failed");
                await AssertExpiredAsync(escaped!, token);
                await Assert.That(await RunBatchAsync(session, [Second], token)).IsEqualTo(1L);
            },
            CancellationToken.None);

        await Assert.That(connection.Commands.Count).IsEqualTo(CommandCount);
        await CheckCommandAsync(connection, 0, 1);
        await CheckCommandAsync(connection, 1, 1);
        await Assert.That(connection.Commands[0].ExecutionParameters[0][0]).IsEqualTo(1);
        await Assert.That(connection.Commands[1].ExecutionParameters[0][0]).IsEqualTo(Second);
        var saved = connection.Events.FindIndex(static item => item.StartsWith(SavePrefix, StringComparison.Ordinal));
        var restored = connection.Events.FindIndex(static item => item.StartsWith("Restore:", StringComparison.Ordinal));
        var parentExecution = connection.Events.FindLastIndex(static item => item == "ExecuteNonQuery");
        await Assert.That(saved >= 0 && restored > saved && parentExecution > restored).IsTrue();
        await Assert.That(connection.Events[restored]["Restore:".Length..]).IsEqualTo(connection.Events[saved][SavePrefix.Length..]);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
    }

    /// <summary>Configures a reusable command with one parameter.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = Insert;
        var parameter = command.CreateParameter();
        parameter.ParameterName = Parameter;
        _ = command.Parameters.Add(parameter);
    }

    /// <summary>Binds a row.</summary>
    /// <param name="parameters">Command parameters.</param>
    /// <param name="row">Input value.</param>
    private static void Bind(DbParameterCollection parameters, int row) => parameters[Parameter].Value = row;

    /// <summary>Fails after one completed execution.</summary>
    /// <param name="parameters">Command parameters.</param>
    /// <param name="row">Input value.</param>
    /// <exception cref="InvalidOperationException">The second input triggers a binding failure.</exception>
    private static void BindOrFail(DbParameterCollection parameters, int row)
    {
        if (row == Second)
        {
            throw new InvalidOperationException("bind failed");
        }

        Bind(parameters, row);
    }

    /// <summary>Executes a prepared batch.</summary>
    /// <param name="session">Session to use.</param>
    /// <param name="rows">Batch values.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Executed row count.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<long> RunBatchAsync(RelationalSession session, int[] rows, CancellationToken token) =>
        session.ExecuteBatchAsync(Configure, rows.ToAsyncEnumerable(), Bind, token);

    /// <summary>Confirms a child cannot execute a batch after its savepoint scope exits.</summary>
    /// <param name="child">Expired child session.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertExpiredAsync(RelationalSession child, CancellationToken token) =>
        await Assert.That(() => RunBatchAsync(child, Rows, token)).Throws<InvalidOperationException>();

    /// <summary>Checks preparation, execution count and transaction association.</summary>
    /// <param name="connection">Recording provider.</param>
    /// <param name="index">Command index.</param>
    /// <param name="executions">Expected execution count.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckCommandAsync(RecordingConnection connection, int index, int executions)
    {
        var command = connection.Commands[index];
        await Assert.That(command.PrepareCount).IsEqualTo(1);
        await Assert.That(command.ExecutionParameters.Count).IsEqualTo(executions);
        await Assert.That(command.Transaction).IsSameReferenceAs(connection.LastTransaction);
        await Assert.That(command.Disposed).IsTrue();
    }
}
