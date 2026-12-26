// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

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

    /// <summary>Reads a bounded sample.</summary>
    /// <param name="reader">Input.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Sample text.</returns>
    internal static async Task<string> Sample(TextReader reader, CancellationToken token)
    {
        const int sampleLimit = 65_536;
        var sample = ArrayPool<char>.Shared.Rent(sampleLimit);
        try
        {
            var count = 0;
            while (count < sampleLimit)
            {
                var read = await reader.ReadAsync(sample.AsMemory(count, sampleLimit - count), token).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                count += read;
            }

            return new(sample, 0, count);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(sample);
        }
    }
}
