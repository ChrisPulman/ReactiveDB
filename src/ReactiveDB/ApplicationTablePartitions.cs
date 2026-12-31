// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Creates table readers that scan partitions in parallel.</summary>
public static class ApplicationTablePartitions
{
    /// <summary>Creates a reader over partitions with their own local state.</summary>
    /// <param name="open">Creates the shared state of one scan.</param>
    /// <param name="maximumParallelism">Largest number of partitions that are open at the same time.</param>
    /// <returns>A reader for an application table function.</returns>
    /// <exception cref="ArgumentNullException">The callback is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The limit is not positive.</exception>
    /// <remarks>
    /// The row order depends only on the partitions and their batches, not on timing. When the estimated row count fits in one batch,
    /// the scan opens one partition at a time.
    /// </remarks>
    public static ApplicationTableReader CreateReader(Func<ApplicationTableScan, CancellationToken, ValueTask<ApplicationTablePartitionedScan>> open, int maximumParallelism)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumParallelism);
        return (scan, token) => ReadAsync(open, scan, maximumParallelism, token);
    }

    /// <summary>Reads all partitions of one scan.</summary>
    /// <param name="open">Creates the shared state.</param>
    /// <param name="scan">Scan request.</param>
    /// <param name="maximumParallelism">Largest number of open partitions.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Batches in a stable order.</returns>
    private static async IAsyncEnumerable<IReadOnlyList<object?[]>> ReadAsync(
        Func<ApplicationTableScan, CancellationToken, ValueTask<ApplicationTablePartitionedScan>> open,
        ApplicationTableScan scan,
        int maximumParallelism,
        [EnumeratorCancellation] CancellationToken token)
    {
        var workers = scan.EstimatedRows <= ApplicationTableFunction.MaximumBatchSize ? 1 : maximumParallelism;
        await using var run = new ApplicationTablePartitionRun(workers, token);
        await run.OpenAsync(open, scan).ConfigureAwait(false);
        while (await run.ReadAsync().ConfigureAwait(false) is { } batch)
        {
            yield return batch;
        }
    }
}
