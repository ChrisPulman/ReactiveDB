// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks atomic batch behavior when a real SQLite input producer fails.</summary>
public sealed class LiveRealBatchProducerFailureTests
{
    /// <summary>Prepared row identifier parameter.</summary>
    private const string Parameter = "@id";

    /// <summary>A producer error after two writes propagates and rolls both writes back.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ProducerFailureRollsBackEarlierRows()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE items (id INTEGER PRIMARY KEY); INSERT INTO items VALUES (99)");
        var database = LiveRealFixture.Database(anchor);
        var failure = new InvalidOperationException("producer failure");
        var disposed = false;
        var bound = 0;
        var input = FailingRows(failure, () => disposed = true);

        var observed = await Assert.That(async () => await database.ExecuteBatchAsync(
            Configure,
            input,
            (parameters, value) =>
            {
                parameters[Parameter].Value = value;
                bound++;
            },
            CancellationToken.None)).Throws<InvalidOperationException>();

        const int executedRows = 2;
        await Assert.That(observed).IsSameReferenceAs(failure);
        await Assert.That(bound).IsEqualTo(executedRows);
        await Assert.That(disposed).IsTrue();

        var remaining = await database.QueryAsync(
            static command => command.CommandText = "SELECT id FROM items ORDER BY id",
            null,
            CancellationToken.None).ToArrayAsync();
        const long sentinel = 99;
        await Assert.That(remaining.Length).IsEqualTo(1);
        await Assert.That(remaining[0]["id"]).IsEqualTo(sentinel);
    }

    /// <summary>Configures a reusable parameterized insert.</summary>
    /// <param name="command">Provider command to prepare.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = "INSERT INTO items (id) VALUES (@id)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = Parameter;
        parameter.DbType = DbType.Int32;
        parameter.Value = DBNull.Value;
        _ = command.Parameters.Add(parameter);
    }

    /// <summary>Yields two valid rows and fails on the next asynchronous advance.</summary>
    /// <param name="failure">Exception to propagate from the producer.</param>
    /// <param name="onDispose">Notifies the test when the iterator is disposed.</param>
    /// <returns>Asynchronous input rows.</returns>
    /// <exception cref="InvalidOperationException">The producer reaches its deliberate failure.</exception>
    private static async IAsyncEnumerable<int> FailingRows(InvalidOperationException failure, Action onDispose)
    {
        const int secondRow = 2;
        try
        {
            yield return 1;
            await Task.Yield();
            yield return secondRow;
            throw failure;
        }
        finally
        {
            onDispose();
        }
    }
}
