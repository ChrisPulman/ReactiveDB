// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks successful database-owned transactional batches.</summary>
public sealed class RelationalAtomicBatchTests
{
    /// <summary>Identifier parameter name.</summary>
    private const string Id = "@id";

    /// <summary>Optional text parameter name.</summary>
    private const string Text = "@text";

    /// <summary>Prepared command text.</summary>
    private const string Insert = "INSERT INTO t VALUES (@id,@text)";

    /// <summary>Second input identifier.</summary>
    private const int Second = 2;

    /// <summary>Third input identifier.</summary>
    private const int Third = 3;

    /// <summary>Provider result intentionally differs from the input count.</summary>
    private const int AffectedRows = 7;

    /// <summary>Each operation owns a fresh transaction and reuses one prepared parameter set.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommitsAndReusesParameters()
    {
        const int operations = 2;
        const int rowCount = 3;
        var connections = new List<RecordingConnection>();
        var database = new RelationalDatabase(() =>
        {
            var connection = new RecordingConnection { AffectedRows = AffectedRows };
            connections.Add(connection);
            return connection;
        });
        (int Id, string? Text, bool Assign)[] rows = [(1, "first", true), (Second, null, false), (Third, null, true)];
        var parameters = new List<DbParameter>();
        var configured = 0;
        var bound = 0;
        for (var operation = 0; operation < operations; operation++)
        {
            var count = await database.ExecuteBatchAsync(
                command =>
                {
                    configured++;
                    Configure(command);
                },
                rows.ToAsyncEnumerable(),
                (values, row) =>
                {
                    bound++;
                    parameters.Add(values[Id]);
                    values[Id].Value = row.Id;
                    if (row.Assign)
                    {
                        values[Text].Value = row.Text;
                    }
                },
                CancellationToken.None);
            await Assert.That(count).IsEqualTo((long)rowCount);
        }

        await Assert.That(configured).IsEqualTo(operations);
        await Assert.That(bound).IsEqualTo(operations * rowCount);
        await Assert.That(connections.Count).IsEqualTo(operations);
        await Assert.That(ReferenceEquals(connections[0], connections[1])).IsFalse();
        await Assert.That(ReferenceEquals(connections[0].LastTransaction, connections[1].LastTransaction)).IsFalse();
        foreach (var connection in connections)
        {
            await AssertCommittedAsync(connection, rowCount);
        }

        await Assert.That(parameters[0]).IsSameReferenceAs(parameters[1]);
        await Assert.That(parameters[0]).IsSameReferenceAs(parameters[Second]);
        await Assert.That(parameters[Third]).IsSameReferenceAs(parameters[Third + 1]);
        await Assert.That(parameters[Third]).IsSameReferenceAs(parameters[Third + Second]);
        await Assert.That(ReferenceEquals(parameters[0], parameters[Third])).IsFalse();
    }

    /// <summary>An empty input prepares once, executes nothing and commits its transaction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyBatchCommits()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var configured = 0;
        var bound = 0;
        var count = await database.ExecuteBatchAsync(
            command =>
            {
                configured++;
                Configure(command);
            },
            AsyncEnumerable.Empty<int>(),
            (_, _) => bound++,
            CancellationToken.None);
        await Assert.That(count).IsEqualTo(0L);
        await Assert.That(configured).IsEqualTo(1);
        await Assert.That(bound).IsEqualTo(0);
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].PrepareCount).IsEqualTo(1);
        await Assert.That(connection.Commands[0].ExecutionParameters.Count).IsEqualTo(0);
        await Assert.That(connection.Commands[0].Transaction).IsSameReferenceAs(connection.LastTransaction);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Checks the prepared executions and completion of one transaction.</summary>
    /// <param name="connection">Recorded provider connection.</param>
    /// <param name="rowCount">Expected number of executions.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertCommittedAsync(RecordingConnection connection, int rowCount)
    {
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo(Insert);
        await Assert.That(command.PrepareCount).IsEqualTo(1);
        await Assert.That(command.Transaction).IsSameReferenceAs(connection.LastTransaction);
        await Assert.That(command.ExecutionParameters.Count).IsEqualTo(rowCount);
        await Assert.That(command.ExecutionParameters[0][0]).IsEqualTo(1);
        await Assert.That(command.ExecutionParameters[0][1]).IsEqualTo("first");
        await Assert.That(command.ExecutionParameters[1][0]).IsEqualTo(Second);
        await Assert.That(command.ExecutionParameters[1][1]).IsSameReferenceAs(DBNull.Value);
        await Assert.That(command.ExecutionParameters[Second][0]).IsEqualTo(Third);
        await Assert.That(command.ExecutionParameters[Second][1]).IsSameReferenceAs(DBNull.Value);
        await Assert.That(connection.Events.LastIndexOf("ExecuteNonQuery")).IsLessThan(connection.Events.IndexOf("Commit"));
        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Defines the command and its reusable parameters.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = Insert;
        var id = command.CreateParameter();
        id.ParameterName = Id;
        _ = command.Parameters.Add(id);
        var text = command.CreateParameter();
        text.ParameterName = Text;
        _ = command.Parameters.Add(text);
    }
}
