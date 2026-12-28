// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace ReactiveDB.Browser;

/// <summary>Atomic storage of standalone .dbrx images; implementations acknowledge complete publication.</summary>
public interface IBrowserCheckpointStore
{
    /// <summary>Reads an image or returns null when the key is absent.</summary>
    /// <param name="name">Logical database key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The checkpoint image or null.</returns>
    /// <exception cref="ArgumentException">The storage key is null, empty, or whitespace.</exception>
    ValueTask<byte[]?> ReadAsync(string name, CancellationToken cancellationToken);

    /// <summary>Atomically replaces an image.</summary>
    /// <param name="name">Logical database key.</param>
    /// <param name="checkpoint">Complete image.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>Completion of storage publication.</returns>
    /// <exception cref="ArgumentException">The storage key is null, empty, or whitespace.</exception>
    ValueTask WriteAsync(string name, ReadOnlyMemory<byte> checkpoint, CancellationToken cancellationToken);
}
