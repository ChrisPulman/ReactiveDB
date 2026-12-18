// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Bounds synchronous staging by counting table headers and serialized rows.</summary>
internal static class StagingWork
{
    /// <summary>Maximum estimated work retained on the calling thread.</summary>
    internal const int SynchronousLimit = 256;

    /// <summary>Determines whether serialization should resume on the thread pool.</summary>
    /// <param name="snapshot">Frozen proposed state.</param>
    /// <param name="transaction">Tracked journal transaction, or null for a checkpoint.</param>
    /// <param name="token">Cancels catalog inspection.</param>
    /// <returns>Whether the estimated work reaches the asynchronous boundary.</returns>
    internal static bool RequiresYield(DatabaseSnapshot snapshot, DatabaseTransaction? transaction, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        token.ThrowIfCancellationRequested();
        long work = transaction?.Basis.Tables.Count ?? 0;
        var tables = transaction is null ? (IEnumerable<KeyValuePair<string, ITableState>>)snapshot.Tables : transaction.Writes;
        foreach (var table in tables)
        {
            token.ThrowIfCancellationRequested();
            work += 1L + table.Value.SerializationWork(transaction is not null);
            if (work >= SynchronousLimit)
            {
                return true;
            }
        }

        return work >= SynchronousLimit;
    }
}
