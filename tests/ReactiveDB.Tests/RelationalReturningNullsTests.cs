// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks empty inputs and reusable parameter null handling for returning batches.</summary>
public sealed class RelationalReturningNullsTests
{
    /// <summary>Reusable provider parameter name.</summary>
    private const string Parameter = "@value";

    /// <summary>First non-null parameter and result value.</summary>
    private const string First = "first";

    /// <summary>Final non-null parameter and result value.</summary>
    private const string Last = "last";

    /// <summary>Inputs include an omitted parameter, CLR null and explicit database null.</summary>
    private static readonly Input[] Inputs = [new(true, First), new(false, null), new(true, null), new(true, DBNull.Value), new(true, Last)];

    /// <summary>Empty asynchronous input prepares the command once without binding or executing.</summary>
    /// <param name="transactional">Whether to invoke through a transaction session.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EmptyInput_PreparesWithoutExecuting(bool transactional)
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var bound = 0;
        var received = 0;
        var count = await RunAsync(database, transactional, Array.Empty<Input>().ToAsyncEnumerable(), (_, _) => bound++, (_, _) => received++);
        await Assert.That(count).IsEqualTo(0L);
        await Assert.That(bound).IsEqualTo(0);
        await Assert.That(received).IsEqualTo(0);
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].PrepareCount).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Reader).IsNull();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Each parameter is reset before binding, with CLR null normalized to database null and returned as a null field.</summary>
    /// <param name="transactional">Whether to invoke through a transaction session.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task OmittedAndNullParameters_DoNotCarryPreviousValue(bool transactional)
    {
        var connection = new RecordingConnection();
        List<object?> parameters = [];
        connection.ReaderFactory = command =>
        {
            var value = command.Parameters[Parameter].Value;
            parameters.Add(value);
            var results = new DataTable();
            _ = results.Columns.Add("result", typeof(string));
            _ = results.Rows.Add(value ?? DBNull.Value);
            return results.CreateDataReader();
        };
        var database = new RelationalDatabase(() => connection);
        List<object?> received = [];
        List<bool> providerNulls = [];
        var count = await RunAsync(
            database,
            transactional,
            Inputs.ToAsyncEnumerable(),
            static (bound, input) =>
            {
                if (input.Assign)
                {
                    bound[Parameter].Value = input.Value;
                }
            },
            (_, record) =>
            {
                providerNulls.Add(record.GetValue(0) is DBNull);
                received.Add(record.IsDBNull(0) ? null : record.GetString(0));
            });
        await Assert.That(count).IsEqualTo((long)Inputs.Length);
        await Assert.That(parameters.Count).IsEqualTo(Inputs.Length);
        await Assert.That(received.Count).IsEqualTo(Inputs.Length);
        await Assert.That(parameters[0]).IsEqualTo(First);
        await Assert.That(received[0]).IsEqualTo(First);
        const int last = 4;
        for (var index = 1; index < last; index++)
        {
            await Assert.That(parameters[index]).IsSameReferenceAs(DBNull.Value);
            await Assert.That(providerNulls[index]).IsTrue();
            await Assert.That(received[index]).IsNull();
        }

        await Assert.That(parameters[last]).IsEqualTo(Last);
        await Assert.That(received[last]).IsEqualTo(Last);
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].PrepareCount).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Runs the same returning batch through either database or session APIs.</summary>
    /// <param name="database">Relational facade.</param>
    /// <param name="transactional">Whether to execute within a transaction.</param>
    /// <param name="rows">Input records.</param>
    /// <param name="bind">Parameter binder.</param>
    /// <param name="receive">Synchronous returned-row callback.</param>
    /// <returns>Number of input commands executed.</returns>
    private static async Task<long> RunAsync(
        RelationalDatabase database,
        bool transactional,
        IAsyncEnumerable<Input> rows,
        Action<DbParameterCollection, Input> bind,
        Action<Input, IDataRecord> receive)
    {
        if (!transactional)
        {
            return await database.ExecuteReturningBatchAsync(Configure, rows, bind, receive, CancellationToken.None);
        }

        long count = -1;
        await database.TransactionAsync(
            async (session, token) =>
            {
                count = await session.ExecuteReturningBatchAsync(Configure, rows, bind, receive, token);
            }, CancellationToken.None);
        return count;
    }

    /// <summary>Configures one reusable provider parameter.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = "INSERT RETURNING value";
        var parameter = command.CreateParameter();
        parameter.ParameterName = Parameter;
        _ = command.Parameters.Add(parameter);
    }

    /// <summary>An input row with optional parameter assignment.</summary>
    /// <param name="Assign">Whether to assign a value.</param>
    /// <param name="Value">Parameter value.</param>
    private sealed record Input(bool Assign, object? Value);
}
