// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks returning-batch callback failures and resource lifetimes.</summary>
public sealed class RelationalReturningReceiveFailureTests
{
    /// <summary>Second input row, where the callback fails.</summary>
    private const int SecondInput = 2;

    /// <summary>A receive failure retains its identity and rolls back after reader and command cleanup.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReceiveFailureClosesReadersAndRollsBack()
    {
        const int firstValue = 11;
        const int secondValue = 22;
        var data = new DataTable();
        _ = data.Columns.Add("returned", typeof(int));
        _ = data.Rows.Add(firstValue);
        _ = data.Rows.Add(secondValue);
        var connection = new RecordingConnection { Results = data };
        var readers = new List<DbDataReader>();
        var priorReaderClosed = false;
        connection.ReaderFactory = _ =>
        {
            if (readers.Count != 0)
            {
                priorReaderClosed = readers[^1].IsClosed;
            }

            var reader = data.CreateDataReader();
            readers.Add(reader);
            return reader;
        };
        var database = new RelationalDatabase(() => connection);
        var failure = new DataException("receive failed");
        var callbacks = 0;
        int[] inputs = [1, SecondInput];
        var error = await Assert.That(() => database.ExecuteReturningBatchAsync(
            static command => command.CommandText = "insert returning",
            inputs.ToAsyncEnumerable(),
            static (_, _) => { },
            (input, record) =>
            {
                callbacks++;
                _ = record.GetInt32(0);
                if (input == SecondInput)
                {
                    throw failure;
                }
            },
            CancellationToken.None)).Throws<DataException>();

        const int callbackCount = 3;
        const int readerCount = 2;
        await Assert.That(error).IsSameReferenceAs(failure);
        await Assert.That(callbacks).IsEqualTo(callbackCount);
        await Assert.That(readers.Count).IsEqualTo(readerCount);
        await Assert.That(priorReaderClosed).IsTrue();
        foreach (var reader in readers)
        {
            await Assert.That(reader.IsClosed).IsTrue();
        }

        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.RollbackToken.CanBeCanceled).IsFalse();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
        await AssertDisposalOrderAsync(connection);
    }

    /// <summary>Checks that command cleanup precedes rollback and owned resource disposal.</summary>
    /// <param name="connection">Recording provider connection.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    private static async Task AssertDisposalOrderAsync(RecordingConnection connection)
    {
        var lastRead = connection.Events.LastIndexOf("ExecuteReader");
        var commandDispose = connection.Events.IndexOf("DisposeCommand");
        var rollback = connection.Events.IndexOf("Rollback");
        var transactionDispose = connection.Events.IndexOf("DisposeTransaction");
        var connectionDispose = connection.Events.IndexOf("DisposeConnection");
        await Assert.That(lastRead >= 0 && lastRead < commandDispose && commandDispose < rollback
            && rollback < transactionDispose && transactionDispose < connectionDispose).IsTrue();
    }
}
