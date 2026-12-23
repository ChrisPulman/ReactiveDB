// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks rejection of extra result sets in returning batches.</summary>
public sealed class RelationalReturningExtraResultsTests
{
    /// <summary>Value in the expected result set.</summary>
    private const int FirstValue = 42;

    /// <summary>Value in an unexpected populated result set.</summary>
    private const int ExtraValue = 99;

    /// <summary>Second batch input, which must never execute.</summary>
    private const int SecondInput = 2;

    /// <summary>Recording provider command text.</summary>
    private const string Sql = "returning";

    /// <summary>Rejects an extra result, even an empty one, and rolls back the transaction.</summary>
    /// <param name="session">Whether to execute inside an explicit session.</param>
    /// <param name="empty">Whether the unexpected result has no rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task ExtraResultSetRollsBack(bool session, bool empty)
    {
        using var first = Table();
        using var extra = Table();
        _ = first.Rows.Add(FirstValue);
        if (!empty)
        {
            _ = extra.Rows.Add(ExtraValue);
        }

        var connection = new RecordingConnection { ReaderFactory = _ => new DataTableReader([first, extra]) };
        var database = new RelationalDatabase(() => connection);
        var received = new List<(int Input, int Value)>();
        int[] input = [1, SecondInput];
        if (session)
        {
            await Assert.That(async () => await database.TransactionAsync(
                async (scope, token) => _ = await scope.ExecuteReturningBatchAsync(
                    static command => command.CommandText = Sql,
                    input.ToAsyncEnumerable(),
                    static (_, _) => { },
                    (row, record) => received.Add((row, record.GetInt32(0))),
                    token),
                CancellationToken.None)).Throws<InvalidOperationException>();
        }
        else
        {
            await Assert.That(async () => await database.ExecuteReturningBatchAsync(
                static command => command.CommandText = Sql,
                input.ToAsyncEnumerable(),
                static (_, _) => { },
                (row, record) => received.Add((row, record.GetInt32(0))),
                CancellationToken.None)).Throws<InvalidOperationException>();
        }

        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(received[0]).IsEqualTo((1, FirstValue));
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].PrepareCount).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
        var executions = 0;
        foreach (var entry in connection.Events)
        {
            if (entry == "ExecuteReader")
            {
                executions++;
            }
        }

        await Assert.That(executions).IsEqualTo(1);
    }

    /// <summary>Creates a result set with one integer column.</summary>
    /// <returns>Empty table.</returns>
    private static DataTable Table()
    {
        var table = new DataTable();
        _ = table.Columns.Add("value", typeof(int));
        return table;
    }
}
