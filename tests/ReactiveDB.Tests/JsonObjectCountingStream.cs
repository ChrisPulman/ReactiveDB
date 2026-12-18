// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Counts bounded fragmented reads for streaming regression checks.</summary>
/// <param name="input">Input UTF-8 bytes.</param>
internal sealed class JsonObjectCountingStream(byte[] input) : MemoryStream(input)
{
    /// <summary>Maximum bytes returned by each read.</summary>
    internal const int FragmentSize = 97;

    /// <summary>Gets the number of asynchronous read calls.</summary>
    internal int ReadCalls { get; private set; }

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ReadCalls++;
        return base.ReadAsync(buffer[..Math.Min(buffer.Length, FragmentSize)], cancellationToken);
    }
}
