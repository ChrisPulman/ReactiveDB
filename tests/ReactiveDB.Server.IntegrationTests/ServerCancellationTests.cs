// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks live server cancellation rolls back completed batch work and permits subsequent reads.</summary>
public sealed class ServerCancellationTests
{
    /// <summary>Worker-owned write identifier.</summary>
    private const int Id = 1201;

    /// <summary>Bounded test coordination timeout.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Cancellation during the producer's second move rolls back the first executed command.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationDuringProducerPauseRollsBackAsync()
    {
        var fixture = await ServerFixture.OpenAsync();
        using var cancellation = new CancellationTokenSource();
        var paused = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposed = false;
        var operation = fixture.Database.ExecuteBatchAsync(
            static command =>
            {
                command.CommandText = "INSERT INTO rx_writes(id,device,reading) VALUES(@id,'cancel-test',NULL)";
                var parameter = command.CreateParameter();
                parameter.ParameterName = "@id";
                parameter.DbType = DbType.Int32;
                _ = command.Parameters.Add(parameter);
            },
            PausedRows(paused, () => disposed = true),
            static (parameters, id) => parameters[0].Value = id,
            cancellation.Token);
        await paused.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        await cancellation.CancelAsync();
        await Assert.That(async () => await operation.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds)))
            .Throws<OperationCanceledException>();
        await Assert.That(disposed).IsTrue();
        var parameters = new Dictionary<string, object?> { ["@id"] = Id };
        var rows = await fixture.Database.QueryAsync(
            static command => command.CommandText = "SELECT COUNT(*) AS n FROM rx_writes WHERE id=@id",
            parameters,
            CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToInt64(rows["n"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(0L);
    }

    /// <summary>A canceled live read does not poison a subsequent read on a fresh connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanceledReadAllowsFreshReadAsync()
    {
        var fixture = await ServerFixture.OpenAsync();
        using var cancellation = new CancellationTokenSource();
        await using (var cursor = fixture.ReadAsync("rx_events", cancellation.Token).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await cancellation.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        var rows = await fixture.ReadAsync("rx_events", CancellationToken.None).ToArrayAsync();
        const int expected = 5;
        await Assert.That(rows.Length).IsEqualTo(expected);
    }

    /// <summary>Signals the first command has completed by suspending the next producer move until canceled.</summary>
    /// <param name="paused">Notification that the second move began.</param>
    /// <param name="dispose">Producer disposal observer.</param>
    /// <param name="token">Batch cancellation forwarded to enumeration.</param>
    /// <returns>One completed input followed by a cancellable pause.</returns>
    private static async IAsyncEnumerable<int> PausedRows(
        TaskCompletionSource<bool> paused,
        Action dispose,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        try
        {
            yield return Id;
            _ = paused.TrySetResult(true);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            await release.Task.WaitAsync(token);
        }
        finally
        {
            dispose();
        }
    }
}
