// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation while receiving batch-returned records.</summary>
public sealed class RelationalReturningCancellationTests
{
    /// <summary>Second input row.</summary>
    private const int SecondInput = 2;

    /// <summary>First returned value.</summary>
    private const int FirstValue = 11;

    /// <summary>Second returned value.</summary>
    private const int SecondValue = 22;

    /// <summary>Prepared parameter name.</summary>
    private const string Parameter = "@id";

    /// <summary>Input rows for the batch.</summary>
    private static readonly int[] Inputs = [1, SecondInput];

    /// <summary>Cancellation from a receiver stops before later result rows and rolls back the transaction.</summary>
    /// <param name="session">Whether the operation is run within an explicit transaction session.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancelDuringReceive(bool session)
    {
        var table = new DataTable();
        _ = table.Columns.Add("value", typeof(int));
        _ = table.Rows.Add(FirstValue);
        _ = table.Rows.Add(SecondValue);
        var connection = new RecordingConnection { Results = table };
        var database = new RelationalDatabase(() => connection);
        using var cancellation = new CancellationTokenSource();
        var bound = 0;
        var received = 0;
        var inputSeen = 0;
        var valueSeen = 0;
        DbDataReader? reader = null;
        void Bind(DbParameterCollection parameters, int input)
        {
            bound++;
            parameters[Parameter].Value = input;
        }

        void Receive(int input, IDataRecord record)
        {
            received++;
            inputSeen = input;
            valueSeen = record.GetInt32(0);
            reader = (DbDataReader)record;
            cancellation.Cancel();
        }

        if (session)
        {
            await Assert.That(async () => await database.TransactionAsync(
                async (scope, token) => { _ = await scope.ExecuteReturningBatchAsync(Configure, Inputs.ToAsyncEnumerable(), Bind, Receive, token); },
                cancellation.Token)).Throws<OperationCanceledException>();
        }
        else
        {
            await Assert.That(async () => await database.ExecuteReturningBatchAsync(
                Configure,
                Inputs.ToAsyncEnumerable(),
                Bind,
                Receive,
                cancellation.Token)).Throws<OperationCanceledException>();
        }

        await Assert.That(bound).IsEqualTo(1);
        await Assert.That(received).IsEqualTo(1);
        await Assert.That(inputSeen).IsEqualTo(1);
        await Assert.That(valueSeen).IsEqualTo(FirstValue);
        await AssertCleanupAsync(connection, reader);
    }

    /// <summary>Checks reader, command and transaction cleanup after cancellation.</summary>
    /// <param name="connection">Recorded connection.</param>
    /// <param name="reader">Reader observed by the receiver.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertCleanupAsync(RecordingConnection connection, DbDataReader? reader)
    {
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        var command = connection.Commands[0];
        await Assert.That(command.PrepareCount).IsEqualTo(1);
        await Assert.That(command.Reader).IsSameReferenceAs(reader);
        await Assert.That(reader!.IsClosed).IsTrue();
        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(connection.LastTransaction!.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.RollbackToken.CanBeCanceled).IsFalse();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Creates the prepared command and its reusable input parameter.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = "UPDATE t SET value = @id RETURNING value";
        var parameter = command.CreateParameter();
        parameter.ParameterName = Parameter;
        _ = command.Parameters.Add(parameter);
    }
}
