// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;

namespace ReactiveDB;

/// <summary>Replays sampled text before continuing a caller-owned reader.</summary>
/// <param name="sample">Sampled characters, with the decoding error that ended them.</param>
/// <param name="source">Remaining input, left open.</param>
internal sealed class CsvAutoReplayReader((string Text, DecoderFallbackException? Error) sample, TextReader source) : TextReader
{
    /// <summary>Current sample offset.</summary>
    private int _position;

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_position < sample.Text.Length)
        {
            var count = Math.Min(buffer.Length, sample.Text.Length - _position);
            sample.Text.AsMemory(_position, count).CopyTo(buffer);
            _position += count;
            return ValueTask.FromResult(count);
        }

        // A reader is not required to repeat its error, so it must not be read again.
        return sample.Error is { } error ? ValueTask.FromException<int>(error) : source.ReadAsync(buffer, cancellationToken);
    }

    /// <summary>Reads a bounded sample.</summary>
    /// <param name="reader">Input.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Sample text, with the decoding error that ended it.</returns>
    internal static async Task<(string Text, DecoderFallbackException? Error)> Sample(TextReader reader, CancellationToken token)
    {
        const int sampleLimit = 65_536;
        var sample = ArrayPool<char>.Shared.Rent(sampleLimit);
        var count = 0;
        try
        {
            while (count < sampleLimit)
            {
                var read = await reader.ReadAsync(sample.AsMemory(count, sampleLimit - count), token).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                count += read;
            }

            return (new(sample, 0, count), null);
        }
        catch (DecoderFallbackException error)
        {
            return (new(sample, 0, count), error);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(sample);
        }
    }
}
