// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Holds the state that all partitions of one table scan share.</summary>
/// <remarks>Members can run in parallel for different partitions. The engine disposes this state after all partitions.</remarks>
[System.Diagnostics.DebuggerDisplay("Partitioned scan")]
public abstract class ApplicationTablePartitionedScan : IAsyncDisposable
{
    /// <summary>Gets the nonnegative number of partitions. The engine reads it once.</summary>
    public abstract int PartitionCount { get; }

    /// <summary>Creates the local state of one partition.</summary>
    /// <param name="index">Zero-based partition number.</param>
    /// <param name="cancellationToken">Cancels opening when the scan ends.</param>
    /// <returns>Independent partition state, disposed by the engine.</returns>
    public abstract ValueTask<ApplicationTablePartition> OpenPartitionAsync(int index, CancellationToken cancellationToken);

    /// <inheritdoc/>
    public virtual ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }
}
