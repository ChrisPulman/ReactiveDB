// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.Paged;
using ReactiveDB.PowerLoss;

namespace ReactiveDB.RecoveryProbe;

/// <summary>Appends to a column file until its parent terminates the process.</summary>
internal static class PagedRecoveryProbe
{
    /// <summary>Schema width.</summary>
    private const int Columns = 2;

    /// <summary>Appends batches of random size and reports the row count before and after each commit.</summary>
    /// <param name="path">Column file.</param>
    /// <param name="seed">Seed of the batch sizes.</param>
    /// <returns>Completion when the input closes, so that the process cannot outlive its parent.</returns>
    internal static async Task RunAsync(string path, int seed)
    {
        const long cacheBytes = 65_536;
        const int largestBatch = 4_000;
        var random = new SeededSequence(seed);
        await using var database = await PagedDatabase.OpenAsync(path, Columns, cacheBytes, CancellationToken.None).ConfigureAwait(false);

        // The console reader blocks its caller even through the asynchronous method.
        var stopped = Task.Run(static () => _ = Console.In.ReadLine());
        while (!stopped.IsCompleted)
        {
            var first = database.Current.Count;
            var count = random.Next(1, largestBatch);
            await Console.Out.WriteLineAsync($"staged {first + count}").ConfigureAwait(false);
            _ = await database.AppendAsync(RowsAsync(first, count), CancellationToken.None).ConfigureAwait(false);
            await Console.Out.WriteLineAsync($"acknowledged {first + count}").ConfigureAwait(false);
        }
    }

    /// <summary>Creates rows whose value follows from their key.</summary>
    /// <param name="first">First key.</param>
    /// <param name="count">Number of rows.</param>
    /// <returns>Rows in key order.</returns>
    private static async IAsyncEnumerable<long[]> RowsAsync(long first, int count)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var key = first; key < first + count; key++)
        {
            yield return [key, ~key];
        }
    }
}
