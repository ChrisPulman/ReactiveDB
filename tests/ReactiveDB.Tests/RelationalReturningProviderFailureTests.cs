// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks returning batches dispose each reader before the next provider execution and roll back failures.</summary>
public sealed class RelationalReturningProviderFailureTests
{
    /// <summary>Parameter reused by each execution.</summary>
    private const string Parameter = "@id";

    /// <summary>Second input execution ordinal.</summary>
    private const int FailureExecution = 2;

    /// <summary>Three inputs ensure a second execution failure prevents a subsequent command.</summary>
    private static readonly int[] Inputs = [1, 2, 3];

    /// <summary>A provider failure on input two disposes the prior reader and rolls back the entire owned transaction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SecondExecutionFailureDisposesAndRollsBack()
    {
        var connection = new RecordingConnection();
        _ = connection.Results.Columns.Add("id", typeof(int));
        _ = connection.Results.Rows.Add(1);
        var failure = new DataException("second execution failed");
        var executions = 0;
        var received = 0;
        var priorReaderClosed = false;
        DbDataReader? firstReader = null;
        connection.ReaderFactory = _ =>
        {
            executions++;
            if (executions == FailureExecution)
            {
                priorReaderClosed = firstReader!.IsClosed;
                throw failure;
            }

            firstReader = connection.Results.CreateDataReader();
            return firstReader;
        };
        var database = new RelationalDatabase(() => connection);
        var thrown = await Assert.That(() => database.ExecuteReturningBatchAsync(
            Configure,
            Inputs.ToAsyncEnumerable(),
            static (parameters, input) => parameters[Parameter].Value = input,
            (input, record) =>
            {
                if (input == 1 && record.GetInt32(0) == 1)
                {
                    received++;
                }
            },
            CancellationToken.None)).Throws<DataException>();
        await Assert.That(thrown).IsSameReferenceAs(failure);
        await Assert.That(executions).IsEqualTo(FailureExecution);
        await Assert.That(received).IsEqualTo(1);
        await Assert.That(priorReaderClosed).IsTrue();
        await Assert.That(firstReader!.IsClosed).IsTrue();
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].PrepareCount).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Configures one reusable provider command and parameter.</summary>
    /// <param name="command">Batch command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = "INSERT INTO records(id) VALUES(@id) RETURNING id";
        var parameter = command.CreateParameter();
        parameter.ParameterName = Parameter;
        _ = command.Parameters.Add(parameter);
    }
}
