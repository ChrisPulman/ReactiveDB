// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Browser;

/// <summary>Checkpoint storage that never replaces an image which its writer has not seen.</summary>
/// <remarks><see cref="BrowserDatabase"/> uses these methods when its store has them. Another store keeps the last save, even with older data.</remarks>
public interface IVersionedBrowserCheckpointStore : IBrowserCheckpointStore
{
    /// <summary>Reads an image and its revision in one transaction.</summary>
    /// <param name="name">Logical database key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The image and its revision. The image is null and the revision is empty when the key is absent.</returns>
    /// <exception cref="ArgumentException">The storage key is null, empty, or whitespace.</exception>
    ValueTask<BrowserCheckpoint> ReadVersionedAsync(string name, CancellationToken cancellationToken);

    /// <summary>Compares the stored revision and replaces the image in one transaction.</summary>
    /// <param name="name">Logical database key.</param>
    /// <param name="checkpoint">Complete image.</param>
    /// <param name="expectedRevision">Revision on which the image is based, or an empty text for a new key. An absent image is always written.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>The revision of the published image.</returns>
    /// <exception cref="ArgumentException">The storage key is null, empty, or whitespace.</exception>
    /// <exception cref="BrowserCheckpointConflictException">The stored image has another revision. It was not changed.</exception>
    ValueTask<string> WriteVersionedAsync(string name, ReadOnlyMemory<byte> checkpoint, string expectedRevision, CancellationToken cancellationToken);
}
