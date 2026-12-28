// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks concurrent server transactions with disjoint writes.</summary>
public sealed class ServerConcurrencyTests
{
    /// <summary>First identifier reserved for this fixture.</summary>
    private const int FirstId = 1101;

    /// <summary>Second identifier reserved for this fixture.</summary>
    private const int SecondId = 1102;

    /// <summary>First inserted reading.</summary>
    private const int FirstReading = 11;

    /// <summary>Second inserted reading.</summary>
    private const int SecondReading = 22;

    /// <summary>Upper bound for the transaction gates and cleanup.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Identifier parameter name.</summary>
    private const string IdParameter = "@id";

    /// <summary>Both transactions write before either is released to commit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DisjointTransactionsCommitConcurrently()
    {
        var fixture = await ServerFixture.OpenAsync();
        var database = fixture.Database;
        var timeout = TimeSpan.FromSeconds(TimeoutSeconds);
        _ = await DeleteAsync(database, FirstId).WaitAsync(timeout);
        _ = await DeleteAsync(database, SecondId).WaitAsync(timeout);
        using var cancellation = new CancellationTokenSource(timeout);
        var firstReady = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondReady = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = WriteAsync(database, FirstId, "first", FirstReading, firstReady, release, cancellation.Token);
        var second = WriteAsync(database, SecondId, "second", SecondReading, secondReady, release, cancellation.Token);
        try
        {
            await Task.WhenAll(firstReady.Task, secondReady.Task).WaitAsync(cancellation.Token);
            await Assert.That(first.IsCompleted).IsFalse();
            await Assert.That(second.IsCompleted).IsFalse();
            _ = release.TrySetResult(true);
            await Task.WhenAll(first, second).WaitAsync(cancellation.Token);
            await AssertRowAsync(database, FirstId, "first", FirstReading, cancellation.Token);
            await AssertRowAsync(database, SecondId, "second", SecondReading, cancellation.Token);
        }
        finally
        {
            _ = release.TrySetResult(true);
            if (!first.IsCompleted || !second.IsCompleted)
            {
                await cancellation.CancelAsync();
            }

            try
            {
                await Task.WhenAll(first, second).WaitAsync(timeout);
            }
            finally
            {
                _ = await DeleteAsync(database, FirstId).WaitAsync(timeout);
                _ = await DeleteAsync(database, SecondId).WaitAsync(timeout);
            }
        }
    }

    /// <summary>Inserts one reserved row and waits for the shared commit gate.</summary>
    /// <param name="database">Server database.</param>
    /// <param name="id">Reserved row identifier.</param>
    /// <param name="device">Device label.</param>
    /// <param name="reading">Reading value.</param>
    /// <param name="ready">Signals completed insertion.</param>
    /// <param name="release">Allows the transaction to commit.</param>
    /// <param name="token">Cancellation for the transaction and gate.</param>
    /// <returns>Transaction completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task WriteAsync(
        RelationalDatabase database,
        int id,
        string device,
        int reading,
        TaskCompletionSource<bool> ready,
        TaskCompletionSource<bool> release,
        CancellationToken token) => database.TransactionAsync(
            async (session, transactionToken) =>
            {
                var parameters = new Dictionary<string, object?> { [IdParameter] = id, ["@device"] = device, ["@reading"] = reading };
                _ = await session.ExecuteAsync(
                    static command => command.CommandText = "INSERT INTO rx_writes (id,device,reading) VALUES (@id,@device,@reading)",
                    parameters,
                    transactionToken);
                _ = ready.TrySetResult(true);
                await release.Task.WaitAsync(transactionToken);
            },
            token);

    /// <summary>Verifies the committed values of one reserved row.</summary>
    /// <param name="database">Server database.</param>
    /// <param name="id">Reserved row identifier.</param>
    /// <param name="device">Expected device label.</param>
    /// <param name="reading">Expected reading.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertRowAsync(RelationalDatabase database, int id, string device, int reading, CancellationToken token)
    {
        var parameters = new Dictionary<string, object?> { [IdParameter] = id };
        var rows = await database.QueryAsync(
            static command => command.CommandText = "SELECT id,device,reading FROM rx_writes WHERE id=@id",
            parameters,
            token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(Convert.ToInt64(rows[0]["id"], CultureInfo.InvariantCulture)).IsEqualTo((long)id);
        await Assert.That(rows[0]["device"]).IsEqualTo(device);
        await Assert.That(Convert.ToInt64(rows[0]["reading"], CultureInfo.InvariantCulture)).IsEqualTo((long)reading);
    }

    /// <summary>Deletes one reserved identifier before or after the test.</summary>
    /// <param name="database">Server database.</param>
    /// <param name="id">Reserved row identifier.</param>
    /// <returns>Affected row count.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<int> DeleteAsync(RelationalDatabase database, int id) => database.ExecuteAsync(
        static command => command.CommandText = "DELETE FROM rx_writes WHERE id=@id",
        new Dictionary<string, object?> { [IdParameter] = id },
        CancellationToken.None);
}
