// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Holds the local state of one partition of a table scan.</summary>
/// <remarks>The engine never calls two members of the same partition at the same time. Different partitions can run in parallel.</remarks>
[System.Diagnostics.DebuggerDisplay("Partition")]
public abstract class ApplicationTablePartition : IAsyncDisposable
{
    /// <summary>Reads the next batch of this partition.</summary>
    /// <param name="cancellationToken">Cancels the read when the scan ends.</param>
    /// <returns>A batch, which can be empty, or null after the last batch. The engine reads the batch before it calls this method again.</returns>
    public abstract ValueTask<IReadOnlyList<object?[]>?> ReadAsync(CancellationToken cancellationToken);

    /// <inheritdoc/>
    public virtual ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }
}
