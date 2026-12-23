// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks returning-batch input failures after an earlier callback has completed.</summary>
public sealed class RelationalReturningInputFailureTests
{
    /// <summary>Input that triggers cancellation during binding.</summary>
    private const int SecondInput = 2;

    /// <summary>Returned provider scalar.</summary>
    private const int ReturnedValue = 17;

    /// <summary>Source enumeration failure message.</summary>
    private const string SourceFailure = "source failed after first command";

    /// <summary>Binding cancellation and a failing next move roll back while preserving prior callback counts.</summary>
    /// <param name="cancelDuringBind">Whether the second input cancels during binding instead of failing enumeration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InputFailureDisposesAndRollsBack(bool cancelDuringBind)
    {
        using var cancellation = new CancellationTokenSource();
        var connection = new RecordingConnection { ReaderFactory = static _ => Reader() };
        var database = new RelationalDatabase(() => connection);
        var disposed = false;
        var binds = 0;
        var callbacks = 0;
        var operation = database.ExecuteReturningBatchAsync(
            static command => command.CommandText = "insert returning",
            Inputs(!cancelDuringBind, () => disposed = true),
            (_, input) =>
            {
                binds++;
                if (cancelDuringBind && input == SecondInput)
                {
                    cancellation.Cancel();
                }
            },
            (input, record) =>
            {
                if (input != 1 || record.GetInt32(0) != ReturnedValue)
                {
                    throw new InvalidOperationException("Unexpected returning callback.");
                }

                callbacks++;
            },
            cancellation.Token);
        if (cancelDuringBind)
        {
            await Assert.That(async () => await operation).Throws<OperationCanceledException>();
        }
        else
        {
            await Assert.That(async () => await operation).Throws<InvalidOperationException>().WithMessage(SourceFailure);
        }

        await Assert.That(binds).IsEqualTo(cancelDuringBind ? SecondInput : 1);
        await Assert.That(callbacks).IsEqualTo(1);
        await Assert.That(disposed).IsTrue();
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.RollbackToken.CanBeCanceled).IsFalse();
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
    }

    /// <summary>Returns one provider result row per executed command.</summary>
    /// <returns>Independent provider reader.</returns>
    private static DataTableReader Reader()
    {
        var table = new DataTable();
        _ = table.Columns.Add("value", typeof(int));
        _ = table.Rows.Add(ReturnedValue);
        return table.CreateDataReader();
    }

    /// <summary>Fails the second move or yields the input that cancels binding.</summary>
    /// <param name="failMove">Whether to fail before yielding the second input.</param>
    /// <param name="disposed">Records source cleanup.</param>
    /// <returns>Input sequence with deterministic second-step behavior.</returns>
    /// <exception cref="InvalidOperationException">The second move is configured to fail.</exception>
    private static async IAsyncEnumerable<int> Inputs(bool failMove, Action disposed)
    {
        await Task.CompletedTask;
        try
        {
            yield return 1;
            if (failMove)
            {
                throw new InvalidOperationException(SourceFailure);
            }

            yield return SecondInput;
        }
        finally
        {
            disposed();
        }
    }
}
