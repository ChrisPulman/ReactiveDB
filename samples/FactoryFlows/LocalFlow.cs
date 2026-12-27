// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace FactoryFlows;

/// <summary>Shows a one-time read and two local watchers of committed production.</summary>
internal static class LocalFlow
{
    /// <summary>Records production and checks the counter and alert snapshots.</summary>
    /// <param name="token">Cancellation for database operations.</param>
    /// <returns>Completion of the local flow.</returns>
    /// <exception cref="InvalidOperationException">A read or watcher returned an unexpected count.</exception>
    internal static async Task RunAsync(CancellationToken token)
    {
        const int initial = 42;
        const int target = 43;
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE production (units INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO production VALUES (41)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("UPDATE production SET units = units + 1", token).ConfigureAwait(false);

        var read = await ReadCountAsync(database.Current, token).ConfigureAwait(false);
        if (read != initial)
        {
            throw new InvalidOperationException("The one-time production read did not return 42.");
        }

        await using var counter = database.WatchAsync(token).GetAsyncEnumerator(token);
        await using var alert = database.WatchAsync(token).GetAsyncEnumerator(token);
        if (!await counter.MoveNextAsync().ConfigureAwait(false)
            || !await alert.MoveNextAsync().ConfigureAwait(false)
            || await ReadCountAsync(counter.Current, token).ConfigureAwait(false) != initial
            || await ReadCountAsync(alert.Current, token).ConfigureAwait(false) != initial)
        {
            throw new InvalidOperationException("The local watchers did not start at 42.");
        }

        var counterUpdate = counter.MoveNextAsync().AsTask();
        var alertUpdate = alert.MoveNextAsync().AsTask();
        _ = await database.ExecuteSqlAsync("UPDATE production SET units = units + 1", token).ConfigureAwait(false);
        if (!await counterUpdate.ConfigureAwait(false)
            || !await alertUpdate.ConfigureAwait(false)
            || await ReadCountAsync(counter.Current, token).ConfigureAwait(false) != target
            || await ReadCountAsync(alert.Current, token).ConfigureAwait(false) != target)
        {
            throw new InvalidOperationException("The local watchers did not receive 43.");
        }

        await Console.Out.WriteLineAsync("Read 42 units. The counter and alert both received 43.".AsMemory(), token).ConfigureAwait(false);
    }

    /// <summary>Reads the production count from a single committed snapshot.</summary>
    /// <param name="snapshot">Snapshot to query.</param>
    /// <param name="token">Cancellation for the query.</param>
    /// <returns>The number of units.</returns>
    private static async Task<int> ReadCountAsync(DatabaseSnapshot snapshot, CancellationToken token)
    {
        var row = await snapshot.QuerySql("SELECT units FROM production", token).SingleAsync(token).ConfigureAwait(false);
        return (int)row["units"]!;
    }
}
