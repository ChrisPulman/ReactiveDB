// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks successful prepared batch execution within a relational session.</summary>
public sealed class RelationalBatchTests
{
    /// <summary>Batch command text.</summary>
    private const string BatchSql = "INSERT INTO t VALUES (@id,@value)";

    /// <summary>Identifier parameter name.</summary>
    private const string IdParameter = "@id";

    /// <summary>Value parameter name.</summary>
    private const string ValueParameter = "@value";

    /// <summary>Number of input rows.</summary>
    private const int RowCount = 3;

    /// <summary>Second input identifier.</summary>
    private const int SecondId = 2;

    /// <summary>Third input identifier.</summary>
    private const int ThirdId = 3;

    /// <summary>Commands issued in the reuse scenario.</summary>
    private const int CommandCount = 2;

    /// <summary>Rows affected by each provider execution.</summary>
    private const int AffectedRows = 7;

    /// <summary>Prepares once, binds each row, clears stale and null values, and retains the transaction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BatchReusesPreparedCommand()
    {
        var connection = new RecordingConnection { AffectedRows = AffectedRows };
        var database = new RelationalDatabase(() => connection);
        var configured = 0;
        var bound = 0;
        long executed = -1;
        await database.TransactionAsync(
            async (session, token) =>
        {
            executed = await session.ExecuteBatchAsync(
                command =>
                {
                    configured++;
                    Configure(command);
                },
                Rows((1, "first", true), (SecondId, null, false), (ThirdId, null, true)),
                (parameters, row) =>
                {
                    bound++;
                    parameters[IdParameter].Value = row.Id;
                    if (row.AssignValue)
                    {
                        parameters[ValueParameter].Value = row.Value;
                    }
                },
                token);
            _ = await session.ExecuteAsync(static command => command.CommandText = "after batch", null, token);
            },
            CancellationToken.None);

        await Assert.That(executed).IsEqualTo((long)RowCount);
        await Assert.That(configured).IsEqualTo(1);
        await Assert.That(bound).IsEqualTo(RowCount);
        await Assert.That(connection.Commands.Count).IsEqualTo(CommandCount);
        var batch = connection.Commands[0];
        await Assert.That(batch.CommandText).IsEqualTo(BatchSql);
        await Assert.That(batch.PrepareCount).IsEqualTo(1);
        await Assert.That(batch.Transaction).IsSameReferenceAs(connection.LastTransaction);
        await Assert.That(batch.ExecutionParameters.Count).IsEqualTo(RowCount);
        await Assert.That(batch.ExecutionParameters[0][0]).IsEqualTo(1);
        await Assert.That(batch.ExecutionParameters[0][1]).IsEqualTo("first");
        await Assert.That(batch.ExecutionParameters[1][0]).IsEqualTo(SecondId);
        await Assert.That(batch.ExecutionParameters[1][1]).IsSameReferenceAs(DBNull.Value);
        await Assert.That(batch.ExecutionParameters[2][0]).IsEqualTo(ThirdId);
        await Assert.That(batch.ExecutionParameters[2][1]).IsSameReferenceAs(DBNull.Value);
        await Assert.That(batch.Disposed).IsTrue();
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>An empty sequence prepares once but performs no binding or execution.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyBatch()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var configured = 0;
        var bound = 0;
        long executed = -1;
        await database.TransactionAsync(
            async (session, token) =>
        {
            executed = await session.ExecuteBatchAsync(
                command =>
                {
                    configured++;
                    Configure(command);
                },
                Rows(),
                (_, _) => bound++,
                token);
            },
            CancellationToken.None);
        await Assert.That(executed).IsEqualTo(0L);
        await Assert.That(configured).IsEqualTo(1);
        await Assert.That(bound).IsEqualTo(0);
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].PrepareCount).IsEqualTo(1);
        await Assert.That(connection.Commands[0].ExecutionParameters.Count).IsEqualTo(0);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }

    /// <summary>Configures reusable parameters for the batch command.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = BatchSql;
        var id = command.CreateParameter();
        id.ParameterName = IdParameter;
        _ = command.Parameters.Add(id);
        var value = command.CreateParameter();
        value.ParameterName = ValueParameter;
        _ = command.Parameters.Add(value);
    }

    /// <summary>Produces asynchronous input rows.</summary>
    /// <param name="rows">Rows to yield.</param>
    /// <returns>Asynchronous input sequence.</returns>
    private static async IAsyncEnumerable<(int Id, string? Value, bool AssignValue)> Rows(params (int Id, string? Value, bool AssignValue)[] rows)
    {
        foreach (var row in rows)
        {
            await Task.Yield();
            yield return row;
        }
    }
}
