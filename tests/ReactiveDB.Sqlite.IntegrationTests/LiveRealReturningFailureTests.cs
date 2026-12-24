// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks real SQLite rollback when a returning-batch receiver fails or cancels.</summary>
public sealed class LiveRealReturningFailureTests
{
    /// <summary>Input at which a callback interrupts an already-started batch.</summary>
    private const int FailureId = 2;

    /// <summary>Number of independent input commands.</summary>
    private const int InputCount = 3;

    /// <summary>Reusable parameter identifier.</summary>
    private const string IdParameter = "@id";

    /// <summary>Receiver interruption rolls back all prior input commands and leaves the database reusable.</summary>
    /// <param name="cancel">Whether to cancel rather than throw from the receiver.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReceiverInterruptionRollsBackEarlierInserts(bool cancel)
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE items (id INTEGER PRIMARY KEY)");
        using var cancellation = new CancellationTokenSource();
        var received = 0;
        var failure = new InvalidOperationException("receiver failed");
        var operation = database.ExecuteReturningBatchAsync(
            Configure,
            Inputs(),
            static (parameters, value) => parameters[IdParameter].Value = value,
            (value, record) =>
            {
                received++;
                Receive(value, record, cancel, cancellation, failure);
            },
            cancellation.Token);
        if (cancel)
        {
            await Assert.That(async () => await operation).Throws<OperationCanceledException>();
        }
        else
        {
            var actual = await Assert.That(async () => await operation).Throws<InvalidOperationException>();
            await Assert.That(actual).IsSameReferenceAs(failure);
        }

        await Assert.That(received).IsEqualTo(FailureId);
        await using (var command = anchor.CreateCommand())
        {
            command.CommandText = "SELECT COUNT(*) FROM items";
            await Assert.That(await command.ExecuteScalarAsync()).IsEqualTo(0L);
        }

        var executed = await database.ExecuteReturningBatchAsync(
            Configure,
            Inputs(),
            static (parameters, value) => parameters[IdParameter].Value = value,
            static (_, _) => { },
            CancellationToken.None);
        await Assert.That(executed).IsEqualTo((long)InputCount);
        await using var count = anchor.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM items";
        await Assert.That(await count.ExecuteScalarAsync()).IsEqualTo((long)InputCount);
    }

    /// <summary>Interrupts receipt after earlier input has already executed.</summary>
    /// <param name="value">Current input.</param>
    /// <param name="record">Returned provider row.</param>
    /// <param name="cancel">Whether to cancel.</param>
    /// <param name="cancellation">Operation cancellation.</param>
    /// <param name="failure">Expected receiver failure.</param>
    /// <exception cref="InvalidOperationException">A result is unexpected or the fixture interrupts the batch.</exception>
    private static void Receive(int value, System.Data.IDataRecord record, bool cancel, CancellationTokenSource cancellation, InvalidOperationException failure)
    {
        if (record.GetInt64(0) != value)
        {
            throw new InvalidOperationException("Wrong returning row.");
        }

        if (value != FailureId)
        {
            return;
        }

        if (cancel)
        {
            cancellation.Cancel();
        }
        else
        {
            throw failure;
        }
    }

    /// <summary>Configures one reusable parameterized returning statement.</summary>
    /// <param name="command">Owned provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = "INSERT INTO items(id) VALUES (@id) RETURNING id";
        var parameter = command.CreateParameter();
        parameter.ParameterName = IdParameter;
        parameter.Value = 0;
        _ = command.Parameters.Add(parameter);
    }

    /// <summary>Supplies several input commands.</summary>
    /// <returns>Identifiers.</returns>
    private static async IAsyncEnumerable<int> Inputs()
    {
        await Task.CompletedTask;
        for (var value = 1; value <= InputCount; value++)
        {
            yield return value;
        }
    }
}
