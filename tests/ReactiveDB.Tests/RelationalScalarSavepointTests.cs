// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks failed scalar batches restore a nested savepoint without aborting their parent transaction.</summary>
public sealed class RelationalScalarSavepointTests
{
    /// <summary>Provider scalar fixture value.</summary>
    private const int ScalarValue = 10;

    /// <summary>Failure ordinal in the scalar batch.</summary>
    private const int FailureExecution = 2;

    /// <summary>Input parameter name.</summary>
    private const string Parameter = "@id";

    /// <summary>Three inputs allow detecting execution beyond the failed second input.</summary>
    private static readonly int[] Inputs = [1, 2, 3];

    /// <summary>Restores and releases the savepoint before allowing another parent scalar and a successful commit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedNestedBatchAllowsParentScalarAndCommit()
    {
        var connection = new RecordingConnection();
        _ = connection.Results.Columns.Add("value", typeof(int));
        _ = connection.Results.Rows.Add(ScalarValue);
        var executions = 0;
        var received = 0;
        var failure = new DataException("nested scalar execution failed");
        connection.ReaderFactory = _ =>
        {
            executions++;
            return executions == FailureExecution ? throw failure : connection.Results.CreateDataReader();
        };

        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                var thrown = await Assert.That(() => session.SavepointAsync(
                    async (nested, innerToken) =>
                    {
                        _ = await nested.ExecuteScalarBatchAsync(
                            Configure,
                            Inputs.ToAsyncEnumerable(),
                            static (parameters, value) => parameters[Parameter].Value = value,
                            (_, scalar) => received += (int)scalar.Value! == ScalarValue ? 1 : 0,
                            innerToken);
                    },
                    token)).Throws<DataException>();
                await Assert.That(thrown).IsSameReferenceAs(failure);
                await Assert.That(executions).IsEqualTo(FailureExecution);
                var result = await session.ExecuteScalarAsync(static command => command.CommandText = "parent scalar", null, token);
                await Assert.That((int)result.Value!).IsEqualTo(ScalarValue);
            },
            CancellationToken.None);
        await Assert.That(received).IsEqualTo(1);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
        await Assert.That(connection.LastTransaction.RestoreToken).IsEqualTo(CancellationToken.None);
        await Assert.That(connection.LastTransaction.ReleaseToken).IsEqualTo(CancellationToken.None);
        await CheckCleanupAsync(connection);
    }

    /// <summary>Checks restoration precedes release and all scalar commands/readers are disposed.</summary>
    /// <param name="connection">Recording provider.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckCleanupAsync(RecordingConnection connection)
    {
        var restored = false;
        var released = false;
        foreach (var entry in connection.Events)
        {
            if (entry.StartsWith("Restore:", StringComparison.Ordinal))
            {
                restored = true;
            }
            else if (entry.StartsWith("Release:", StringComparison.Ordinal))
            {
                await Assert.That(restored).IsTrue();
                released = true;
            }
        }

        await Assert.That(released).IsTrue();
        foreach (var command in connection.Commands)
        {
            await Assert.That(command.Disposed).IsTrue();
            await Assert.That(command.Reader!.IsClosed).IsTrue();
        }
    }

    /// <summary>Configures the reusable scalar command and input slot.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = "batch scalar";
        var parameter = command.CreateParameter();
        parameter.ParameterName = Parameter;
        _ = command.Parameters.Add(parameter);
    }
}
