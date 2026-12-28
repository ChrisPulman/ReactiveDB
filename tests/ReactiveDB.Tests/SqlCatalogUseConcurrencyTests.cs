// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks connection-local catalog selection during concurrent reads.</summary>
public sealed class SqlCatalogUseConcurrencyTests
{
    /// <summary>First catalog value.</summary>
    private const int EastValue = 11;

    /// <summary>Second catalog value.</summary>
    private const int WestValue = 22;

    /// <summary>Number of concurrently bound query sets.</summary>
    private const int Readers = 8;

    /// <summary>Unqualified query.</summary>
    private const string SelectedQuery = "SELECT v FROM things";

    /// <summary>Changing USE does not retarget captured streams or another connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParallelQueriesCaptureSelectionAndKeepConnectionsIsolated()
    {
        const int seconds = TestHangGuard.Seconds;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        var token = deadline.Token;
        var primary = new Database();
        var east = await CreateAsync(EastValue, token);
        var west = await CreateAsync(WestValue, token);
        await using var switching = new DatabaseConnection(primary);
        await using var independent = new DatabaseConnection(primary);
        await switching.AttachAsync("east", east, false, token);
        await switching.AttachAsync("west", west, false, token);
        await independent.AttachAsync("east", east, false, token);
        await independent.AttachAsync("west", west, false, token);
        _ = await switching.ExecuteSqlAsync("USE east", token);
        _ = await independent.ExecuteSqlAsync("USE west", token);

        await CaptureWaveAsync(switching, "USE west", EastValue, token);
        await Assert.That(await ReadAsync(switching.QuerySql(SelectedQuery, token), token)).IsEqualTo(WestValue);
        await Assert.That(await ReadAsync(independent.QuerySql(SelectedQuery, token), token)).IsEqualTo(WestValue);
        await CaptureWaveAsync(switching, "USE east", WestValue, token);
        await Assert.That(await ReadAsync(switching.QuerySql(SelectedQuery, token), token)).IsEqualTo(EastValue);
        await Assert.That(await ReadAsync(independent.QuerySql(SelectedQuery, token), token)).IsEqualTo(WestValue);
    }

    /// <summary>Binds queries concurrently, changes the selected catalog, then enumerates the captured streams.</summary>
    /// <param name="connection">Connection whose selection changes.</param>
    /// <param name="switchSql">USE statement applied after all streams have been captured.</param>
    /// <param name="expected">Value from the selection at binding time.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    private static async Task CaptureWaveAsync(DatabaseConnection connection, string switchSql, int expected, CancellationToken token)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = new Task[Readers];
        var readers = new Task<(object? Selected, object? East, object? West)>[Readers];
        for (var index = 0; index < Readers; index++)
        {
            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ready[index] = signal.Task;
            readers[index] = Task.Run(
                async () =>
                {
                    var selected = connection.QuerySql(SelectedQuery, token);
                    var east = connection.QuerySql("SELECT v FROM east.things", token);
                    var west = connection.QuerySql("SELECT v FROM west.things", token);
                    signal.SetResult();
                    await release.Task.WaitAsync(token);
                    return (await ReadAsync(selected, token), await ReadAsync(east, token), await ReadAsync(west, token));
                },
                token);
        }

        try
        {
            await Task.WhenAll(ready).WaitAsync(token);
            _ = await connection.ExecuteSqlAsync(switchSql, token);
        }
        finally
        {
            _ = release.TrySetResult();
        }

        var results = await Task.WhenAll(readers).WaitAsync(token);
        foreach (var result in results)
        {
            await Assert.That(result.Selected).IsEqualTo(expected);
            await Assert.That(result.East).IsEqualTo(EastValue);
            await Assert.That(result.West).IsEqualTo(WestValue);
        }
    }

    /// <summary>Creates a catalog with one distinguishing row.</summary>
    /// <param name="value">Stored integer.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync(int value, CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE things (v INTEGER)", token);
        _ = await database.ExecuteSqlAsync(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"INSERT INTO things VALUES ({value})"), token);
        return database;
    }

    /// <summary>Reads the single value in a captured query stream.</summary>
    /// <param name="query">Captured query.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>The projected value.</returns>
    private static async Task<object?> ReadAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> query, CancellationToken token) =>
        (await query.SingleAsync(token))["v"];
}
