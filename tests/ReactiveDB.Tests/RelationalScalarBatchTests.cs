// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks successful scalar batches and input correlation.</summary>
public sealed class RelationalScalarBatchTests
{
    /// <summary>Identifier parameter.</summary>
    private const string IdParameter = "@id";

    /// <summary>Optional text parameter.</summary>
    private const string TextParameter = "@text";

    /// <summary>First input identifier.</summary>
    private const int First = 10;

    /// <summary>Input producing database null.</summary>
    private const int Second = 20;

    /// <summary>Input producing no row.</summary>
    private const int Third = 30;

    /// <summary>First scalar result.</summary>
    private const int ScalarValue = 42;

    /// <summary>Number of input records.</summary>
    private const int InputCount = 3;

    /// <summary>First optional text parameter value.</summary>
    private const string InitialText = "first";

    /// <summary>Input order used by the scalar batch.</summary>
    private static readonly int[] Inputs = [First, Second, Third];

    /// <summary>Prepares once, resets parameters and correlates each scalar with its input.</summary>
    /// <param name="session">Whether to use an explicit transaction session.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReturnsValueNullAndNoRow(bool session)
    {
        var seen = new List<(int Id, object? Text)>();
        var readers = new List<DataTableReader>();
        var connection = new RecordingConnection { ReaderFactory = command => CreateReader(command, seen, readers) };
        var database = new RelationalDatabase(() => connection);
        var parameters = new List<DbParameter>();
        var received = new List<(int Input, RelationalScalar Scalar)>();
        var count = await RunAsync(
            database,
            session,
            Inputs.ToAsyncEnumerable(),
            (values, input) =>
            {
                parameters.Add(values[IdParameter]);
                values[IdParameter].Value = input;
                if (input == First)
                {
                    values[TextParameter].Value = InitialText;
                }
                else if (input == Third)
                {
                    values[TextParameter].Value = null;
                }
            },
            (input, result) => received.Add((input, result)));

        await Assert.That(count).IsEqualTo((long)InputCount);
        await CheckResultsAsync(received, seen);
        await Assert.That(parameters.Count).IsEqualTo(InputCount);
        await Assert.That(parameters[0]).IsSameReferenceAs(parameters[1]);
        await Assert.That(parameters[0]).IsSameReferenceAs(parameters[2]);
        foreach (var reader in readers)
        {
            await Assert.That(reader.IsClosed).IsTrue();
        }

        await CheckCommitAsync(connection, InputCount);
    }

    /// <summary>Empty input prepares and commits without binding, receiving or executing.</summary>
    /// <param name="session">Whether to use an explicit transaction session.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EmptyInputCommits(bool session)
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var bound = 0;
        var received = 0;
        var count = await RunAsync(database, session, AsyncEnumerable.Empty<int>(), (_, _) => bound++, (_, _) => received++);
        await Assert.That(count).IsEqualTo(0L);
        await Assert.That(bound).IsEqualTo(0);
        await Assert.That(received).IsEqualTo(0);
        await CheckCommitAsync(connection, 0);
    }

    /// <summary>Checks callback ordering, missing and null states, and parameter reset.</summary>
    /// <param name="received">Scalar callback results.</param>
    /// <param name="seen">Values observed by the provider.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckResultsAsync(List<(int Input, RelationalScalar Scalar)> received, List<(int Id, object? Text)> seen)
    {
        await Assert.That(received.Count).IsEqualTo(InputCount);
        await Assert.That(seen.Count).IsEqualTo(InputCount);
        await Assert.That(seen[0]).IsEqualTo((First, (object?)InitialText));
        await Assert.That(seen[1].Id).IsEqualTo(Second);
        await Assert.That(seen[1].Text).IsSameReferenceAs(DBNull.Value);
        await Assert.That(seen[2].Id).IsEqualTo(Third);
        await Assert.That(seen[2].Text).IsSameReferenceAs(DBNull.Value);
        await Assert.That(received[0].Input).IsEqualTo(First);
        await Assert.That(received[0].Scalar.HasRow).IsTrue();
        await Assert.That(received[0].Scalar.IsNull).IsFalse();
        await Assert.That((int)received[0].Scalar.Value!).IsEqualTo(ScalarValue);
        await Assert.That(received[1].Input).IsEqualTo(Second);
        await Assert.That(received[1].Scalar.HasRow).IsTrue();
        await Assert.That(received[1].Scalar.IsNull).IsTrue();
        await Assert.That(received[1].Scalar.Value).IsNull();
        await Assert.That(received[2].Input).IsEqualTo(Third);
        await Assert.That(received[2].Scalar.HasRow).IsFalse();
        await Assert.That(received[2].Scalar.IsNull).IsFalse();
        await Assert.That(received[2].Scalar.Value).IsNull();
    }

    /// <summary>Checks one prepared command, execution count and transaction cleanup.</summary>
    /// <param name="connection">Recording provider connection.</param>
    /// <param name="executions">Expected number of scalar executions.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckCommitAsync(RecordingConnection connection, int executions)
    {
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        var command = connection.Commands[0];
        await Assert.That(command.PrepareCount).IsEqualTo(1);
        await Assert.That(command.Transaction).IsSameReferenceAs(connection.LastTransaction);
        await Assert.That(command.Disposed).IsTrue();
        var readerCalls = 0;
        foreach (var item in connection.Events)
        {
            if (item == "ExecuteReader")
            {
                readerCalls++;
            }
        }

        await Assert.That(readerCalls).IsEqualTo(executions);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Creates the provider result corresponding to the current bound identifier.</summary>
    /// <param name="command">Prepared provider command.</param>
    /// <param name="seen">Observed parameter values.</param>
    /// <param name="readers">Created readers.</param>
    /// <returns>The per-execution reader.</returns>
    private static DataTableReader CreateReader(RecordingCommand command, List<(int Id, object? Text)> seen, List<DataTableReader> readers)
    {
        var id = (int)command.Parameters[IdParameter].Value!;
        seen.Add((id, command.Parameters[TextParameter].Value));
        var table = new DataTable();
        _ = table.Columns.Add("result", typeof(int));
        if (id == First)
        {
            _ = table.Rows.Add(ScalarValue);
        }
        else if (id == Second)
        {
            _ = table.Rows.Add(DBNull.Value);
        }

        var reader = table.CreateDataReader();
        readers.Add(reader);
        return reader;
    }

    /// <summary>Runs a scalar batch using either the database or a transaction session.</summary>
    /// <param name="database">Relational database.</param>
    /// <param name="session">Whether to use a transaction session.</param>
    /// <param name="rows">Input values.</param>
    /// <param name="bind">Parameter binder.</param>
    /// <param name="receive">Scalar callback.</param>
    /// <returns>The executed input count.</returns>
    private static async Task<long> RunAsync(RelationalDatabase database, bool session, IAsyncEnumerable<int> rows, Action<DbParameterCollection, int> bind, Action<int, RelationalScalar> receive)
    {
        if (!session)
        {
            return await database.ExecuteScalarBatchAsync(Configure, rows, bind, receive, CancellationToken.None);
        }

        long count = -1;
        await database.TransactionAsync(
            async (scope, token) =>
            {
                count = await scope.ExecuteScalarBatchAsync(Configure, rows, bind, receive, token);
            },
            CancellationToken.None);
        return count;
    }

    /// <summary>Configures a command and reusable parameters.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = "SELECT value FROM records WHERE id = @id AND text = @text";
        var id = command.CreateParameter();
        id.ParameterName = IdParameter;
        _ = command.Parameters.Add(id);
        var text = command.CreateParameter();
        text.ParameterName = TextParameter;
        _ = command.Parameters.Add(text);
    }
}
