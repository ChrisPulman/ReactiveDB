// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks returning batch failure within a nested savepoint.</summary>
public sealed class RelationalReturningSavepointTests
{
    /// <summary>Prepared command parameter.</summary>
    private const string IdParameter = "@id";

    /// <summary>Second input triggers the receiving failure.</summary>
    private const int SecondInput = 2;

    /// <summary>Third input must not execute after the receiving failure.</summary>
    private const int ThirdInput = 3;

    /// <summary>Value returned by each fixture reader.</summary>
    private const int Returned = 17;

    /// <summary>Provider event prefix for savepoint creation.</summary>
    private const string SavePrefix = "Save:";

    /// <summary>Provider event prefix for savepoint restoration.</summary>
    private const string RestorePrefix = "Restore:";

    /// <summary>Provider event prefix for savepoint release.</summary>
    private const string ReleasePrefix = "Release:";

    /// <summary>Provider event for executing a reader.</summary>
    private const string ExecuteReader = "ExecuteReader";

    /// <summary>Provider event for disposing a command.</summary>
    private const string DisposeCommand = "DisposeCommand";

    /// <summary>A receiving exception restores the savepoint, releases readers and permits an outer commit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReceiveFailureRestoresAndOuterTransactionContinues()
    {
        var table = new DataTable();
        _ = table.Columns.Add("value", typeof(int));
        _ = table.Rows.Add(Returned);
        var connection = new RecordingConnection { Results = table };
        var readers = new List<DbDataReader>();
        connection.ReaderFactory = _ =>
        {
            var reader = table.CreateDataReader();
            readers.Add(reader);
            return reader;
        };
        var database = new RelationalDatabase(() => connection);
        var failure = new DataException("receive failed");
        var received = new List<(int Input, int Value)>();
        Exception? observed = null;
        await database.TransactionAsync(
            async (session, token) =>
            {
                observed = await Assert.That(async () => await session.SavepointAsync(
                    async (child, nestedToken) =>
                    {
                        int[] inputs = [1, SecondInput, ThirdInput];
                        _ = await child.ExecuteReturningBatchAsync(
                            Configure,
                            inputs.ToAsyncEnumerable(),
                            static (parameters, id) => parameters[IdParameter].Value = id,
                            (id, row) =>
                            {
                                received.Add((id, row.GetInt32(0)));
                                if (id == SecondInput)
                                {
                                    throw failure;
                                }
                            },
                            nestedToken);
                    }, token)).Throws<DataException>();
                _ = await session.ExecuteAsync(static command => command.CommandText = "outer write", null, token);
            }, CancellationToken.None);

        await Assert.That(observed).IsSameReferenceAs(failure);
        (int Input, int Value)[] expected = [(1, Returned), (SecondInput, Returned)];
        await Assert.That(received).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(readers.Count).IsEqualTo(SecondInput);
        foreach (var reader in readers)
        {
            await Assert.That(reader.IsClosed).IsTrue();
        }

        await Assert.That(connection.Commands.Count).IsEqualTo(SecondInput);
        await Assert.That(connection.Commands[0].PrepareCount).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Transaction).IsSameReferenceAs(connection.LastTransaction);
        await Assert.That(connection.Commands[1].Transaction).IsSameReferenceAs(connection.LastTransaction);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
        await Assert.That(connection.Disposed).IsTrue();
        await CheckEventsAsync(connection);
    }

    /// <summary>Configures the reusable returning command and its input parameter.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = "UPDATE items SET v = @id RETURNING v";
        var parameter = command.CreateParameter();
        parameter.ParameterName = IdParameter;
        _ = command.Parameters.Add(parameter);
    }

    /// <summary>Verifies restore and release use the created name before the parent command and commit.</summary>
    /// <param name="connection">Recorded provider events.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckEventsAsync(RecordingConnection connection)
    {
        var events = new List<string>();
        var save = string.Empty;
        foreach (var item in connection.Events)
        {
            if (!Relevant(item))
            {
                continue;
            }

            events.Add(item);
            if (item.StartsWith(SavePrefix, StringComparison.Ordinal))
            {
                save = item;
            }
        }

        await Assert.That(save.Length > SavePrefix.Length).IsTrue();
        var name = save[SavePrefix.Length..];
        string[] expected =
        [
            save, "Prepare", ExecuteReader, ExecuteReader, DisposeCommand,
            $"{RestorePrefix}{name}", $"{ReleasePrefix}{name}", "ExecuteNonQuery", DisposeCommand, "Commit",
        ];
        await Assert.That(events).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    /// <summary>Identifies events relevant to savepoint and command ordering.</summary>
    /// <param name="item">Provider event.</param>
    /// <returns>Whether the event is part of the assertion.</returns>
    private static bool Relevant(string item) => item.StartsWith(SavePrefix, StringComparison.Ordinal)
        || item.StartsWith(RestorePrefix, StringComparison.Ordinal) || item.StartsWith(ReleasePrefix, StringComparison.Ordinal)
        || item is "Prepare" or ExecuteReader or DisposeCommand or "ExecuteNonQuery" or "Commit" or "Rollback";
}
