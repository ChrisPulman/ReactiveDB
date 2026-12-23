// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks rollback of prepared batches against a real SQLite provider.</summary>
public sealed class LiveRealBatchCancellationTests
{
    /// <summary>Batch identifier parameter.</summary>
    private const string Id = "@id";

    /// <summary>Previously committed row used to check rollback isolation.</summary>
    private const long Existing = 42;

    /// <summary>Next row that must not be bound after cancellation.</summary>
    private const int Second = 2;

    /// <summary>Cancellation in the source after one execution rolls back the batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelingSourceRollsBackCompletedWrite()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE items (id INTEGER PRIMARY KEY); INSERT INTO items VALUES (42)");
        var database = LiveRealFixture.Database(anchor);
        using var cancellation = new CancellationTokenSource();
        var resumed = false;
        var disposed = false;
        var bound = 0;
        var rows = CancelingRows(cancellation, () => resumed = true, () => disposed = true);
        await Assert.That(() => database.ExecuteBatchAsync(
            Configure,
            rows,
            (parameters, value) =>
            {
                bound++;
                parameters[Id].Value = value;
            },
            cancellation.Token)).Throws<OperationCanceledException>();

        await Assert.That(resumed).IsTrue();
        await Assert.That(disposed).IsTrue();
        await Assert.That(bound).IsEqualTo(1);
        var actual = await database.QueryAsync(
            static command => command.CommandText = "SELECT id FROM items ORDER BY id",
            null,
            static row => row.GetInt64(0),
            CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(1);
        await Assert.That(actual[0]).IsEqualTo(Existing);
    }

    /// <summary>Configures the prepared insert and its reusable parameter.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = "INSERT INTO items VALUES (@id)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = Id;
        parameter.DbType = DbType.Int32;
        parameter.Value = DBNull.Value;
        _ = command.Parameters.Add(parameter);
    }

    /// <summary>Cancels when the batch requests a second row after executing the first.</summary>
    /// <param name="source">Cancellation source.</param>
    /// <param name="onResume">Records the second move.</param>
    /// <param name="onDispose">Records enumerator cleanup.</param>
    /// <param name="token">Token supplied by the batch.</param>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<int> CancelingRows(
        CancellationTokenSource source,
        Action onResume,
        Action onDispose,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        try
        {
            yield return 1;
            onResume();
            await source.CancelAsync();
            token.ThrowIfCancellationRequested();
            yield return Second;
        }
        finally
        {
            onDispose();
        }
    }
}
