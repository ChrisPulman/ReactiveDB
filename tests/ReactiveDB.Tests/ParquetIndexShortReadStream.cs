// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Simulates an unavailable optional index range while retaining data and footer reads.</summary>
/// <param name="data">Complete fixture bytes.</param>
/// <param name="indexStart">First optional index byte.</param>
/// <param name="indexLength">Optional index byte count.</param>
internal sealed class ParquetIndexShortReadStream(byte[] data, long indexStart, int indexLength) : MemoryStream(data)
{
    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Position >= indexStart && Position < indexStart + indexLength
            ? ValueTask.FromResult(0)
            : base.ReadAsync(buffer, cancellationToken);
    }
}
