// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks input correlation and generated rows for prepared returning batches.</summary>
public sealed class RelationalReturningCorrelationTests
{
    /// <summary>Input parameter name.</summary>
    private const string Id = "@id";

    /// <summary>First input value.</summary>
    private const int First = 10;

    /// <summary>Input producing no rows.</summary>
    private const int Empty = 20;

    /// <summary>Last input value and first generated key for it.</summary>
    private const int Last = 30;

    /// <summary>First generated key.</summary>
    private const int FirstKey = 101;

    /// <summary>Second generated key.</summary>
    private const int SecondKey = 102;

    /// <summary>Last generated key.</summary>
    private const int LastKey = 301;

    /// <summary>One command is prepared once and each output row stays paired with its input.</summary>
    /// <param name="session">Whether to execute inside an explicit transaction session.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GeneratedRowsAreCorrelatedWithInputs(bool session)
    {
        var seen = new List<int>();
        var received = new List<(int Input, int Key)>();
        var readers = new List<DataTableReader>();
        var previousClosed = true;
        var connection = new RecordingConnection { ReaderFactory = command => CreateReader(command, seen, readers, ref previousClosed) };
        var database = new RelationalDatabase(() => connection);
        int[] input = [First, Empty, Last];
        long executed = 0;
        if (session)
        {
            await database.TransactionAsync(
                async (scope, token) =>
                {
                    executed = await scope.ExecuteReturningBatchAsync(Configure, input.ToAsyncEnumerable(), Bind, Receive, token);
                },
                CancellationToken.None);
        }
        else
        {
            executed = await database.ExecuteReturningBatchAsync(Configure, input.ToAsyncEnumerable(), Bind, Receive, CancellationToken.None);
        }

        const int inputCount = 3;
        await Assert.That(executed).IsEqualTo((long)inputCount);
        await Assert.That(seen.Count).IsEqualTo(inputCount);
        await Assert.That(seen[0]).IsEqualTo(First);
        await Assert.That(seen[1]).IsEqualTo(Empty);
        await Assert.That(seen[2]).IsEqualTo(Last);
        await Assert.That(received.Count).IsEqualTo(inputCount);
        await Assert.That(received[0]).IsEqualTo((First, FirstKey));
        await Assert.That(received[1]).IsEqualTo((First, SecondKey));
        await Assert.That(received[2]).IsEqualTo((Last, LastKey));
        await Assert.That(previousClosed).IsTrue();
        foreach (var reader in readers)
        {
            await Assert.That(reader.IsClosed).IsTrue();
        }

        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].PrepareCount).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Transaction).IsSameReferenceAs(connection.LastTransaction);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
        void Receive(int value, IDataRecord row) => received.Add((value, row.GetInt32(0)));
    }

    /// <summary>Creates a reader with two, zero or one generated rows for successive inputs.</summary>
    /// <param name="command">The prepared command.</param>
    /// <param name="seen">Recorded input values.</param>
    /// <param name="readers">Readers created so far.</param>
    /// <param name="previousClosed">Whether previous readers were already closed.</param>
    /// <returns>A reader for this execution.</returns>
    /// <exception cref="InvalidOperationException">The bound identifier is not an integer.</exception>
    private static DataTableReader CreateReader(RecordingCommand command, List<int> seen, List<DataTableReader> readers, ref bool previousClosed)
    {
        foreach (var previous in readers)
        {
            previousClosed &= previous.IsClosed;
        }

        var value = command.Parameters[Id].Value is int input ? input : throw new InvalidOperationException("Expected an integer input parameter.");
        seen.Add(value);
        var table = new DataTable();
        _ = table.Columns.Add("generated", typeof(int));
        if (value == First)
        {
            _ = table.Rows.Add(FirstKey);
            _ = table.Rows.Add(SecondKey);
        }
        else if (value == Last)
        {
            _ = table.Rows.Add(LastKey);
        }

        var reader = table.CreateDataReader();
        readers.Add(reader);
        return reader;
    }

    /// <summary>Configures a command with one reusable parameter.</summary>
    /// <param name="command">The provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = "INSERT RETURNING generated";
        var parameter = command.CreateParameter();
        parameter.ParameterName = Id;
        _ = command.Parameters.Add(parameter);
    }

    /// <summary>Assigns one input to the prepared command.</summary>
    /// <param name="parameters">Reusable parameters.</param>
    /// <param name="value">Current input.</param>
    private static void Bind(DbParameterCollection parameters, int value) => parameters[Id].Value = value;
}
