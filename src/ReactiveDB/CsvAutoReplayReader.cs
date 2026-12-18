// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Replays sampled text before continuing a caller-owned reader.</summary>
/// <param name="prefix">Sampled characters.</param>
/// <param name="source">Remaining input, left open.</param>
internal sealed class CsvAutoReplayReader(string prefix, TextReader source) : TextReader
{
    /// <summary>Current sample offset.</summary>
    private int _position;

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_position < prefix.Length)
        {
            var count = Math.Min(buffer.Length, prefix.Length - _position);
            prefix.AsMemory(_position, count).CopyTo(buffer);
            _position += count;
            return ValueTask.FromResult(count);
        }

        return source.ReadAsync(buffer, cancellationToken);
    }
}
